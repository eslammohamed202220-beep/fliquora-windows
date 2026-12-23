using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fliquora.Core.Converters;

namespace Fliquora.Desktop.Interop;
public static class OfficeWorker
{
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint processId);
    private static void Release(object? item){if(item!=null&&Marshal.IsComObject(item))Marshal.FinalReleaseComObject(item);}
    public static int Run(string requestFile)
    {
        object? application=null,document=null,documents=null;
        bool ownsApplication=false;
        string stage="Starting Office";
        try
        {
            var request=JsonSerializer.Deserialize<OfficeRequest>(File.ReadAllText(requestFile))??throw new InvalidDataException("Invalid Office request.");
            OfficeConverter.ValidateDocument(request.Source);
            bool excel=Path.GetExtension(request.Source).Equals(".xlsx",StringComparison.OrdinalIgnoreCase);
            bool word=Path.GetExtension(request.Source).Equals(".docx",StringComparison.OrdinalIgnoreCase);
            string processName=excel?"EXCEL":word?"WINWORD":"POWERPNT";
            // PowerPoint may reuse an interactive instance. Never alter or quit a user's session.
            if(!excel&&Process.GetProcessesByName(processName).Length>0)throw new IOException($"Close {(word?"Word":"PowerPoint")} before exporting so Fliquora can use an isolated Office session.");
            var before=Process.GetProcessesByName(processName).Select(p=>{int id=p.Id;p.Dispose();return id;}).ToHashSet();
            application=Activator.CreateInstance(Type.GetTypeFromProgID(excel?"Excel.Application":word?"Word.Application":"PowerPoint.Application")!);
            dynamic app=application!;
            uint pid;
            if(excel){int window=(int)app.Hwnd;GetWindowThreadProcessId(new IntPtr(window),out pid);}
            else
            {
                // Identify the sole new server without touching an existing interactive session.
                var servers=Process.GetProcessesByName(processName);
                try { var created=servers.Where(p=>!before.Contains(p.Id)).ToArray(); if(created.Length!=1)throw new IOException("Could not isolate the Office export process. Close the corresponding Office app and try again.");pid=(uint)created[0].Id; }
                finally { foreach(var server in servers)server.Dispose(); }
            }
            if(before.Contains((int)pid))throw new IOException("Office reused an existing session. Close the corresponding Office application and try again.");
            ownsApplication=true;File.WriteAllText(request.OwnerFile,pid.ToString());
            app.AutomationSecurity=3;
            if(word)
            {
                stage="Opening Word document";
                app.Visible=false;app.DisplayAlerts=0;
                documents=app.Documents;
                document=((dynamic)documents).OpenNoRepairDialog(FileName:request.Source,ConfirmConversions:false,ReadOnly:true,AddToRecentFiles:false,Visible:false,OpenAndRepair:false,NoEncodingDialog:true);
                if(request.Format!="wordPDF")throw new NotSupportedException("Unsupported Word export.");
                stage="Exporting Word print-layout PDF";
                ((dynamic)document).ExportAsFixedFormat(OutputFileName:request.Destination,ExportFormat:17,OpenAfterExport:false,IncludeDocProps:false);
            }
            else if(excel)
            {
                stage="Opening workbook";
                app.Visible=false;app.DisplayAlerts=false;app.EnableEvents=false;app.AskToUpdateLinks=false;
                documents=app.Workbooks;
                document=((dynamic)documents).Open(Filename:request.Source,UpdateLinks:0,ReadOnly:true,IgnoreReadOnlyRecommended:true,AddToMru:false,Notify:false);
                if(request.Format=="officePDF")
                {
                    stage="Exporting workbook print-layout PDF";
                    ((dynamic)document).ExportAsFixedFormat(0,request.Destination,0,false,false,Type.Missing,Type.Missing,false,Type.Missing);
                }
                else throw new NotSupportedException("Unsupported Excel export.");
            }
            else
            {
                stage="Opening presentation";
                app.DisplayAlerts=1;documents=app.Presentations;
                try { document=((dynamic)documents).Open(request.Source,-1,0,0); }
                catch(Exception ex) when(ex.HResult==unchecked((int)0x80070570))
                {
                    stage="Recovering a read-only presentation copy";
                    document=((dynamic)documents).Open2007(request.Source,-1,0,0,-1);
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(requestFile)!,"warning.txt"),
                        "PowerPoint recovered a read-only copy before export. Review the result for missing content or layout changes. Your original is unchanged.");
                }
                if(request.Format=="pdf")((dynamic)document).SaveCopyAs(request.Destination,32,-1);
                else if(request.Format is "notesPDF" or "handoutPDF")
                {
                    stage="Exporting presentation PDF";
                    int outputType=request.Format=="notesPDF"?5:8;
                    object? options=null,ranges=null,range=null,slides=null;
                    try
                    {
                        options=((dynamic)document).PrintOptions;
                        ranges=((dynamic)options).Ranges;
                        slides=((dynamic)document).Slides;
                        int count=((dynamic)slides).Count;
                        if(count<1||count>1000)throw new IOException("Presentation PDF export supports 1–1,000 slides.");
                        range=((dynamic)ranges).Add(1,count);
                        // A real PrintRange avoids dynamic COM's ambiguous null marshaling.
                        ((dynamic)document).ExportAsFixedFormat(request.Destination,2,1,0,1,outputType,0,range,4,Type.Missing,false,true,true,true,false,Type.Missing);
                    }
                    finally{Release(range);Release(ranges);Release(options);Release(slides);}
                }
                else if(request.Format is "slidesPNG" or "slidesJPG")
                {
                    object slides=((dynamic)document).Slides;
                    object setup=((dynamic)document).PageSetup;
                    int imageHeight;
                    try { imageHeight=Math.Max(1,(int)Math.Round(1920.0*(double)((dynamic)setup).SlideHeight/(double)((dynamic)setup).SlideWidth)); }
                    finally { Release(setup); }
                    try
                    {
                        int count=((dynamic)slides).Count;
                        if(count>1000)throw new IOException("Slide image export supports up to 1,000 slides.");
                        for(int i=1;i<=count;i++)
                        {
                            object? slide=null;
                            try{slide=((dynamic)slides).Item(i);string format=request.Format=="slidesPNG"?"PNG":"JPG";((dynamic)slide).Export(Path.Combine(request.Destination,$"Slide {i:000}."+format.ToLowerInvariant()),format,1920,imageHeight);}
                            finally{Release(slide);}
                        }
                    }
                    finally{Release(slides);}
                }
                else throw new NotSupportedException("Unsupported PowerPoint export.");
            }
            return 0;
        }
        catch(Exception ex)
        {try{File.WriteAllText(Path.Combine(Path.GetDirectoryName(requestFile)!,"error.txt"),stage+": "+ex.Message);}catch{}return 1;}
        finally
        {
            if(ownsApplication)
            {
                try{if(document!=null){if(Path.GetExtension(JsonSerializer.Deserialize<OfficeRequest>(File.ReadAllText(requestFile))!.Source).ToLowerInvariant() is ".xlsx" or ".docx")((dynamic)document).Close(false);else ((dynamic)document).Close();}}catch{}
                try{if(application!=null)((dynamic)application).Quit();}catch{}
            }
            Release(document);Release(documents);Release(application);
        }
    }
}


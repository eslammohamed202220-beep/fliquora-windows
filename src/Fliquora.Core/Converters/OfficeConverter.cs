using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

public sealed record OfficeRequest(string Source,string Destination,string Format,string OwnerFile);
public sealed class OfficeConverter : IFileConverter
{
    private static readonly SemaphoreSlim OfficeGate=new(1,1);
    public static bool ExcelAvailable=>HasMicrosoftServer("Excel.Application", "EXCEL");
    public static bool PowerPointAvailable=>HasMicrosoftServer("PowerPoint.Application", "POWERPNT");
    public static bool WordAvailable=>HasMicrosoftServer("Word.Application", "WINWORD");
    private static bool HasMicrosoftServer(string program, string expectedProcess)
    {
        try
        {
            var type = Type.GetTypeFromProgID(program); if (type == null) return false;
            using var server = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey($"CLSID\\{type.GUID:B}\\LocalServer32");
            return IsMicrosoftServerCommand(server?.GetValue(null) as string, expectedProcess);
        }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    internal static bool IsMicrosoftServerCommand(string? command, string expectedProcess)
    {
        if (string.IsNullOrWhiteSpace(command)) return false;
        var match = System.Text.RegularExpressions.Regex.Match(command, "^\\s*(?:\"(?<path>[^\"]+\\.exe)\"|(?<path>.+?\\.exe))(?:\\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return match.Success && string.Equals(Path.GetFileNameWithoutExtension(match.Groups["path"].Value), expectedProcess, StringComparison.OrdinalIgnoreCase);
    }
    public bool CanHandle(string source,WheelTarget target)
    {
        string ext=Path.GetExtension(source).ToLowerInvariant();
        return !target.IsAction && (ext==".docx"&&WordAvailable&&target.Id=="wordPDF" || ext==".xlsx"&&ExcelAvailable&&target.Id=="officePDF" || ext==".pptx"&&PowerPointAvailable&&target.Id is "pdf" or "slidesPNG" or "slidesJPG" or "notesPDF" or "handoutPDF");
    }
    public static void ValidateDocument(string path)
        => OfficeDocumentSafety.Validate(path);
    public async Task<ConversionResult> ExecuteAsync(ConversionJob job,CancellationToken ct,IProgress<double>? progress)
    {
        await OfficeGate.WaitAsync(ct);
        try{return await ExecuteCoreAsync(job,ct,progress);}
        finally{OfficeGate.Release();}
    }
    private async Task<ConversionResult> ExecuteCoreAsync(ConversionJob job,CancellationToken ct,IProgress<double>? progress)
    {
        using var output=new GeneratedOutput();
        string temporary=Path.Combine(Path.GetTempPath(),"FliquoraOffice_"+Guid.NewGuid().ToString("N"));
        DateTime started=DateTime.UtcNow;
        try
        {
            if(!CanHandle(job.SourceFilePath,job.Target))throw new NotSupportedException("This export needs Microsoft Word, Excel or PowerPoint registered for automation. A WPS compatibility registration is not supported. Repair the corresponding Microsoft Office app, then restart Fliquora.");
            await Task.Run(()=>ValidateDocument(job.SourceFilePath),ct);
            Directory.CreateDirectory(temporary);
            bool folder=job.Target.Id is "slidesPNG" or "slidesJPG";
            string name=Path.GetFileNameWithoutExtension(job.SourceFilePath);
            if(job.Target.Id=="notesPDF")name+=" Notes";
            if(job.Target.Id=="handoutPDF")name+=" Handout";
            string destination=folder?output.Folder(job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!,name+" "+job.Target.Id):output.File(job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!,name,"pdf");
            string owner=Path.Combine(temporary,"owner.txt"),request=Path.Combine(temporary,"request.json");
            File.WriteAllText(request,JsonSerializer.Serialize(new OfficeRequest(job.SourceFilePath,destination,job.Target.Id,owner)));
            string worker=Environment.GetEnvironmentVariable("FLIQUORA_DESKTOP_EXE")??Path.Combine(AppContext.BaseDirectory,"Fliquora.exe");
            if(!File.Exists(worker))throw new FileNotFoundException("The Office worker application is missing.");
            progress?.Report(.1);
            var result=await LocalProcess.RunAsync(worker,new[]{"--office-worker",request},ct,TimeSpan.FromMinutes(3));
            if(result.ExitCode!=0)throw new IOException(File.Exists(Path.Combine(temporary,"error.txt"))?File.ReadAllText(Path.Combine(temporary,"error.txt")):"Office export failed. Check that desktop Office is activated and can open this document.");
            ct.ThrowIfCancellationRequested();
            if(folder?!Directory.EnumerateFiles(destination).Any():!File.Exists(destination)||new FileInfo(destination).Length==0)throw new IOException("Office did not create any output.");
            string warningFile=Path.Combine(temporary,"warning.txt");
            string warning=File.Exists(warningFile)?File.ReadAllText(warningFile):"";
            string final=output.Commit(ct);progress?.Report(1);return new ConversionResult{Success=true,OutputPath=final,Message=warning};
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex){return new ConversionResult{Message="Office: "+ex.Message};}
        finally
        {
            // Only a newly created, recorded Office process can be cleaned up after cancellation.
            try
            {
                if(int.TryParse(File.ReadAllText(Path.Combine(temporary,"owner.txt")),out int id))
                {using var process=Process.GetProcessById(id);if(process.StartTime.ToUniversalTime()>=started.AddSeconds(-1)&&process.ProcessName is "EXCEL" or "POWERPNT" or "WINWORD"){process.Kill(true);using var stopLimit=new CancellationTokenSource(TimeSpan.FromSeconds(5));await process.WaitForExitAsync(stopLimit.Token);}}
            }catch{}
            try{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}catch{}
        }
    }
}

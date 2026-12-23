using System.IO;
using System.IO.Compression;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

public sealed class ArchiveConverter : IFileConverter
{
    public bool CanHandle(string source, WheelTarget target) => target.Id == "zip" ||
        target.Id is "extract" or "extractArchive" && Path.GetExtension(source).Equals(".zip",StringComparison.OrdinalIgnoreCase);

    public async Task<ConversionResult> ExecuteAsync(ConversionJob job,CancellationToken ct,IProgress<double>? progress)
    {
        using var output=new GeneratedOutput();
        try
        {
            if(!CanHandle(job.SourceFilePath,job.Target))throw new NotSupportedException("Only ZIP creation/extraction is supported.");
            string directory=job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!;
            if(job.Target.Id=="zip")
            {
                var sources=(job.SourceFilePaths.Count>0?job.SourceFilePaths:new[]{job.SourceFilePath}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var entries=new List<(string path,string name)>();var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(string source in sources)
                {
                    ct.ThrowIfCancellationRequested();
                    RejectLink(source);
                    string rootName=Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));
                    if(rootName.Length==0)throw new IOException("Select files or folders, rather than a drive root.");
                    string unique=UniqueEntry(rootName,roots);
                    if(File.Exists(source))entries.Add((source,unique));
                    else if(Directory.Exists(source))Walk(source,unique,entries,ct);
                    else throw new FileNotFoundException("A selected file is no longer available.",source);
                }
                long total=entries.Where(e=>File.Exists(e.path)).Sum(e=>new FileInfo(e.path).Length),written=0;
                string name=sources.Length>1?"Selected files":Path.GetFileNameWithoutExtension(sources[0]);
                string staging=output.File(directory,name,"zip");
                using(var file=new FileStream(staging,FileMode.CreateNew,FileAccess.Write))
                using(var zip=new ZipArchive(file,ZipArchiveMode.Create))
                foreach(var entry in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    var item=zip.CreateEntry(entry.name.Replace('\\','/'),CompressionLevel.Optimal);
                    if(entry.name.EndsWith('/'))continue;
                    using var input=new FileStream(entry.path,FileMode.Open,FileAccess.Read,FileShare.Read);
                    using var destination=item.Open();
                    await CopyAsync(input,destination,ct,bytes=>{written+=bytes;progress?.Report(total==0?0.9:Math.Min(0.99,written/(double)total));});
                }
            }
            else
            {
                using var zip=ZipFile.OpenRead(job.SourceFilePath);
                if(zip.Entries.Count>100000||zip.Entries.Sum(e=>e.Length)>64L*1024*1024*1024)throw new InvalidDataException("This ZIP exceeds the extraction limits (100,000 entries / 64 GB).");
                string staging=output.Folder(directory,Path.GetFileNameWithoutExtension(job.SourceFilePath)+" Extracted");
                var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in zip.Entries)
                {
                    string path=SafeExtractionPath(staging,entry.FullName);
                    if(!paths.Add(path)||((entry.ExternalAttributes>>16)&0xF000)==0xA000)throw new InvalidDataException("The ZIP contains duplicate paths or symbolic links.");
                }
                long total=zip.Entries.Sum(e=>e.Length),done=0;
                foreach(var entry in zip.Entries)
                {
                    ct.ThrowIfCancellationRequested();string path=SafeExtractionPath(staging,entry.FullName);
                    if(entry.FullName.EndsWith('/')||entry.FullName.EndsWith('\\')){Directory.CreateDirectory(path);continue;}
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var input=entry.Open();using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
                    long entryDone=0;
                    await CopyAsync(input,file,ct,bytes=>{entryDone+=bytes;done+=bytes;if(entryDone>entry.Length||done>64L*1024*1024*1024)throw new InvalidDataException("ZIP expanded beyond its declared size.");progress?.Report(total==0?0.9:Math.Min(0.99,done/(double)total));});
                }
            }
            string final=output.Commit(ct);progress?.Report(1);return new ConversionResult{Success=true,OutputPath=final};
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex){return new ConversionResult{Message="ZIP: "+ex.Message};}
    }
    private static void RejectLink(string path)
    {if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked files/folders cannot be archived. Select their actual files instead.");}
    private static void Walk(string directory,string prefix,List<(string path,string name)> entries,CancellationToken ct)
    {
        entries.Add((directory,prefix+"/"));
        foreach(string path in Directory.EnumerateFileSystemEntries(directory))
        {
            ct.ThrowIfCancellationRequested();RejectLink(path);
            string name=prefix+"/"+Path.GetFileName(path);
            if(Directory.Exists(path))Walk(path,name,entries,ct);else entries.Add((path,name));
        }
    }
    private static string UniqueEntry(string name,HashSet<string> names)
    {
        string candidate=name;int suffix=2;
        while(!names.Add(candidate))candidate=Path.GetFileNameWithoutExtension(name)+" "+suffix++ +Path.GetExtension(name);
        return candidate;
    }
    public static string SafeExtractionPath(string root,string name)
    {
        if(string.IsNullOrWhiteSpace(name)||Path.IsPathRooted(name)||name.Contains(':'))throw new InvalidDataException("Unsafe ZIP entry path.");
        string prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(Path.Combine(prefix,name));
        if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("ZIP entry points outside the extraction folder.");
        return path;
    }
    private static async Task CopyAsync(Stream input,Stream output,CancellationToken ct,Action<int> report)
    {
        byte[] buffer=new byte[81920];int count;
        while((count=await input.ReadAsync(buffer,ct))>0){await output.WriteAsync(buffer.AsMemory(0,count),ct);report(count);}
    }
}

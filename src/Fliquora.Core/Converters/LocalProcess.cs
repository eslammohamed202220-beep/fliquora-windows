using System.Diagnostics;
using System.IO;
using System.Text;

namespace Fliquora.Core.Converters;
public static class LocalProcess
{
    public static async Task<(int ExitCode,string Output,string Error)> RunAsync(string executable,IEnumerable<string> arguments,CancellationToken ct,TimeSpan? timeout=null,Action<string>? outputLine=null)
    {
        ct.ThrowIfCancellationRequested();
        var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string argument in arguments)start.ArgumentList.Add(argument);
        using var process=new Process{StartInfo=start};process.Start();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);if(timeout.HasValue)limit.CancelAfter(timeout.Value);
        using var registration=limit.Token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch{}});
        var output=ReadAsync(process.StandardOutput,1024*1024,outputLine);var error=ReadAsync(process.StandardError,8192,null);
        try{await process.WaitForExitAsync(limit.Token);}
        catch(OperationCanceledException){try{if(!process.HasExited)process.Kill(true);}catch{}await Task.WhenAll(output,error);ct.ThrowIfCancellationRequested();throw new TimeoutException("The local processing tool did not finish in time.");}
        ct.ThrowIfCancellationRequested();
        return(process.ExitCode,await output,await error);
    }
    private static async Task<string> ReadAsync(StreamReader reader,int max,Action<string>? onLine)
    {
        var text=new StringBuilder();string? line;
        while((line=await reader.ReadLineAsync())!=null){onLine?.Invoke(line);if(text.Length<max)text.AppendLine(line.Length>max-text.Length?line[..(max-text.Length)]:line);}
        return text.ToString();
    }
}

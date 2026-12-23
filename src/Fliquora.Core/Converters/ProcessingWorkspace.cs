using System.IO;

namespace Fliquora.Core.Converters;

internal sealed class ProcessingWorkspace : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Fliquora", Guid.NewGuid().ToString("N"));
    public ProcessingWorkspace() => Directory.CreateDirectory(Path);
    public void ReleaseStep(int step)
    {
        string child = System.IO.Path.GetFullPath(System.IO.Path.Combine(Path, step.ToString("D2")));
        if (!child.StartsWith(System.IO.Path.GetFullPath(Path) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Unexpected processing workspace path.");
        try { if (Directory.Exists(child)) Directory.Delete(child, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}

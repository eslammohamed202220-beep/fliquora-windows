using System.IO;

namespace Fliquora.Core.Converters;

/// <summary>Writes privately, publishes without overwriting, cleans only this job's staging path.</summary>
internal sealed class GeneratedOutput : IDisposable
{
    private string? _staging;
    private string _directory = "", _name = "", _extension = "";
    private bool _folder;

    public string File(string directory, string name, string extension) => Allocate(directory, name, extension, false);
    public string Folder(string directory, string name) => Allocate(directory, name, "", true);

    private string Allocate(string directory, string name, string extension, bool folder)
    {
        if (_staging != null) throw new InvalidOperationException("An output has already been allocated.");
        _directory = directory; _name = name; _extension = extension; _folder = folder;
        _staging = Path.Combine(directory, ".fliquora-" + Guid.NewGuid().ToString("N") + (folder ? "" : "." + extension));
        if (folder) Directory.CreateDirectory(_staging);
        return _staging;
    }

    public string Commit(CancellationToken ct = default)
    {
        if (_staging == null) throw new InvalidOperationException("No output was allocated.");
        string staging = _staging;
        IOException? lastLock = null;
        for (int attempt = 0; attempt < 100; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            string destination = _folder ? Path.Combine(_directory, _name + (attempt == 0 ? "" : " " + (attempt + 1)))
                : ImageConverter.GenerateUniquePath(_directory, _name, _extension);
            if (Directory.Exists(destination) || System.IO.File.Exists(destination)) continue;
            try
            {
                if (_folder) Directory.Move(staging, destination);
                else System.IO.File.Move(staging, destination, false);
                _staging = null;
                return destination;
            }
            catch (IOException) when (Directory.Exists(destination) || System.IO.File.Exists(destination)) { }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33)
            {
                // Windows indexers/scanners may briefly open a newly written file.
                // Keep the completed staging file and retry publication without overwriting.
                lastLock = ex;
                ct.WaitHandle.WaitOne(100);
            }
        }
        if (lastLock != null) throw new IOException("The completed output is still locked by another program. Close applications accessing the output folder and retry.", lastLock);
        throw new IOException("Unable to reserve a unique output name.");
    }

    public void Dispose()
    {
        if (_staging == null) return;
        try { if (_folder) Directory.Delete(_staging, true); else System.IO.File.Delete(_staging); } catch { }
    }
}

using System.IO.Compression;

namespace Fliquora.Setup;

public static class PackageFiles
{
    public static string SafePath(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))
            throw new InvalidDataException("The package contains an invalid path.");
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(prefix, relative));
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A package path points outside its installation folder.");
        return path;
    }
    public static async Task<IReadOnlyList<string>> ExtractAsync(Stream payload, string destination, IProgress<double>? progress = null)
    {
        using var archive = new ZipArchive(payload, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > 10000 || archive.Entries.Sum(e => e.Length) > 2L * 1024 * 1024 * 1024)
            throw new InvalidDataException("The package exceeds the supported size.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Validate the entire manifest before writing anything.
        foreach (var entry in archive.Entries)
        {
            SafePath(destination, entry.FullName);
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || !paths.Add(entry.FullName.Replace('/', '\\')))
                throw new InvalidDataException("The package contains links or duplicate entries.");
        }
        Directory.CreateDirectory(destination);
        var files = new List<string>(); int completed = 0;
        foreach (var entry in archive.Entries)
        {
            string target = SafePath(destination, entry.FullName);
            if (entry.Name.Length == 0) Directory.CreateDirectory(target);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.Open();
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                await input.CopyToAsync(output);
                files.Add(entry.FullName);
            }
            progress?.Report(++completed / (double)archive.Entries.Count);
        }
        if (!files.Any(f => f.Equals("Fliquora.exe", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The package is missing Fliquora.exe.");
        return files;
    }
}

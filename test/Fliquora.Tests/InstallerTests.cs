using System.IO;
using System.IO.Compression;
using Fliquora.Setup;

namespace Fliquora.Tests;
public sealed class InstallerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraSetup_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
    [Theory]
    [InlineData("../escape.txt")]
    [InlineData("sub/../../escape.txt")]
    [InlineData("C:/escape.txt")]
    [InlineData("file:stream")]
    [InlineData("/absolute.txt")]
    public void Package_Rejects_Paths_Outside_The_Installation(string path)
        => Assert.Throws<InvalidDataException>(() => PackageFiles.SafePath(_root, path));
    [Fact]
    public async Task Valid_Package_Extracts_Real_Files_And_Returns_An_Uninstall_Manifest()
    {
        using var stream = Package(("Fliquora.exe", "application"), ("Assets/app.ico", "icon"));
        var files = await PackageFiles.ExtractAsync(stream, _root);
        Assert.Equal(2, files.Count); Assert.Equal("application", File.ReadAllText(Path.Combine(_root, "Fliquora.exe")));
        Assert.Equal("icon", File.ReadAllText(Path.Combine(_root, "Assets/app.ico")));
    }
    [Fact]
    public async Task Entire_Package_Is_Validated_Before_Any_File_Is_Written()
    {
        using var stream = Package(("Fliquora.exe", "application"), ("../escape.txt", "unsafe"));
        await Assert.ThrowsAsync<InvalidDataException>(() => PackageFiles.ExtractAsync(stream, _root));
        Assert.False(Directory.Exists(_root));
    }
    [Fact]
    public async Task Duplicate_Package_Paths_Are_Rejected()
    {
        using var stream = Package(("Fliquora.exe", "one"), ("fliquora.exe", "two"));
        await Assert.ThrowsAsync<InvalidDataException>(() => PackageFiles.ExtractAsync(stream, _root));
    }
    private static MemoryStream Package(params (string name, string content)[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            foreach (var entry in entries) { using var writer = new StreamWriter(archive.CreateEntry(entry.name).Open()); writer.Write(entry.content); }
        stream.Position = 0; return stream;
    }
}

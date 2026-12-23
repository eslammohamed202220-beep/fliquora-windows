using System.IO;
using System.Text.Json;

namespace Fliquora.Desktop.Printing;

public sealed class PrintProfileStore
{
    private readonly string _path;
    public PrintOptions Last { get; private set; } = new();
    public Dictionary<string, PrintOptions> Presets { get; private set; } = new();
    public string? Error { get; private set; }
    private sealed record Data(PrintOptions Last, Dictionary<string, PrintOptions> Presets);
    public PrintProfileStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora"), "printing.json");
        try
        {
            if (!File.Exists(_path)) return;
            var data = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path));
            if (data?.Last == null || data.Presets == null || data.Presets.Count > 20 || data.Presets.Values.Any(value => value == null)) throw new InvalidDataException("Invalid print preferences.");
            Last = data.Last; Presets = data.Presets;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        { Error = "Saved print preferences could not be read. Choose settings again; the old file is kept."; }
    }
    public void Remember(PrintOptions options, string? name = null)
    {
        var presets = Presets.ToDictionary(p => p.Key, p => p.Value.Copy());
        var clean = options.Copy(); clean.Range = ""; clean.Subset = "All pages"; clean.Reverse = false; clean.Copies = 1; clean.DocumentLabel = "";
        if (name != null)
        {
            name = name.Trim();
            if (name.Length is < 1 or > 50 || name.Any(char.IsControl)) throw new ArgumentException("Use a preset name of 1–50 characters.");
            if (presets.Count >= 20 && !presets.ContainsKey(name)) throw new ArgumentException("Save up to 20 print presets.");
            var named = options.Copy(); named.DocumentLabel = ""; presets[name] = named;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(new Data(clean, presets))); File.Move(temporary, _path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        Last = clean; Presets = presets; Error = null;
    }
}

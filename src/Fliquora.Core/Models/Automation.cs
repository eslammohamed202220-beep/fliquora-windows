using System.Text.Json;

namespace Fliquora.Core.Models;

public enum RecipeStepKind { ResizeImage, ConvertImage, RemoveMetadata, Rename, Zip, ImagesToPdf, TargetSize, ConvertMedia, ScanPdf }

public sealed class RecipeStep
{
    public RecipeStepKind Kind { get; set; }
    public int Width { get; set; } = 1600;
    public int Height { get; set; } = 1600;
    public string Format { get; set; } = "webp";
    public int Quality { get; set; } = 85;
    public long TargetBytes { get; set; } = 500 * 1024;
    public string NamePattern { get; set; } = "{name}-{index}";
    public bool Ocr { get; set; }
    public string OcrLanguage { get; set; } = "ara+eng";
    public RecipeStep Copy() => (RecipeStep)MemberwiseClone();
    public override string ToString() => Kind switch
    {
        RecipeStepKind.ResizeImage => $"Resize · fit inside {Width} × {Height}",
        RecipeStepKind.ConvertImage or RecipeStepKind.ConvertMedia => $"Convert · {Format.ToUpperInvariant()}",
        RecipeStepKind.RemoveMetadata => "Remove image metadata (including GPS)",
        RecipeStepKind.Rename => $"Rename · {NamePattern}",
        RecipeStepKind.Zip => "Package all results · ZIP",
        RecipeStepKind.ImagesToPdf => "Combine images · one PDF",
        RecipeStepKind.TargetSize => $"Compress · under {TargetBytes / 1024d:0.#} KB per file",
        RecipeStepKind.ScanPdf => Ocr ? "Scan + searchable PDF · " + OcrLanguages.DisplayName(OcrLanguage) : "Scan · one PDF",
        _ => Kind.ToString()
    };
}

public sealed class RecipeDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New recipe";
    public List<RecipeStep> Steps { get; set; } = new();
    public bool ShowOnWheel { get; set; } = true;
    public RecipeDefinition Copy() => new() { Id = Id, Name = Name, ShowOnWheel = ShowOnWheel, Steps = Steps.Select(s => s.Copy()).ToList() };
    public override string ToString() => Name;
}

public sealed class WatchFolderRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Folder workflow";
    public string InputDirectory { get; set; } = "";
    public string OutputDirectory { get; set; } = "";
    public string RecipeId { get; set; } = "";
    // Version 1.8 stored one RecipeId. New rules keep an ordered list; the legacy
    // field mirrors its first entry so existing single-action settings can load.
    public List<string> RecipeIds { get; set; } = new();
    public string Extensions { get; set; } = ".jpg,.jpeg,.png,.webp";
    public bool Enabled { get; set; } = true;
    public bool IncludeSubdirectories { get; set; }
    public bool ManualBatch { get; set; }
    public bool ProcessExisting { get; set; }
    public IReadOnlyList<string> GetRecipeIds()
    {
        if (RecipeIds == null) throw new ArgumentException("Choose the saved actions for this folder again.");
        return RecipeIds.Count > 0 ? RecipeIds.ToArray() : string.IsNullOrWhiteSpace(RecipeId) ? Array.Empty<string>() : new[] { RecipeId };
    }
    public void SetRecipeIds(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        RecipeIds = ids.ToList();
        RecipeId = RecipeIds.FirstOrDefault() ?? "";
    }
    public WatchFolderRule Copy()
    {
        var copy = (WatchFolderRule)MemberwiseClone();
        copy.RecipeIds = RecipeIds == null ? null! : new(RecipeIds);
        return copy;
    }
    public override string ToString() => Name + (Enabled ? "" : " · paused");
}

public sealed class WheelCustomization
{
    public List<string> Hidden { get; set; } = new();
    public List<string> Order { get; set; } = new();
}

public sealed class AutomationSettings
{
    public int SchemaVersion { get; set; } = 1;
    public List<RecipeDefinition> Recipes { get; set; } = new();
    public List<WatchFolderRule> WatchFolders { get; set; } = new();
    public Dictionary<WheelType, WheelCustomization> Wheels { get; set; } = new();
    public AutomationSettings Copy() => JsonSerializer.Deserialize<AutomationSettings>(JsonSerializer.Serialize(this))!;
}

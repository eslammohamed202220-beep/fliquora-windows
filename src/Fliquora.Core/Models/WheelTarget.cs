using System;

namespace Fliquora.Core.Models;

public enum WheelType
{
    Conversions,
    Tools,
    Actions,
    Print
}

public enum FileCategory
{
    Image,
    Video,
    Audio,
    Document,
    Pdf,
    Spreadsheet,
    Presentation,
    Archive,
    Other
}

public class WheelTarget
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;       // E.g. "PNG", "COMPRESS", "FLOAT"
    public string Name { get; set; } = string.Empty;        // E.g. "Convert to PNG", "Compress Image"
    public string Description { get; set; } = string.Empty;
    public string IconGlyph { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public bool IsTool { get; set; }
    public bool IsAction { get; set; }
    public string PageSelection { get; set; } = string.Empty;
    public int? ImageWidth { get; set; }
    public int? ImageHeight { get; set; }
    public bool KeepAspectRatio { get; set; } = true;
    public bool OnlyShrink { get; set; }
    public int ImageQuality { get; set; } = 90;
    public double CropAspect { get; set; } = 1;
    public double? CropLeft { get; set; }
    public double? CropTop { get; set; }
    public double? CropWidth { get; set; }
    public double? CropHeight { get; set; }
    public int VideoCrf { get; set; } = 28;
    public int VideoMaxHeight { get; set; } = 1080;
    public double MediaStart { get; set; } = 0;
    public double? MediaEnd { get; set; }
    public double PlaybackSpeed { get; set; } = 2;
    public int AudioBitrate { get; set; } = 128;
    public double AudioFadeSeconds { get; set; } = 1;
    public string ScanMode { get; set; } = "gray";
    public bool ScanDeskew { get; set; } = true;
    public bool ScanAutoPerspective { get; set; }
    public double[]? ScanCorners { get; set; }
    public bool ScanCleanShadows { get; set; }
    public bool ScanOcr { get; set; }
    public string OcrLanguage { get; set; } = "ara+eng";
    public long TargetSizeBytes { get; set; } = 500 * 1024;
    public int MinimumQuality { get; set; } = 35;
    public RecipeDefinition? Recipe { get; set; }
    public FileCategory Category { get; set; } = FileCategory.Other;

    public WheelTarget() { }
    public WheelTarget Copy() { var copy = (WheelTarget)MemberwiseClone(); copy.Recipe = Recipe?.Copy(); copy.ScanCorners = ScanCorners?.ToArray(); return copy; }

    public WheelTarget(string id, string title, string name, string description = "", string iconGlyph = "", string ext = "", bool isTool = false, bool isAction = false, FileCategory category = FileCategory.Other)
    {
        Id = id;
        Title = title;
        Name = name;
        Description = description;
        IconGlyph = iconGlyph;
        Extension = string.IsNullOrEmpty(ext) ? id : ext;
        IsTool = isTool;
        IsAction = isAction;
        Category = category;
    }
}

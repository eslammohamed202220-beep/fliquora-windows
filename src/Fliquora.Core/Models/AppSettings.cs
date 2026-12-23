using System;

namespace Fliquora.Core.Models;

public enum ConflictResolution
{
    AutoRenameWithNumber,
    Overwrite,
    Skip
}

public enum OutputFolderMode
{
    SameAsSource,
    CustomDirectory
}

public class AppSettings
{
    public string Theme { get; set; } = "Dark";
    public bool StartWithWindows { get; set; } = false;
    public bool SoundFeedback { get; set; } = true;
    public bool GlobalHookEnabled { get; set; } = true;
    public bool ContextMenuEnabled { get; set; } = true;
    public bool ShowFloatShelfOnStartup { get; set; } = false;

    public string ModifierKeyConversion { get; set; } = "F6";
    public string ModifierKeyTools { get; set; } = "F7";
    public string ModifierKeyActions { get; set; } = "F8";

    public OutputFolderMode OutputMode { get; set; } = OutputFolderMode.SameAsSource;
    public string CustomOutputDirectory { get; set; } = string.Empty;

    public ConflictResolution ConflictMode { get; set; } = ConflictResolution.AutoRenameWithNumber;
    public int MaxConcurrentJobs { get; set; } = 4;
    public bool RememberActivity { get; set; } = false;
    public bool ShowProgressPanel { get; set; } = true;
    public bool HasSeenWelcome { get; set; } = false;
}

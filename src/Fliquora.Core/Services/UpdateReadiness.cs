namespace Fliquora.Core.Services;

/// <summary>Only read-only guide windows can be dismissed automatically during an idle update.</summary>
public static class UpdateReadiness
{
    public static string? GetBlockReason(bool hasActiveWork, bool settingsOpen, bool editingOpen)
    {
        if (settingsOpen || editingOpen)
            return "Save or cancel your changes and close Fliquora's preferences or editing windows, then try again.";
        if (hasActiveWork)
            return "Finish or cancel your queued or running conversions in Activity, then try again. Your files have not been changed by Setup.";
        return null;
    }
}

namespace Fliquora.Core.Models;

/// <summary>Friendly language names for UI text; recognition keeps its internal language codes.</summary>
public static class OcrLanguages
{
    public static string DisplayName(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "ara" or "arb" or "arabic" => "Arabic",
        "eng" or "english" => "English",
        "ara+eng" or "eng+ara" or "arb+eng" or "arabic + english" => "Arabic + English",
        _ => "Unknown language"
    };
}

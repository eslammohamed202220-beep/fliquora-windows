using System.IO;
using System.Text.Json;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

/// <summary>Local, atomic recipe persistence. Invalid files are retained for recovery.</summary>
public sealed class AutomationStore
{
    public string FilePath { get; }
    public string? LoadError { get; private set; }
    public AutomationSettings Settings { get; private set; } = new();
    public event Action? Changed;
    public AutomationStore(string? directory = null)
    {
        FilePath = Path.Combine(directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora"), "automation.json");
        try
        {
            if (File.Exists(FilePath)) Settings = JsonSerializer.Deserialize<AutomationSettings>(File.ReadAllText(FilePath)) ?? throw new InvalidDataException("Empty workflow settings.");
            Validate(Settings);
            NormalizeFolderActions(Settings);
        }
        catch (Exception ex) { Settings = new(); LoadError = "Workflow settings could not be loaded. The original file is retained. " + ex.Message; }
    }
    public void Save(AutomationSettings settings)
    {
        var snapshot = settings.Copy(); Validate(snapshot); NormalizeFolderActions(snapshot);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, FilePath, true); Settings = snapshot; LoadError = null;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        Changed?.Invoke();
    }
    public static void Validate(AutomationSettings settings)
    {
        if (settings.SchemaVersion != 1 || settings.Recipes == null || settings.WatchFolders == null || settings.Wheels == null) throw new InvalidDataException("Unsupported workflow settings.");
        if (settings.Recipes.Count > 100 || settings.WatchFolders.Count > 30) throw new ArgumentException("Use at most 100 recipes and 30 watched folders.");
        if (settings.Recipes.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != settings.Recipes.Count || settings.WatchFolders.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != settings.WatchFolders.Count) throw new ArgumentException("Duplicate workflow identifiers.");
        foreach (var recipe in settings.Recipes) RecipeCapabilities.Validate(recipe);
        foreach (var rule in settings.WatchFolders)
        {
            WatchFolderService.ValidateRule(rule, requireInput: false);
            _ = FolderActions.Resolve(rule, settings.Recipes);
        }
        foreach (var a in settings.WatchFolders)
            foreach (var b in settings.WatchFolders)
                if (WatchFolderService.IsInside(a.OutputDirectory, b.InputDirectory)) throw new ArgumentException("An output folder cannot be inside any watched folder. Choose a separate output location.");
    }
    private static void NormalizeFolderActions(AutomationSettings settings)
    {
        foreach (var rule in settings.WatchFolders) rule.SetRecipeIds(rule.GetRecipeIds());
    }
}

using System.IO;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

/// <summary>Turns a folder's ordered saved actions into one atomic processing pipeline.</summary>
public static class FolderActions
{
    public static RecipeDefinition Resolve(WatchFolderRule rule, IEnumerable<RecipeDefinition> recipes)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(recipes);
        var ids = rule.GetRecipeIds();
        if (ids.Count == 0) throw new ArgumentException("Choose at least one saved action for this folder.");
        if (ids.Count > 12) throw new ArgumentException("A folder can run at most 12 saved actions, with 12 steps in total.");
        var available = recipes.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var steps = new List<RecipeStep>();
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            if (string.IsNullOrWhiteSpace(id) || !available.TryGetValue(id, out var recipe))
                throw new ArgumentException($"Saved action {i + 1} is missing. Choose another action for this folder.");
            RecipeCapabilities.Validate(recipe);
            steps.AddRange(recipe.Steps.Select(s => s.Copy()));
            if (steps.Count > 12) throw new ArgumentException("These saved actions contain more than 12 steps. Choose fewer actions or simplify their steps.");
        }
        var composed = new RecipeDefinition { Id = rule.Id, Name = OutputName(rule.Name), ShowOnWheel = false, Steps = steps };
        try { RecipeCapabilities.Validate(composed); }
        catch (ArgumentException ex) { throw new ArgumentException("These saved actions cannot run in this order. " + ex.Message, ex); }
        return composed;
    }

    private static string OutputName(string name)
    {
        // Folder rule names are labels, so preserve their existing ability to use
        // punctuation without passing filename characters to the output folder.
        var invalid = Path.GetInvalidFileNameChars();
        string result = new((name ?? "").Select(c => invalid.Contains(c) ? ' ' : c).ToArray());
        result = result.Trim().TrimEnd('.');
        if (result.Length > 60) result = result[..60].TrimEnd(' ', '.');
        return string.IsNullOrWhiteSpace(result) ? "Automatic folder" : result;
    }
}

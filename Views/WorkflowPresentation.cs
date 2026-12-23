using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Desktop.Views;

internal static class WorkflowPresentation
{
    public static string Size(long bytes) => bytes >= 1048576 ? $"{bytes / 1048576d:0.#} MB" : $"{bytes / 1024d:0.#} KB";
    public static string Step(RecipeStep step) => step.Kind switch
    {
        RecipeStepKind.ResizeImage => $"Fit inside {step.Width} × {step.Height} px",
        RecipeStepKind.ConvertImage => $"Save as {step.Format.ToUpperInvariant()}",
        RecipeStepKind.ConvertMedia => $"Convert to {step.Format.ToUpperInvariant()}",
        RecipeStepKind.RemoveMetadata => "Remove GPS and image metadata",
        RecipeStepKind.Rename => $"Rename: {step.NamePattern}",
        RecipeStepKind.Zip => "Pack everything into one ZIP",
        RecipeStepKind.ImagesToPdf => "Combine into one PDF",
        RecipeStepKind.TargetSize => $"Keep each file under {Size(step.TargetBytes)}",
        RecipeStepKind.ScanPdf => step.Ocr ? "Recognize text · " + OcrLanguages.DisplayName(step.OcrLanguage) : "Clean pages → PDF",
        _ => step.ToString()
    };
    public static string Steps(RecipeDefinition recipe) => string.Join("  →  ", recipe.Steps.Select(Step));
    public static string Inputs(RecipeDefinition recipe)
    {
        if (recipe.Steps.Count > 0 && recipe.Steps.All(s => s.Kind is RecipeStepKind.Zip or RecipeStepKind.Rename)) return recipe.Steps.Any(s => s.Kind == RecipeStepKind.Rename) ? "Any files" : "Any files or folders";
        var kinds = new[] { ("Photos", "png"), ("Videos", "mp4"), ("Audio", "mp3"), ("PDFs", "pdf"), ("Documents", "docx") };
        var supported = kinds.Where(k => RecipeCapabilities.CanCompose(recipe, new[] { "example." + k.Item2 })).Select(k => k.Item1).ToList();
        if (!supported.Contains("Photos") && RecipeCapabilities.CanCompose(recipe, new[] { "example.gif" })) supported.Insert(0, "Animated GIFs");
        return string.Join(" / ", supported);
    }
    public static string Extensions(RecipeDefinition recipe)
    {
        if (recipe.Steps.All(s => s.Kind is RecipeStepKind.Zip or RecipeStepKind.Rename)) return "*";
        var formats = new[] { "jpg", "jpeg", "png", "webp", "heic", "avif", "bmp", "tiff", "gif", "svg", "mp4", "mov", "mkv", "webm", "avi", "wmv", "mp3", "wav", "flac", "m4a", "aac", "ogg", "opus", "wma", "aiff", "pdf", "docx", "xlsx", "pptx" };
        return string.Join(",", formats.Where(ext => RecipeCapabilities.CanCompose(recipe, new[] { "example." + ext })).Select(ext => "." + ext));
    }
    public static string Output(RecipeDefinition recipe)
    {
        string output = "A finished copy of each selected file";
        foreach (var step in recipe.Steps)
        {
            if (step.Kind == RecipeStepKind.Zip) output = "One ZIP containing the finished files";
            else if (step.Kind is RecipeStepKind.ImagesToPdf or RecipeStepKind.ScanPdf) output = "One PDF containing all selected pages";
        }
        return output;
    }
    public static RecipeDefinition Photos() => new() { Name = "Photos ready to share", Steps = new()
    {
        new() { Kind = RecipeStepKind.ResizeImage }, new() { Kind = RecipeStepKind.ConvertImage },
        new() { Kind = RecipeStepKind.RemoveMetadata }, new() { Kind = RecipeStepKind.Rename, NamePattern = "Photo-{index}" }, new() { Kind = RecipeStepKind.Zip }
    } };
    public static RecipeDefinition Scans() => new() { Name = "Searchable document", Steps = new() { new() { Kind = RecipeStepKind.ScanPdf, Ocr = true } } };
    public static RecipeDefinition PhotosToSearchablePdf() => new() { Name = "Photos to searchable PDF", Steps = new()
    { new() { Kind = RecipeStepKind.ImagesToPdf }, new() { Kind = RecipeStepKind.ScanPdf, Ocr = true } } };
    public static RecipeDefinition Video() => new() { Name = "Video under 20 MB", Steps = new() { new() { Kind = RecipeStepKind.TargetSize, TargetBytes = 20 * 1048576 } } };
}

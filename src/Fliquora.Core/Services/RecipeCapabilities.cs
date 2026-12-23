using System.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

public static class RecipeCapabilities
{
    private static readonly HashSet<string> ImageFormats = new() { "jpg", "png", "webp", "avif", "tiff", "bmp" };
    private static readonly HashSet<string> MediaFormats = new() { "mp4", "mov", "mkv", "webm", "avi", "mp3", "wav", "flac", "m4a", "aac", "ogg", "opus" };
    // GIF can be processed both as an image and as video, so it is a distinct
    // candidate when checking whether any supported input can use a sequence.
    private static readonly string[] ExampleInputs = { ".png", ".gif", ".mp4", ".mp3", ".pdf", ".docx", "folder" };
    public static void Validate(RecipeDefinition recipe)
    {
        ValidateConfiguration(recipe);
        // Saving an action checks the data flowing between steps, independently of whether
        // an optional processor is present on this installation today.
        var attempts = ExampleInputs.Select(t => Analyze(recipe, new() { t }, requireEngines: false)).ToArray();
        if (attempts.All(a => a.Reason != null)) throw new ArgumentException(attempts.OrderByDescending(a => a.Step).First().Reason);
    }
    private static void ValidateConfiguration(RecipeDefinition recipe)
    {
        if (!Guid.TryParseExact(recipe.Id, "N", out _) || string.IsNullOrWhiteSpace(recipe.Name) || recipe.Name.Length > 60 || recipe.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("Use a recipe name of 1–60 characters without filename symbols.");
        if (recipe.Steps == null || recipe.Steps.Count is < 1 or > 12) throw new ArgumentException("A recipe needs 1–12 steps.");
        for (int i = 0; i < recipe.Steps.Count; i++)
        {
            var s = recipe.Steps[i];
            if (!Enum.IsDefined(s.Kind)) throw new ArgumentException("Unknown recipe step.");
            if (s.Kind == RecipeStepKind.Zip && i != recipe.Steps.Count - 1) throw new ArgumentException("ZIP must be the last step.");
            if (s.Kind == RecipeStepKind.ResizeImage && (s.Width is < 1 or > 10000 || s.Height is < 1 or > 10000)) throw new ArgumentException("Resize dimensions must be between 1 and 10,000 pixels.");
            if (s.Kind == RecipeStepKind.ConvertImage && !ImageFormats.Contains(s.Format)) throw new ArgumentException("Unsupported image recipe format.");
            if (s.Kind == RecipeStepKind.ConvertMedia && !MediaFormats.Contains(s.Format)) throw new ArgumentException("Unsupported media recipe format.");
            if (s.Quality is < 10 or > 95) throw new ArgumentException("Quality must be between 10 and 95.");
            if (s.Kind == RecipeStepKind.TargetSize) TargetSizeConverter.ValidateSize(s.TargetBytes);
            if (s.Kind == RecipeStepKind.ScanPdf && s.OcrLanguage is not ("ara" or "eng" or "ara+eng")) throw new ArgumentException("Choose Arabic, English or both for OCR.");
            if (s.Kind == RecipeStepKind.Rename) _ = Rename("sample", s.NamePattern, 1);
        }
    }
    public static string Rename(string name, string pattern, int index)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 120) throw new ArgumentException("Enter a name using {name} and/or {index}.");
        string result = pattern.Replace("{name}", name).Replace("{index}", index.ToString("D3"));
        if (result.Contains('{') || result.Contains('}') || result.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || string.IsNullOrWhiteSpace(result) || result.TrimEnd(' ', '.') != result || result.Length > 180 || result is "." or "..") throw new ArgumentException("Use a valid filename pattern with {name} and {index} only.");
        if (System.Text.RegularExpressions.Regex.IsMatch(result.Split('.')[0], "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)) throw new ArgumentException("This filename is reserved by Windows.");
        return result;
    }
    public static bool CanCompose(RecipeDefinition recipe, IEnumerable<string> paths)
    {
        try
        {
            ValidateConfiguration(recipe);
            var types = InputTypes(paths);
            return types.Count == 0
                ? ExampleInputs.Any(t => Analyze(recipe, new() { t }, requireEngines: false).Reason == null)
                : Analyze(recipe, types, requireEngines: false).Reason == null;
        }
        catch (ArgumentException) { return false; }
    }
    public static string? GetUnavailableReason(RecipeDefinition recipe, IEnumerable<string> paths)
    {
        try
        {
            Validate(recipe);
            var types = InputTypes(paths);
            if (types.Count > 0) return Analyze(recipe, types, requireEngines: true).Reason;
            var attempts = ExampleInputs.Select(t => Analyze(recipe, new() { t }, requireEngines: true)).ToArray();
            return attempts.Any(a => a.Reason == null) ? null : attempts.OrderByDescending(a => a.Step).First().Reason;
        }
        catch (ArgumentException ex) { return ex.Message; }
    }
    public static bool Supports(RecipeDefinition recipe, IEnumerable<string> paths) => GetUnavailableReason(recipe, paths) == null;

    private static List<string> InputTypes(IEnumerable<string> paths) => paths.Select(p => Directory.Exists(p) ? "folder" : Path.GetExtension(p).ToLowerInvariant()).ToList();

    private static (int Step, string? Reason) Analyze(RecipeDefinition recipe, List<string> types, bool requireEngines)
    {
        for (int index = 0; index < recipe.Steps.Count; index++)
        {
            var s = recipe.Steps[index];
            bool images = types.All(t => FliquoraCatalog.IsSupportedImage("file" + t));
            bool videos = types.All(t => MediaConverter.IsVideo("file" + t));
            bool media = types.All(t => MediaConverter.IsVideo("file" + t) || MediaConverter.IsAudio("file" + t));
            string stepName = s.Kind switch
            {
                RecipeStepKind.ResizeImage => "Resize images", RecipeStepKind.RemoveMetadata => "Remove image metadata",
                RecipeStepKind.ConvertImage => "Convert images", RecipeStepKind.TargetSize => "Compress to target size",
                RecipeStepKind.ConvertMedia => "Convert video / audio", RecipeStepKind.ImagesToPdf => "Combine images to PDF",
                RecipeStepKind.ScanPdf => s.Ocr ? "Searchable PDF (OCR)" : "Clean scanned pages",
                RecipeStepKind.Rename => "Rename results", RecipeStepKind.Zip => "Create ZIP", _ => s.Kind.ToString()
            };
            (int, string?) Incompatible(string expected) => (index, $"Step {index + 1} ({stepName}) needs {expected}. It would receive {Describe(types)}. Move it before the step that changes the file type, or choose a different step.");
            (int, string?) Missing(string reason) => (index, $"Step {index + 1} ({stepName}): {reason}");
            switch (s.Kind)
            {
                case RecipeStepKind.ResizeImage:
                case RecipeStepKind.RemoveMetadata:
                    if (!images) return Incompatible("images");
                    // HEIC is decoded but the packaged image engine saves edited copies as PNG.
                    types = types.Select(t => t == ".heic" ? ".png" : t).ToList(); break;
                case RecipeStepKind.ConvertImage:
                    if (!images) return Incompatible("images");
                    types = types.Select(_ => "." + s.Format).ToList(); break;
                case RecipeStepKind.TargetSize:
                    if (!types.All(t => FliquoraCatalog.IsSupportedImage("file" + t) || MediaConverter.IsVideo("file" + t))) return Incompatible("images or videos");
                    if (requireEngines && types.Any(t => !FliquoraCatalog.IsSupportedImage("file" + t)) && !MediaConverter.Available) return Missing("FFmpeg or FFprobe is missing. Repair the complete Fliquora installation, then try again.");
                    // This step runs per file. A GIF follows the still-image encoder even in
                    // a selection containing video, so track each output rather than the batch.
                    types = types.Select(t => FliquoraCatalog.IsSupportedImage("file" + t) ? (t is ".jpg" or ".jpeg" or ".webp" or ".avif" ? t : ".webp") : ".mp4").ToList(); break;
                case RecipeStepKind.ConvertMedia:
                    if (!media) return Incompatible("video or audio files");
                    if (!videos && s.Format is "mp4" or "mov" or "mkv" or "webm" or "avi") return Incompatible("videos to create a video file; an audio-only result cannot become a video");
                    if (requireEngines && !MediaConverter.Available) return Missing("FFmpeg or FFprobe is missing. Repair the complete Fliquora installation, then try again.");
                    types = types.Select(_ => "." + s.Format).ToList(); break;
                case RecipeStepKind.ImagesToPdf:
                    if (!images) return Incompatible("images");
                    types = new() { ".pdf" }; break;
                case RecipeStepKind.ScanPdf:
                    if (!types.All(t => t == ".pdf" || FliquoraCatalog.IsSupportedImage("file" + t))) return Incompatible("images or PDFs");
                    if (requireEngines && s.Ocr && !OcrService.Available) return Missing("the OCR language files or PDF font are missing or damaged. Repair the complete Fliquora installation. These steps can still be saved together.");
                    types = new() { ".pdf" }; break;
                case RecipeStepKind.Zip: types = new() { ".zip" }; break;
                case RecipeStepKind.Rename:
                    if (types.Contains("folder")) return Incompatible("files rather than folders");
                    break;
            }
        }
        return (recipe.Steps.Count, null);
    }
    private static string Describe(List<string> types) => string.Join(" / ", types.Distinct().Select(t => t == "folder" ? "folders" : t == ".pdf" ? "PDFs" : t == ".zip" ? "a ZIP archive" : t.Length > 1 ? t[1..].ToUpperInvariant() + " files" : "files without a recognized extension"));
    public static List<WheelTarget> Customize(IEnumerable<WheelTarget> targets, WheelType mode, AutomationSettings settings, IReadOnlyList<string> files)
    {
        var list = targets.ToList();
        if (mode == WheelType.Tools)
            list.InsertRange(0, settings.Recipes.Where(r => r.ShowOnWheel && Supports(r, files)).Select(r => new WheelTarget("recipe:" + r.Id, r.Name, r.Name, string.Join(" → ", r.Steps), isTool: true) { Recipe = r.Copy() }));
        if (!settings.Wheels.TryGetValue(mode, out var prefs)) return list;
        return list.Where(t => !prefs.Hidden.Contains(t.Id)).OrderBy(t => { int n = prefs.Order.IndexOf(t.Id); return n < 0 ? int.MaxValue : n; }).ToList();
    }
}

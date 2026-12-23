using System.IO;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Core.Converters;

public sealed class RecipeConverter : IFileConverter
{
    private readonly IFileConverter[] _engines = { new TargetSizeConverter(), new PdfConverter(), new ImageConverter(), new MediaConverter(), new ArchiveConverter() };
    public bool CanHandle(string source, WheelTarget target) => target.Recipe != null && target.Id == "recipe:" + target.Recipe.Id;

    public async Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress)
    {
        using var transaction = new GeneratedOutput(); using var workspace = new ProcessingWorkspace();
        try
        {
            var recipe = job.Target.Recipe?.Copy() ?? throw new ArgumentException("The recipe is missing.");
            RecipeCapabilities.Validate(recipe);
            var files = (job.SourceFilePaths.Count > 0 ? job.SourceFilePaths : new[] { job.SourceFilePath }).ToList();
            if (RecipeCapabilities.GetUnavailableReason(recipe, files) is { } unavailable) throw new NotSupportedException(unavailable);
            foreach (string file in files) if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("Choose actual files instead of linked files/folders.");
            for (int stepIndex = 0; stepIndex < recipe.Steps.Count; stepIndex++)
            {
                ct.ThrowIfCancellationRequested(); var step = recipe.Steps[stepIndex];
                string stepDirectory = Path.Combine(workspace.Path, stepIndex.ToString("D2")); Directory.CreateDirectory(stepDirectory);
                var next = new List<string>();
                if (step.Kind == RecipeStepKind.Rename)
                {
                    for (int i = 0; i < files.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        string name = RecipeCapabilities.Rename(Path.GetFileNameWithoutExtension(files[i]), step.NamePattern, i + 1);
                        string destination = ImageConverter.GenerateUniquePath(stepDirectory, name, Path.GetExtension(files[i]));
                        await CopyFile(files[i], destination, ct); next.Add(destination);
                    }
                }
                else
                {
                    var operation = Operation(step);
                    bool combined = step.Kind is RecipeStepKind.Zip or RecipeStepKind.ImagesToPdf or RecipeStepKind.ScanPdf;
                    int count = combined ? 1 : files.Count;
                    for (int i = 0; i < count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var engine = _engines.FirstOrDefault(e => e.CanHandle(files[i], operation)) ?? throw new NotSupportedException("A recipe step is not supported for its intermediate result.");
                        int index = i, stage = stepIndex;
                        var result = await engine.ExecuteAsync(new() { SourceFilePath = files[i], SourceFilePaths = combined ? files.ToArray() : new[] { files[i] }, OutputDirectory = stepDirectory, Target = operation.Copy() }, ct,
                            new InlineProgress(v => progress?.Report((stage + (index + Math.Clamp(v, 0, 1)) / count) / recipe.Steps.Count)));
                        if (!result.Success) throw new InvalidOperationException($"Step {stepIndex + 1} ({step}): {result.Message}");
                        if (!File.Exists(result.OutputPath)) throw new InvalidDataException("A recipe step did not produce a file.");
                        next.Add(result.OutputPath);
                    }
                }
                if (stepIndex > 0) workspace.ReleaseStep(stepIndex - 1);
                files = next;
            }
            string folder = transaction.Folder(job.OutputDirectory ?? Path.GetDirectoryName(job.SourceFilePath)!, recipe.Name + " Results");
            foreach (string file in files) { ct.ThrowIfCancellationRequested(); await CopyFile(file, ImageConverter.GenerateUniquePath(folder, Path.GetFileNameWithoutExtension(file), Path.GetExtension(file)), ct); }
            string published = transaction.Commit(ct); progress?.Report(1);
            return new() { Success = true, OutputPath = published, Message = $"{recipe.Steps.Count} steps completed · {files.Count} final file(s). Originals preserved." };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new() { Message = "Recipe: " + ex.Message }; }
    }
    public static WheelTarget Operation(RecipeStep s) => s.Kind switch
    {
        RecipeStepKind.ResizeImage => new("resize50", "Resize", "Resize", isTool: true) { ImageWidth = s.Width, ImageHeight = s.Height, OnlyShrink = true },
        RecipeStepKind.ConvertImage or RecipeStepKind.ConvertMedia => new(s.Format, s.Format, "Convert") { ImageQuality = s.Quality },
        RecipeStepKind.RemoveMetadata => new("metadata", "Metadata", "Remove metadata", isTool: true),
        RecipeStepKind.Zip => new("zip", "ZIP", "Create ZIP"),
        RecipeStepKind.ImagesToPdf => new("createPDF", "PDF", "Combine images", isTool: true),
        RecipeStepKind.ScanPdf => new("scanPDF", "Scan", "Scan PDF", isTool: true) { ScanAutoPerspective = true, ScanCleanShadows = true, ScanOcr = s.Ocr, OcrLanguage = s.OcrLanguage },
        RecipeStepKind.TargetSize => new("targetSize", "Target size", "Compress to target", isTool: true) { TargetSizeBytes = s.TargetBytes },
        _ => throw new NotSupportedException("Unknown processing step.")
    };
    private static async Task CopyFile(string source, string destination, CancellationToken ct)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        await input.CopyToAsync(output, ct);
    }
    private sealed class InlineProgress(Action<double> callback) : IProgress<double> { public void Report(double value) => callback(value); }
}

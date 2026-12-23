using System.Windows;
using System.Windows.Controls;
using Fliquora.Core.Models;

namespace Fliquora.Desktop.Views;

internal static class RecipeStepEditor
{
    public static RecipeStep? Edit(Window owner, RecipeStep original)
    {
        var step = original.Copy();
        var dialog = WorkflowForms.Dialog("Configure " + KindName(step.Kind), out var body, out var error, out var save);
        dialog.Owner = owner;
        var width = new TextBox { Text = step.Width.ToString() }; var height = new TextBox { Text = step.Height.ToString() };
        var format = WorkflowForms.Choices(step.Kind == RecipeStepKind.ConvertMedia ? new[] { "mp4", "mov", "mkv", "webm", "avi", "mp3", "wav", "flac", "m4a", "aac", "ogg", "opus" } : new[] { "webp", "jpg", "png", "avif", "tiff", "bmp" }, step.Format);
        var quality = new TextBox { Text = step.Quality.ToString() };
        var pattern = new TextBox { Text = step.NamePattern };
        bool megabytes = step.TargetBytes >= 1048576;
        var size = new TextBox { Text = (step.TargetBytes / (megabytes ? 1048576d : 1024d)).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) }; var unit = WorkflowForms.Choices(new[] { "KB", "MB" }, megabytes ? "MB" : "KB");
        var ocr = new CheckBox { Content = "Make PDF searchable with offline OCR", IsChecked = step.Ocr };
        var language = WorkflowForms.Choices(new[] { "Arabic + English", "English", "Arabic" }, step.OcrLanguage switch { "eng" => "English", "ara" => "Arabic", _ => "Arabic + English" });
        switch (step.Kind)
        {
            case RecipeStepKind.ResizeImage:
                body.Children.Add(WorkflowForms.Text("Fit inside these dimensions. Aspect ratio is preserved.", muted: true));
                WorkflowForms.Label(body, "Maximum width (px)", width); WorkflowForms.Label(body, "Maximum height (px)", height); break;
            case RecipeStepKind.ConvertImage:
            case RecipeStepKind.ConvertMedia:
                WorkflowForms.Label(body, "Output format", format);
                if (step.Kind == RecipeStepKind.ConvertImage) WorkflowForms.Label(body, "Quality (10–95; lossy formats)", quality);
                body.Children.Add(WorkflowForms.Text("Each step receives the previous step's result. Only compatible recipes appear for a selection. Image processing uses the first frame.", muted: true)); break;
            case RecipeStepKind.Rename:
                WorkflowForms.Label(body, "Filename pattern (extension is kept)", pattern);
                body.Children.Add(WorkflowForms.Text("Use {name} for the current name and {index} for 001, 002… Example: Client-{index}. Duplicate names receive a number.", muted: true)); break;
            case RecipeStepKind.TargetSize:
                WorkflowForms.Label(body, "Maximum size per image/video", size); WorkflowForms.Label(body, "Unit", unit);
                body.Children.Add(WorkflowForms.Text("Images use the best tested quality meeting the target, with a 35 quality floor. Other image formats become WebP. Video becomes MP4, maximum 1080p. Targets that cannot be met fail clearly; originals are kept.", muted: true)); break;
            case RecipeStepKind.ScanPdf:
                body.Children.Add(WorkflowForms.Text("Correct detected document edges, reduce shadows and straighten text. Pages without confident edge detection keep their full frame. Review representative files before enabling unattended scanning.", muted: true));
                body.Children.Add(ocr); WorkflowForms.Label(body, "Language on your pages", language); break;
            case RecipeStepKind.RemoveMetadata:
                body.Children.Add(WorkflowForms.Text("Remove image profiles including EXIF and GPS. This does not remove information visibly printed in the image.", muted: true)); break;
            case RecipeStepKind.Zip:
                body.Children.Add(WorkflowForms.Text("Pack all results into one ZIP. ZIP must be the final step. A folder workflow should use manual batches when several files belong in the same package.", muted: true)); break;
            case RecipeStepKind.ImagesToPdf:
                body.Children.Add(WorkflowForms.Text("Combine all images in selection order into one PDF. For a folder workflow, use manual batches so you can decide when the set is complete.", muted: true)); break;
        }
        save.Click += (_, _) =>
        {
            try
            {
                if (step.Kind == RecipeStepKind.ResizeImage) { step.Width = WorkflowForms.Integer(width, "Width", 1, 10000); step.Height = WorkflowForms.Integer(height, "Height", 1, 10000); }
                if (step.Kind is RecipeStepKind.ConvertImage or RecipeStepKind.ConvertMedia) step.Format = (string)format.SelectedItem;
                if (step.Kind == RecipeStepKind.ConvertImage) step.Quality = WorkflowForms.Integer(quality, "Quality", 10, 95);
                if (step.Kind == RecipeStepKind.Rename) { _ = Fliquora.Core.Services.RecipeCapabilities.Rename("sample", pattern.Text, 1); step.NamePattern = pattern.Text; }
                if (step.Kind == RecipeStepKind.TargetSize) step.TargetBytes = WorkflowForms.Bytes(size, unit);
                if (step.Kind == RecipeStepKind.ScanPdf) { step.Ocr = ocr.IsChecked == true; step.OcrLanguage = (string)language.SelectedItem switch { "English" => "eng", "Arabic" => "ara", _ => "ara+eng" }; }
                dialog.DialogResult = true;
            }
            catch (Exception ex) { error.Text = ex.Message; }
        };
        return dialog.ShowDialog() == true ? step : null;
    }
    public static string KindName(RecipeStepKind kind) => kind switch
    {
        RecipeStepKind.ResizeImage => "Resize images", RecipeStepKind.ConvertImage => "Convert images", RecipeStepKind.RemoveMetadata => "Remove image metadata", RecipeStepKind.Rename => "Rename results", RecipeStepKind.Zip => "Create ZIP", RecipeStepKind.ImagesToPdf => "Combine images into one PDF", RecipeStepKind.TargetSize => "Compress to a size limit", RecipeStepKind.ConvertMedia => "Convert video or audio", RecipeStepKind.ScanPdf => "Recognize text (OCR) / clean pages", _ => kind.ToString()
    };
}

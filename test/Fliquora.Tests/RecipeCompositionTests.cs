using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using ImageMagick;
using ImageMagick.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Fliquora.Tests;

public sealed class RecipeCompositionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "FliquoraComposition_" + Guid.NewGuid().ToString("N"));
    public RecipeCompositionTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Images_To_Pdf_Then_Ocr_Is_A_Valid_Sequence_And_Retains_Pdf_Type_After_Rename()
    {
        var recipe = SearchablePdf();
        RecipeCapabilities.Validate(recipe);
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { "one.jpg", "two.png" }));
        Assert.True(RecipeCapabilities.CanCompose(recipe, Array.Empty<string>()));
        Assert.True(RecipeCapabilities.Supports(recipe, new[] { "one.jpg", "two.png" }), RecipeCapabilities.GetUnavailableReason(recipe, new[] { "one.jpg", "two.png" }));
        Assert.False(RecipeCapabilities.CanCompose(recipe, new[] { "source.mp3" }));
    }

    [Fact]
    public void Composing_Ocr_Remains_Valid_While_Runtime_Readiness_Is_Reported_Separately()
    {
        var recipe = SearchablePdf();
        RecipeCapabilities.Validate(recipe);
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { "scan.png" }));
        Assert.True(RecipeCapabilities.CanCompose(recipe, Array.Empty<string>()));
        foreach (string[] selection in new[] { new[] { "scan.png" }, Array.Empty<string>() })
        {
            string? reason = RecipeCapabilities.GetUnavailableReason(recipe, selection);
            if (OcrService.Available) Assert.Null(reason);
            else
            {
                Assert.Contains("OCR language files", reason);
                Assert.Contains("missing or damaged", reason);
                Assert.Contains("These steps can still be saved together", reason);
                Assert.DoesNotContain("needs images", reason);
                Assert.False(RecipeCapabilities.Supports(recipe, selection));
            }
        }
    }

    [Fact]
    public void Incompatible_Following_Step_Identifies_The_Pdf_Result_And_Required_Input()
    {
        var recipe = new RecipeDefinition { Steps = new()
        {
            new() { Kind = RecipeStepKind.ImagesToPdf }, new() { Kind = RecipeStepKind.ResizeImage }
        } };
        string error = Assert.Throws<ArgumentException>(() => RecipeCapabilities.Validate(recipe)).Message;
        Assert.Contains("Step 2", error); Assert.Contains("needs images", error); Assert.Contains("PDFs", error);
        Assert.False(RecipeCapabilities.CanCompose(recipe, new[] { "one.png" }));
        Assert.False(RecipeCapabilities.Supports(recipe, new[] { "one.png" }));
    }

    [Fact]
    public void Audio_Extraction_Cannot_Be_Followed_By_A_Video_Only_Step()
    {
        var recipe = new RecipeDefinition { Steps = new()
        {
            new() { Kind = RecipeStepKind.ConvertMedia, Format = "mp3" },
            new() { Kind = RecipeStepKind.ConvertMedia, Format = "mp4" }
        } };
        string error = Assert.Throws<ArgumentException>(() => RecipeCapabilities.Validate(recipe)).Message;
        Assert.Contains("Step 2", error); Assert.Contains("audio-only", error);
        recipe.Steps[1].Format = "wav";
        RecipeCapabilities.Validate(recipe);
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { "source.mp4" }));
    }

    [Fact]
    public void Image_Video_Dual_Format_Transitions_Use_The_Actual_Intermediate_Extension()
    {
        var recipe = new RecipeDefinition { Steps = new()
        {
            new() { Kind = RecipeStepKind.ResizeImage }, new() { Kind = RecipeStepKind.ConvertMedia, Format = "mp4" }
        } };
        RecipeCapabilities.Validate(recipe);
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { "animation.gif" }));
        Assert.False(RecipeCapabilities.CanCompose(recipe, new[] { "photo.png" }));
        recipe.Steps.Insert(1, new() { Kind = RecipeStepKind.ConvertImage, Format = "webp" });
        Assert.Throws<ArgumentException>(() => RecipeCapabilities.Validate(recipe));
    }

    [Fact]
    public void Target_Size_Tracks_Each_Output_In_A_Mixed_Image_And_Video_Selection()
    {
        var recipe = new RecipeDefinition { Steps = new() { new() { Kind = RecipeStepKind.TargetSize }, new() { Kind = RecipeStepKind.Rename }, new() { Kind = RecipeStepKind.Zip } } };
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { "photo.png", "video.mp4" }));
        recipe.Steps.RemoveAt(2);
        recipe.Steps.Add(new() { Kind = RecipeStepKind.ConvertMedia, Format = "mp3" });
        Assert.False(RecipeCapabilities.CanCompose(recipe, new[] { "animation.gif", "video.mp4" }));
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { "video.mp4" }));
    }

    [Fact]
    public async Task Running_With_The_Wrong_Input_Explains_The_Failing_Step_And_Creates_No_Result()
    {
        string source = Path.Combine(_root, "unsupported.txt"); await File.WriteAllTextAsync(source, "This is not an image.");
        var recipe = SearchablePdf();
        var result = await new RecipeConverter().ExecuteAsync(new()
        {
            SourceFilePath = source,
            Target = new("recipe:" + recipe.Id, recipe.Name, recipe.Name, isTool: true) { Recipe = recipe }
        }, default, null);
        Assert.False(result.Success); Assert.Contains("Step 1", result.Message); Assert.Contains("needs images", result.Message);
        Assert.Single(Directory.GetFileSystemEntries(_root));
    }

    [Theory]
    [InlineData("scan.png")]
    [InlineData("scan.pdf")]
    public void Ocr_Already_Accepts_Images_Or_Pdfs_Without_A_Preceding_Conversion(string source)
    {
        var recipe = new RecipeDefinition { Steps = new()
        {
            new() { Kind = RecipeStepKind.ScanPdf, Ocr = true, OcrLanguage = "ara+eng" },
            new() { Kind = RecipeStepKind.Rename }, new() { Kind = RecipeStepKind.Zip }
        } };
        RecipeCapabilities.Validate(recipe);
        Assert.True(RecipeCapabilities.CanCompose(recipe, new[] { source }));
    }

    [Fact]
    public async Task Two_Images_Through_Pdf_Ocr_Rename_And_Zip_Produce_One_Searchable_Pdf_And_Preserve_Originals()
    {
        string[] sources = { Page("first.png", "Invoice number 12345"), Page("second.jpg", "Delivery number 67890") };
        byte[][] originalHashes = sources.Select(f => SHA256.HashData(File.ReadAllBytes(f))).ToArray();
        var recipe = SearchablePdf(); recipe.Steps.Add(new() { Kind = RecipeStepKind.Zip });
        var target = new WheelTarget("recipe:" + recipe.Id, recipe.Name, recipe.Name, isTool: true) { Recipe = recipe };
        var result = await new RecipeConverter().ExecuteAsync(new()
        {
            SourceFilePath = sources[0], SourceFilePaths = sources, OutputDirectory = _root, Target = target
        }, default, null);
        Assert.True(result.Success, result.Message);
        string zipPath = Assert.Single(Directory.GetFiles(result.OutputPath));
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = Assert.Single(zip.Entries); Assert.Equal("Searchable-001.pdf", entry.Name);
        using var content = new MemoryStream(); using (var entryStream = entry.Open()) await entryStream.CopyToAsync(content);
        content.Position = 0;
        using (var pdf = UglyToad.PdfPig.PdfDocument.Open(content.ToArray()))
        {
            Assert.Equal(2, pdf.NumberOfPages);
            Assert.Contains("Invoice", string.Join(" ", pdf.GetPage(1).GetWords().Select(w => w.Text)), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("12345", string.Join(" ", pdf.GetPage(1).GetWords().Select(w => w.Text)));
            Assert.Contains("Delivery", string.Join(" ", pdf.GetPage(2).GetWords().Select(w => w.Text)), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("67890", string.Join(" ", pdf.GetPage(2).GetWords().Select(w => w.Text)));
        }
        content.Position = 0;
        using (var document = PdfReader.Open(content, PdfDocumentOpenMode.Import))
        {
            var streams = document.Internals.GetAllObjects().OfType<PdfDictionary>()
                .Where(d => d.Elements.ContainsKey("/FontFile2"))
                .Select(d => d.Elements.GetDictionary("/FontFile2")!.Stream.UnfilteredValue).ToArray();
            Assert.NotEmpty(streams);
            Assert.All(streams, bytes => Assert.True(bytes.Length >= 12 &&
                (bytes.AsSpan(0, 4).SequenceEqual(new byte[] { 0, 1, 0, 0 }) || bytes.AsSpan(0, 4).SequenceEqual("OTTO"u8)),
                "The searchable PDF must embed a real sfnt font, rather than a Git symlink filename."));
        }
        for (int i = 0; i < sources.Length; i++) Assert.Equal(originalHashes[i], SHA256.HashData(File.ReadAllBytes(sources[i])));
        Assert.Equal(3, Directory.GetFileSystemEntries(_root).Length);
    }

    private string Page(string name, string text)
    {
        string path = Path.Combine(_root, name);
        using var image = new MagickImage(MagickColors.White, 1100, 500);
        image.Draw(new Drawables().Font("Arial").FontPointSize(58).FillColor(MagickColors.Black)
            .Text(65, 160, text).FontPointSize(36).Text(65, 270, "Fliquora document composition test"));
        image.Quality = 95; image.Write(path); return path;
    }
    private static RecipeDefinition SearchablePdf() => new() { Name = "Searchable invoice", Steps = new()
    {
        new() { Kind = RecipeStepKind.ImagesToPdf },
        new() { Kind = RecipeStepKind.ScanPdf, Ocr = true, OcrLanguage = "eng" },
        new() { Kind = RecipeStepKind.Rename, NamePattern = "Searchable-{index}" }
    } };
}

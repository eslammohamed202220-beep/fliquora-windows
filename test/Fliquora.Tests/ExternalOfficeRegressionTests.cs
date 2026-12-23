using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;
using PdfSharp.Pdf.IO;
using Fliquora.Core.Converters;

namespace Fliquora.Tests;

public sealed class ExternalPresentationTheoryAttribute : TheoryAttribute
{
    public ExternalPresentationTheoryAttribute()
    {
        if (!File.Exists(Environment.GetEnvironmentVariable("FLIQUORA_TEST_PRESENTATION")))
            Skip = "Set FLIQUORA_TEST_PRESENTATION to an explicitly selected local regression document.";
    }
}

public sealed class ExternalOfficeRegressionTests
{
    [ExternalPresentationTheory]
    [InlineData("pdf")][InlineData("presentationText")][InlineData("officeImages")]
    public async Task Selected_Local_Presentation_Exports_Without_Modifying_Original(string format)
    {
        string source = Environment.GetEnvironmentVariable("FLIQUORA_TEST_PRESENTATION")!;
        byte[] before;
        using (var input = File.OpenRead(source)) before = SHA256.HashData(input);
        string output = Path.Combine(Path.GetTempPath(), "FliquoraExternalRegression_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        try
        {
            int slides; bool hasRasterImages;
            using (var zip = ZipFile.OpenRead(source))
            {
                using var entry = zip.GetEntry("ppt/presentation.xml")!.Open();
                slides = XDocument.Load(entry).Descendants().Count(e => e.Name.LocalName == "sldId");
                string[] extensions = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".avif", ".heic"];
                hasRasterImages = zip.Entries.Any(e => e.FullName.StartsWith("ppt/media/", StringComparison.OrdinalIgnoreCase) && extensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()));
            }
            IFileConverter converter = format == "pdf" ? new OfficeConverter() : new OfficeNativeConverter();
            var result = await converter.ExecuteAsync(new() { SourceFilePath = source, OutputDirectory = output, Target = new(format, format, format) }, default, null);
            if (format == "officeImages" && !hasRasterImages)
            {
                Assert.False(result.Success); Assert.Contains("No embedded raster images", result.Message);
                Assert.Empty(Directory.GetFileSystemEntries(output));
            }
            else if (format == "pdf")
            {
                Assert.True(result.Success, result.Message);
                using var pdf = PdfReader.Open(result.OutputPath, PdfDocumentOpenMode.Import);
                Assert.Equal(slides, pdf.PageCount);
            }
            else if (format == "presentationText") { Assert.True(result.Success, result.Message); Assert.Contains("SLIDE " + slides, File.ReadAllText(result.OutputPath)); }
            else { Assert.True(result.Success, result.Message); Assert.NotEmpty(Directory.GetFiles(result.OutputPath)); }
            using var unchanged = File.OpenRead(source);
            Assert.Equal(before, SHA256.HashData(unchanged));
        }
        finally { Directory.Delete(output, true); }
    }
}

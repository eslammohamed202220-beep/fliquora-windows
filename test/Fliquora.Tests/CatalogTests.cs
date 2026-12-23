using System.Linq;
using Fliquora.Core.Models;
using Fliquora.Core.Services;
using Xunit;

namespace Fliquora.Tests;

public class CatalogTests
{
    [Theory]
    [InlineData("photo.jpg", FileCategory.Image)]
    [InlineData("picture.png", FileCategory.Image)]
    [InlineData("animation.webp", FileCategory.Image)]
    [InlineData("sound.mp3", FileCategory.Audio)]
    [InlineData("studio.wav", FileCategory.Audio)]
    [InlineData("clip.mp4", FileCategory.Video)]
    [InlineData("movie.mov", FileCategory.Video)]
    [InlineData("document.pdf", FileCategory.Pdf)]
    [InlineData("readme.txt", FileCategory.Document)]
    [InlineData("archive.zip", FileCategory.Archive)]
    public void DetectCategory_Classifies_Correctly(string fileName, FileCategory expected)
    {
        var category = FliquoraCatalog.DetectCategory(fileName);
        Assert.Equal(expected, category);
    }

    [Fact]
    public void GetTargets_ForImage_ReturnsExpectedConversions()
    {
        var targets = FliquoraCatalog.GetTargetsForSingleFile("test.jpg", WheelType.Conversions);
        Assert.NotEmpty(targets);

        // Should not offer converting jpg to jpg
        Assert.DoesNotContain(targets, t => t.Id == "jpg");

        // Only formats supported by the native encoder may be offered.
        Assert.Contains(targets, t => t.Id == "png");
        Assert.Contains(targets, t => t.Id == "webp");
        Assert.Contains(targets, t => t.Id == "avif");
        Assert.Contains(targets, t => t.Id == "pdf");
        Assert.Contains(targets, t => t.Id == "bmp");
    }

    [Fact]
    public void GetTargets_ForImageTools_ReturnsEditingTools()
    {
        var targets = FliquoraCatalog.GetTargetsForSingleFile("test.png", WheelType.Tools);
        Assert.NotEmpty(targets);
        Assert.Contains(targets, t => t.Id == "compress");
        Assert.Contains(targets, t => t.Id == "metadata");
        Assert.Contains(targets, t => t.Id == "resize50");
        Assert.Contains(targets, t => t.Id == "editImage");
    }

    [Fact]
    public void GetFileActions_ContainsStandardShellActions()
    {
        var actions = FliquoraCatalog.GetFileActions();
        Assert.Contains(actions, a => a.Id == "float");
        Assert.Contains(actions, a => a.Id == "copyPath");
        Assert.Contains(actions, a => a.Id == "terminal");
        Assert.Contains(actions, a => a.Id == "explorer");
    }
}

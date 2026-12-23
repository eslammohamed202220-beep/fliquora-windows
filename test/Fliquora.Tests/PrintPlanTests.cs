using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class PrintPlanTests
{
    [Fact]
    public void Print_Wheel_Accepts_Mixed_Pdf_And_Photos_And_Rejects_Unsupported_Batches()
    {
        Assert.Equal(4, FliquoraCatalog.GetTargets(new[] { "page.pdf", "photo.jpg", "scan.png" }, WheelType.Print).Count);
        Assert.Equal(4, FliquoraCatalog.GetTargets(new[] { "page.pdf", "invoice.docx" }, WheelType.Print).Count);
        Assert.Empty(FliquoraCatalog.GetTargets(new[] { "audio.mp3" }, WheelType.Print));
        Assert.Equal(4, FliquoraCatalog.GetTargets(Array.Empty<string>(), WheelType.Print).Count);
    }
    [Fact]
    public void Ranges_Preserve_Requested_Order_Deduplicate_And_Filter_Original_Page_Numbers()
    {
        Assert.Equal(new[] { 4, 0, 1, 2 }, PrintPlan.Pages("5,1-3,2", 6));
        Assert.Equal(new[] { 4, 2, 0 }, PrintPlan.Pages("1-5", 6, "Odd pages", true));
        Assert.Equal(new[] { 1, 3, 5 }, PrintPlan.Pages("", 6, "Even pages"));
    }
    [Theory]
    [InlineData("0")][InlineData("1-99")][InlineData("3-1")][InlineData("1,,2")][InlineData("all")][InlineData("-1")]
    public void Invalid_Ranges_Are_Rejected(string range) => Assert.Throws<ArgumentException>(() => PrintPlan.Pages(range, 5));
    [Fact]
    public void Empty_Subset_And_Invalid_Layouts_Are_Rejected()
    {
        Assert.Throws<ArgumentException>(() => PrintPlan.Pages("1", 2, "Even pages"));
        Assert.Throws<ArgumentException>(() => PrintPlan.Sides(new[] { 0, 1 }, 3));
        Assert.Equal(new[] { 4 }, PrintPlan.Sides(new[] { 0, 1, 2, 3, 4 }, 2)[2]);
    }
    [Fact]
    public void Page_Fitting_Preserves_Aspect_Ratio_And_Stays_Inside_The_Printable_Box()
    {
        var fit = PrintPlan.Fit(1000, 500, 20, 20, 800, 1000, false);
        Assert.Equal(800, fit.Width); Assert.Equal(400, fit.Height); Assert.Equal(320, fit.Y);
        var original = PrintPlan.Fit(100, 100, 0, 0, 500, 500, true); Assert.Equal(100, original.Width); Assert.Equal(200, original.X);
    }
    [Fact]
    public void Booklet_Imposes_Fronts_And_Backs_With_Blank_Padding()
    {
        var sides = PrintPlan.Booklet(Enumerable.Range(0, 7).ToArray());
        Assert.Equal(new[] { -1, 0 }, sides[0]); Assert.Equal(new[] { 1, 6 }, sides[1]);
        Assert.Equal(new[] { 5, 2 }, sides[2]); Assert.Equal(new[] { 3, 4 }, sides[3]);
        Assert.Equal(new[] { 3, 0 }, PrintPlan.Booklet(new[] { 0, 1, 2, 3 })[0]);
        Assert.Equal(new[] { 0, 3 }, PrintPlan.Booklet(new[] { 0, 1, 2, 3 }, rightBinding: true)[0]);
        Assert.True(PrintPlan.CanStage("slides.pptx")); Assert.False(PrintPlan.Supports("slides.pptx"));
        Assert.Throws<ArgumentException>(() => PrintPlan.Booklet(Array.Empty<int>()));
    }
}

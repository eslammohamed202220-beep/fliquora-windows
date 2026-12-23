using System;
using System.Windows.Media;
using Fliquora.Core.Geometry;
using Xunit;

namespace Fliquora.Tests;

public class GeometryTests
{
    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(10)]
    public void GetPetalSvgPath_Generates_Valid_Wpf_Geometry(int count)
    {
        for (int i = 0; i < count; i++)
        {
            string svg = FliquoraMath.GetPetalSvgPath(i, count);
            Assert.False(string.IsNullOrWhiteSpace(svg));
            Assert.Contains("M", svg);
            Assert.Contains("L", svg);
            Assert.Contains("A", svg);
            Assert.Contains("Z", svg);

            // Verify WPF can parse it without exceptions
            var geom = Geometry.Parse(svg);
            Assert.NotNull(geom);
            Assert.False(geom.IsEmpty());
        }
    }

    [Fact]
    public void HitTest_InsideInnerRadius_ReturnsNull()
    {
        // Points inside inner hole (radius < 48.6) should return null
        var result = FliquoraMath.HitTest(0, 0, 8);
        Assert.Null(result);

        var result2 = FliquoraMath.HitTest(20, 20, 8);
        Assert.Null(result2);
    }

    [Fact]
    public void HitTest_OutsideOuterRadius_ReturnsNull()
    {
        // Points outside outer radius (radius > 119.5) should return null
        var result = FliquoraMath.HitTest(200, 200, 8);
        Assert.Null(result);
    }

    [Fact]
    public void HitTest_WithinValidRing_ReturnsValidIndex()
    {
        // Distance ~80 px, top center (y = -80, x = 0)
        // Slice 0 starts at top (-pi/2)
        var result = FliquoraMath.HitTest(0, -80, 8);
        Assert.NotNull(result);
        Assert.InRange(result.Value, 0, 7);
    }
}

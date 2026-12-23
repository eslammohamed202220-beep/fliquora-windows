using System;
using System.Globalization;
using System.Windows;

namespace Fliquora.Core.Geometry;

/// <summary>
/// Exact mathematical geometry calculations from Fliquora for Mac
/// for creating the rounded glass petal paths and pixel-perfect hit testing.
/// </summary>
public static class FliquoraMath
{
    // Exact dimensions from Fliquora for Mac (viewBox 300x300)
    public const double Inner = 48.0 * 0.8 * 1.1 + 8.0 * 0.8;      // ~ 48.64
    public const double Outer = 166.0 * 0.8 * 0.9;                  // ~ 119.52
    public const double Backdrop = 166.0 * 0.8 * 0.9 + 8.0 * 0.8;   // ~ 125.92
    public const double Gap = 5.0 * 0.8;                            // ~ 4.0
    public const double Corner = 28.0 * 0.8 * 0.9;                  // ~ 20.16
    public const double LabelRadius = 50.0 * 0.8 + (Outer - (50.0 * 0.8)) * 0.56; // ~ 84.5

    public static double F(int e, int t)
    {
        return (t == 3 ? Math.PI : Math.PI / 2.0) - Math.PI * 2.0 * e / t;
    }

    public static Point Be(double r, double theta)
    {
        return new Point(Math.Cos(theta) * r, -Math.Sin(theta) * r);
    }

    /// <summary>
    /// Generates the exact SVG Path string for petal 'index' out of 'totalCount' slices.
    /// Uses rounded corners and smooth arc segments identical to the original app.
    /// </summary>
    public static string GetPetalSvgPath(int index, int totalCount)
    {
        double a = F(index, totalCount);
        double n = Math.PI * 2.0 / totalCount;
        double l = a - n / 2.0;
        double s = a + n / 2.0;

        double R(double j) => Math.Asin(Math.Min(0.95, Gap / 2.0 / Math.Max(j, Gap / 2.0 + 0.01)));

        double d = l + R(Outer);
        double i = s - R(Outer);
        double c = l + R(Inner);
        double g = s - R(Inner);

        double f = Math.Min(0.15, (i - d) * 0.24);
        double u = Math.Min(0.18, (g - c) * 0.18);
        double v = Inner / Math.Max(0.01, Math.Cos(u));
        double y = v + Inner * Math.Tan(u);
        double o = Outer - Corner;

        string W(double rad, double angle)
        {
            var pt = Be(rad, angle);
            return string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####}", pt.X, pt.Y);
        }

        int largeArcOuter = (i - f - d - f) > Math.PI ? 1 : 0;
        int largeArcInner = (g - u - c - u) > Math.PI ? 1 : 0;

        return string.Format(CultureInfo.InvariantCulture,
            "M {0} L {1} Q {2} {3} A {4:0.####},{4:0.####} 0 {5} 0 {6} Q {7} {8} L {9} Q {10} {11} A {12:0.####},{12:0.####} 0 {13} 1 {14} Q {15} {16} Z",
            W(y, l + R(y)),
            W(o, l + R(o)),
            W(Outer, d),
            W(Outer, d + f),
            Outer,
            largeArcOuter,
            W(Outer, i - f),
            W(Outer, i),
            W(o, s - R(o)),
            W(y, s - R(y)),
            W(v, s - R(v)),
            W(Inner, g - u),
            Inner,
            largeArcInner,
            W(Inner, c + u),
            W(v, l + R(v)),
            W(y, l + R(y))
        );
    }

    /// <summary>
    /// Exact mathematical hit-testing from Fliquora:
    /// Returns the slice index (0 to totalCount-1) or null if cursor is outside the ring or in a gap.
    /// </summary>
    public static int? HitTest(double x, double y, int totalCount)
    {
        double n = Math.Sqrt(x * x + y * y);
        if (totalCount == 0 || n < Inner || n > Outer)
        {
            return null;
        }

        double l = Math.Atan2(-y, x);
        double s = Math.PI * 2.0 / totalCount;
        double f0 = F(0, totalCount);

        double r = ((f0 - l) % (Math.PI * 2.0) + Math.PI * 2.0) % (Math.PI * 2.0);
        int d = (int)Math.Round(r / s) % totalCount;

        double angleDiff = Math.Abs(Math.Atan2(Math.Sin(l - F(d, totalCount)), Math.Cos(l - F(d, totalCount))));
        double maxAllowedAngle = s / 2.0 - Math.Asin(Gap / 2.0 / n);

        if (angleDiff > maxAllowedAngle)
        {
            return null; // In gap
        }

        return d;
    }

    public static Point GetLabelCenter(int index, int totalCount)
    {
        double angle = F(index, totalCount);
        return Be(LabelRadius, angle);
    }
}

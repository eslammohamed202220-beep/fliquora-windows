using System.IO;
using ImageMagick;

namespace Fliquora.Core.Converters;

/// <summary>Bright-document detection with conservative fallback and user-adjustable normalized corners.</summary>
public static class DocumentPerspective
{
    public static double[]? Detect(MagickImage original)
    {
        using var preview = original.Clone(); preview.Thumbnail(900, 900); preview.ColorSpace = ColorSpace.Gray; preview.Depth = 8;
        byte[] data = preview.ToByteArray(MagickFormat.Gray); int w = (int)preview.Width, h = (int)preview.Height;
        if (w < 16 || h < 16 || data.Length != w * h) return null;
        int[] histogram = new int[256]; foreach (byte value in data) histogram[value]++;
        double sum = 0; for (int i = 0; i < 256; i++) sum += i * histogram[i];
        int background = 0, threshold = 0; double backgroundSum = 0, maximum = 0;
        for (int i = 0; i < 255; i++)
        {
            background += histogram[i]; if (background == 0) continue; int foreground = data.Length - background; if (foreground == 0) break;
            backgroundSum += i * histogram[i]; double delta = backgroundSum / background - (sum - backgroundSum) / foreground;
            double variance = background * (double)foreground * delta * delta;
            if (variance > maximum) { maximum = variance; threshold = i; }
        }
        if (maximum < data.Length * (double)data.Length * 10 || threshold > 245) return null;
        var visited = new bool[data.Length]; var queue = new int[data.Length];
        int largest = 0; double[]? result = null;
        for (int seed = 0; seed < data.Length; seed++)
        {
            if (visited[seed] || data[seed] <= threshold) continue;
            int head = 0, tail = 1; queue[0] = seed; visited[seed] = true;
            int tl = seed, tr = seed, br = seed, bl = seed;
            while (head < tail)
            {
                int p = queue[head++], x = p % w, y = p / w;
                if (x + y < tl % w + tl / w) tl = p;
                if (x - y > tr % w - tr / w) tr = p;
                if (x + y > br % w + br / w) br = p;
                if (y - x > bl / w - bl % w) bl = p;
                void Visit(int n) { if (!visited[n] && data[n] > threshold) { visited[n] = true; queue[tail++] = n; } }
                if (x > 0) Visit(p - 1); if (x + 1 < w) Visit(p + 1); if (y > 0) Visit(p - w); if (y + 1 < h) Visit(p + w);
            }
            if (tail <= largest || tail < data.Length * .18 || tail > data.Length * .96) continue;
            double[] corners = { tl % w / (double)(w - 1), tl / w / (double)(h - 1), tr % w / (double)(w - 1), tr / w / (double)(h - 1), br % w / (double)(w - 1), br / w / (double)(h - 1), bl % w / (double)(w - 1), bl / w / (double)(h - 1) };
            try { Validate(corners); largest = tail; result = corners; } catch (ArgumentException) { }
        }
        return result;
    }
    public static void Validate(double[] corners)
    {
        if (corners.Length != 8 || corners.Any(v => !double.IsFinite(v) || v < 0 || v > 1)) throw new ArgumentException("Choose four document corners inside the image.");
        double area = 0;
        for (int i = 0; i < 4; i++)
        {
            int a = i * 2, b = (i + 1) % 4 * 2, c = (i + 2) % 4 * 2;
            if ((corners[b] - corners[a]) * (corners[c + 1] - corners[b + 1]) - (corners[b + 1] - corners[a + 1]) * (corners[c] - corners[b]) <= .0001) throw new ArgumentException("Corners must form a non-crossing page: top left, top right, bottom right, bottom left.");
            area += corners[a] * corners[b + 1] - corners[b] * corners[a + 1];
        }
        if (area / 2 < .04) throw new ArgumentException("Select a document covering at least 4% of the image.");
    }
    public static void Apply(MagickImage image, double[] corners)
    {
        Validate(corners); double w = image.Width - 1, h = image.Height - 1;
        double Distance(int a, int b) => Math.Sqrt(Math.Pow((corners[a] - corners[b]) * w, 2) + Math.Pow((corners[a + 1] - corners[b + 1]) * h, 2));
        uint width = (uint)Math.Max(2, Math.Round(Math.Max(Distance(0, 2), Distance(6, 4))));
        uint height = (uint)Math.Max(2, Math.Round(Math.Max(Distance(0, 6), Distance(2, 4))));
        if ((long)width * height > 40_000_000) throw new InvalidDataException("The corrected page exceeds 40 megapixels.");
        var points = new[] { corners[0] * w, corners[1] * h, 0d, 0d, corners[2] * w, corners[3] * h, width - 1d, 0d, corners[4] * w, corners[5] * h, width - 1d, height - 1d, corners[6] * w, corners[7] * h, 0d, height - 1d };
        image.VirtualPixelMethod = VirtualPixelMethod.White;
        image.Distort(new DistortSettings(DistortMethod.Perspective) { Viewport = new MagickGeometry(0, 0, width, height) }, points);
        image.ResetPage();
    }
    public static void CleanShadows(MagickImage image)
    {
        image.ColorSpace = ColorSpace.sRGB; image.Depth = 8;
        byte[] pixels = image.ToByteArray(MagickFormat.Rgb);
        int w = (int)image.Width, h = (int)image.Height, tile = 64, cols = (w + tile - 1) / tile, rows = (h + tile - 1) / tile;
        var levels = new double[cols * rows];
        for (int ty = 0; ty < rows; ty++) for (int tx = 0; tx < cols; tx++)
        {
            var histogram = new int[256]; int n = 0;
            for (int y = ty * tile; y < Math.Min(h, (ty + 1) * tile); y += 2) for (int x = tx * tile; x < Math.Min(w, (tx + 1) * tile); x += 2)
            { int p = (y * w + x) * 3; histogram[(pixels[p] * 299 + pixels[p + 1] * 587 + pixels[p + 2] * 114) / 1000]++; n++; }
            int cumulative = 0, level = 255;
            for (; level > 0; level--) { cumulative += histogram[level]; if (cumulative >= n * .08) break; }
            levels[ty * cols + tx] = Math.Max(60, level);
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            double gx = Math.Clamp(x / (double)tile - .5, 0, cols - 1), gy = Math.Clamp(y / (double)tile - .5, 0, rows - 1);
            int x0 = (int)gx, y0 = (int)gy, x1 = Math.Min(cols - 1, x0 + 1), y1 = Math.Min(rows - 1, y0 + 1);
            double fx = gx - x0, fy = gy - y0;
            double level = (levels[y0 * cols + x0] * (1 - fx) + levels[y0 * cols + x1] * fx) * (1 - fy) + (levels[y1 * cols + x0] * (1 - fx) + levels[y1 * cols + x1] * fx) * fy;
            int p = (y * w + x) * 3;
            for (int c = 0; c < 3; c++) pixels[p + c] = (byte)Math.Clamp(Math.Round(pixels[p + c] * 250 / level), 0, 255);
        }
        image.Read(pixels, new MagickReadSettings { Format = MagickFormat.Rgb, Width = (uint)w, Height = (uint)h, Depth = 8 });
    }
}

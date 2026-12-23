using System.IO;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

public static class PrintPlan
{
    public static bool Supports(string path) => !Directory.Exists(path) &&
        (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase) || FliquoraCatalog.IsSupportedImage(path));
    public static bool CanStage(string path) => Supports(path) || !Directory.Exists(path) && Path.GetExtension(path).ToLowerInvariant() is ".docx" or ".pptx" or ".xlsx";
    public static List<WheelTarget> Targets(IReadOnlyList<string> files)
    {
        if (files.Count > 0 && !files.All(CanStage)) return new();
        return new()
        {
            new("print", "PRINT", "Print PDFs and photos", "Choose a printer, review the preview and send the selected pages.", isAction: true),
            new("printBW", "B&W", "Print in black and white", "Start with grayscale printing. Review the printer and pages before sending.", isAction: true),
            new("printTwo", "2 PER SIDE", "Print two pages per side", "Save paper by placing two pages on each side. Review before printing.", isAction: true),
            new("printFour", "4 PER SIDE", "Print four pages per side", "Place four pages on each side, in selection order.", isAction: true)
        };
    }
    public static int[] Pages(string? range, int total, string subset = "All pages", bool reverse = false)
    {
        if (total is < 1 or > 1000) throw new ArgumentException("Printing supports 1–1,000 source pages per batch.");
        var result = new List<int>(); var seen = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(range)) result.AddRange(Enumerable.Range(0, total));
        else
        {
            if (range.Length > 4000) throw new ArgumentException("The page range is too long.");
            foreach (string part in range.Split(',', StringSplitOptions.TrimEntries))
            {
                var ends = part.Split('-', StringSplitOptions.TrimEntries);
                if (ends.Length is < 1 or > 2 || !int.TryParse(ends[0], out int first) || first < 1 || first > total)
                    throw new ArgumentException($"Use page numbers from 1 to {total}, for example 1-3, 5.");
                int last = first;
                if (ends.Length == 2 && (!int.TryParse(ends[1], out last) || last < first || last > total))
                    throw new ArgumentException($"Use an ascending range inside 1–{total}, for example 1-3, 5.");
                for (int page = first - 1; page < last; page++) if (seen.Add(page)) result.Add(page);
            }
        }
        result = result.Where(p => subset switch { "Odd pages" => p % 2 == 0, "Even pages" => p % 2 == 1, _ => true }).ToList();
        if (reverse) result.Reverse();
        if (result.Count == 0) throw new ArgumentException("No pages match this range and odd/even selection.");
        return result.ToArray();
    }
    public static int[][] Sides(int[] pages, int perSide)
    {
        if (perSide is not (1 or 2 or 4)) throw new ArgumentException("Choose 1, 2 or 4 pages per side.");
        return pages.Chunk(perSide).Select(chunk => chunk.ToArray()).ToArray();
    }
    public static int[][] Booklet(int[] pages, bool rightBinding = false)
    {
        if (pages.Length is < 1 or > 1000) throw new ArgumentException("A booklet needs 1–1,000 pages.");
        int padded = (pages.Length + 3) / 4 * 4;
        var ordered = Enumerable.Repeat(-1, padded).ToArray(); Array.Copy(pages, ordered, pages.Length);
        var sides = new List<int[]>();
        for (int sheet = 0; sheet < padded / 4; sheet++)
        { int left = sheet * 2, right = padded - 1 - left; sides.Add(new[] { ordered[right], ordered[left] }); sides.Add(new[] { ordered[left + 1], ordered[right - 1] }); }
        if (rightBinding) foreach (var side in sides) Array.Reverse(side);
        return sides.ToArray();
    }
    public static (double X, double Y, double Width, double Height) Fit(double width, double height, double x, double y, double boxWidth, double boxHeight, bool actualSize)
    {
        if (width <= 0 || height <= 0 || boxWidth <= 0 || boxHeight <= 0) throw new ArgumentException("Invalid printable dimensions.");
        double scale = Math.Min(boxWidth / width, boxHeight / height);
        if (actualSize) scale = Math.Min(1, scale);
        return (x + (boxWidth - width * scale) / 2, y + (boxHeight - height * scale) / 2, width * scale, height * scale);
    }
}

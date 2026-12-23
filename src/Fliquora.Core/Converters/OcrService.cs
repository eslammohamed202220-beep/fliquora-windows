using System.IO;
using ImageMagick;
using Tesseract;

namespace Fliquora.Core.Converters;

public static class OcrService
{
    private static readonly SemaphoreSlim Limit = new(1, 1);
    public static string DataDirectory => Environment.GetEnvironmentVariable("FLIQUORA_OCR_DATA") ?? Path.Combine(AppContext.BaseDirectory, "Assets", "Ocr");
    public static bool Available
    {
        get
        {
            try
            {
                if (!new[] { "ara.traineddata", "eng.traineddata" }.All(f => File.Exists(Path.Combine(DataDirectory, f)))) return false;
                using var font = File.OpenRead(Path.Combine(DataDirectory, "pdf.ttf"));
                Span<byte> header = stackalloc byte[12];
                if (font.Read(header) != header.Length || !header[..4].SequenceEqual(new byte[] { 0, 1, 0, 0 })) return false;
                int tables = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(header[4..6]);
                return tables > 0 && font.Length >= 12 + 16 * tables;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
    public static async Task<IDisposable> ReserveAsync(CancellationToken ct) { await Limit.WaitAsync(ct); return new Reservation(); }
    private sealed class Reservation : IDisposable { public void Dispose() => Limit.Release(); }
    public sealed class Document : IDisposable
    {
        private readonly TesseractEngine _engine;
        private readonly IResultRenderer _renderer;
        private readonly IDisposable _document;
        public int PagesWithText { get; private set; }
        public Document(string pdfPath, string language)
        {
            if (!Available) throw new FileNotFoundException("OCR language files or the PDF font are missing or damaged. Repair the complete Fliquora installation.");
            if (language is not ("ara" or "eng" or "ara+eng")) throw new ArgumentException("Choose Arabic, English or both.");
            _engine = new TesseractEngine(DataDirectory, language, EngineMode.LstmOnly);
            try
            {
                _engine.SetVariable("user_defined_dpi", 200);
                _renderer = ResultRenderer.CreatePdfRenderer(Path.Combine(Path.GetDirectoryName(pdfPath)!, Path.GetFileNameWithoutExtension(pdfPath)), DataDirectory, false);
                _document = _renderer.BeginDocument("Scanned document");
            }
            catch { _engine.Dispose(); throw; }
        }
        public void AddPage(MagickImage image, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested(); image.Density = new Density(200); image.Depth = 8;
            using var pixels = Pix.LoadFromMemory(image.ToByteArray(MagickFormat.Png));
            using var page = _engine.Process(pixels, PageSegMode.Auto);
            string text = page.GetText(); ct.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(text)) PagesWithText++;
            if (!_renderer.AddPage(page)) throw new InvalidDataException("OCR could not write the searchable page.");
        }
        public void Dispose() { try { _document.Dispose(); } finally { try { _renderer.Dispose(); } finally { _engine.Dispose(); } } }
    }
}

using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

/// <summary>Read-only Open XML tools. Never starts Office or evaluates a formula.</summary>
public sealed class OfficeNativeConverter : IFileConverter
{
    private static readonly HashSet<string> RasterExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".avif", ".heic" };

    public bool CanHandle(string source, WheelTarget target)
    {
        string extension = Path.GetExtension(source).ToLowerInvariant();
        return !target.IsAction && (extension == ".pptx" && target.Id is "presentationText" or "officeImages" or "presentationSummary" or "cleanOfficeProperties" ||
            extension == ".xlsx" && target.Id is "sheetsCSV" or "sheetsTSV" or "workbookSummary" or "officeImages" or "cleanOfficeProperties" ||
            extension == ".docx" && target.Id is "wordText" or "wordHtml" or "officeImages" or "documentSummary" or "cleanOfficeProperties");
    }

    public Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken ct, IProgress<double>? progress) => Task.Run(() =>
    {
        using var output = new GeneratedOutput();
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!CanHandle(job.SourceFilePath, job.Target)) throw new NotSupportedException("Unsupported native Office tool.");
            OfficeConverter.ValidateDocument(job.SourceFilePath);
            using var package = ZipFile.OpenRead(job.SourceFilePath);
            string directory = job.OutputDirectory ?? Path.GetDirectoryName(job.SourceFilePath)!;
            string name = Path.GetFileNameWithoutExtension(job.SourceFilePath);
            switch (job.Target.Id)
            {
                case "cleanOfficeProperties":
                    string clean = output.File(directory, name + " Clean properties", Path.GetExtension(job.SourceFilePath).TrimStart('.'));
                    WriteCleanProperties(package, clean, ct);
                    break;
                case "wordText": case "wordHtml":
                    bool html = job.Target.Id == "wordHtml";
                    string wordPath = output.File(directory, name + " Text", html ? "html" : "txt");
                    var paragraphs = WordParagraphs(package).ToArray();
                    using (var writer = new StreamWriter(wordPath, false, new UTF8Encoding(true)))
                    {
                        if(html) writer.WriteLine("<!doctype html><html><head><meta charset=\"utf-8\"><title>Document text</title></head><body>");
                        foreach(string paragraph in paragraphs)
                        {
                            ct.ThrowIfCancellationRequested();
                            writer.WriteLine(html ? "<p>" + System.Net.WebUtility.HtmlEncode(paragraph) + "</p>" : paragraph);
                        }
                        if(html)writer.WriteLine("</body></html>");
                    }
                    break;
                case "documentSummary":
                    var document = OpenXmlParts.Read(package, "word/document.xml")!;
                    var bodyText = WordParagraphs(package).ToArray();
                    string wordSummary = output.File(directory, name + " Summary", "txt");
                    File.WriteAllText(wordSummary, $"DOCUMENT SUMMARY\nBody paragraphs: {bodyText.Length}\nBody words (whitespace count): {bodyText.Sum(p=>p.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Length)}\nTables: {document.Descendants().Count(e=>e.Name.LocalName=="tbl")}\nEmbedded images: {package.Entries.Count(e=>e.FullName.StartsWith("word/media/")&&e.Name.Length>0)}\nHeaders, footers, comments and page layout are not counted.\n", new UTF8Encoding(true));
                    break;
                case "presentationSummary":
                    var presentation = OpenXmlParts.Read(package, "ppt/presentation.xml")!;
                    string slideSummary = output.File(directory, name + " Summary", "txt");
                    File.WriteAllText(slideSummary, $"PRESENTATION SUMMARY\nSlides: {presentation.Descendants().Count(e=>e.Name.LocalName=="sldId")}\nNotes parts: {package.Entries.Count(e=>e.FullName.StartsWith("ppt/notesSlides/notesSlide")&&e.FullName.EndsWith(".xml"))}\nEmbedded raster images: {package.Entries.Count(e=>e.FullName.StartsWith("ppt/media/")&&RasterExtensions.Contains(Path.GetExtension(e.Name)))}\n", new UTF8Encoding(true));
                    break;
                case "presentationText":
                    string textPath = output.File(directory, name + " Text", "txt");
                    WritePresentationText(package, textPath, ct, progress);
                    break;
                case "officeImages":
                    string imagesPath = output.Folder(directory, name + " Images");
                    string prefix=Path.GetExtension(job.SourceFilePath).ToLowerInvariant() switch { ".xlsx"=>"xl/media/", ".docx"=>"word/media/", _=>"ppt/media/" };
                    ExtractImages(package, prefix, imagesPath, ct, progress);
                    break;
                case "sheetsCSV": case "sheetsTSV":
                    bool tsv = job.Target.Id == "sheetsTSV";
                    string sheetsPath = output.Folder(directory, name + (tsv ? " TSV" : " CSV"));
                    int index = 0;
                    foreach (var sheet in ReadSheets(package, ct))
                    {
                        string safe = SafeName(sheet.Name);
                        using var writer = new StreamWriter(Path.Combine(sheetsPath, $"{++index:00} {safe}." + (tsv ? "tsv" : "csv")), false, new UTF8Encoding(true));
                        foreach (var row in sheet.Rows)
                        {
                            ct.ThrowIfCancellationRequested();
                            var fields = Enumerable.Range(0, sheet.Columns).Select(column => Quote(row.GetValueOrDefault(column, "")));
                            writer.WriteLine(string.Join(tsv ? '\t' : ',', fields));
                        }
                        progress?.Report(Math.Min(.95, .1 + index * .01));
                    }
                    if (index == 0) throw new InvalidDataException("The workbook has no visible worksheets.");
                    break;
                case "workbookSummary":
                    string summary = output.File(directory, name + " Summary", "txt");
                    using (var writer = new StreamWriter(summary, false, new UTF8Encoding(true)))
                    {
                        writer.WriteLine("WORKBOOK SUMMARY");
                        writer.WriteLine("Visible sheets only. Stored values are read locally; formulas are not recalculated.");
                        foreach (var sheet in ReadSheets(package, ct))
                            writer.WriteLine($"{sheet.Name}: {sheet.Rows.Count} rows, {sheet.Columns} columns, {sheet.Formulas} formulas");
                    }
                    break;
            }
            ct.ThrowIfCancellationRequested();
            string result = output.Commit(ct);
            progress?.Report(1);
            return new ConversionResult { Success = true, OutputPath = result };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) { return new ConversionResult { Message = "Office tools: " + error.Message }; }
    }, ct);

    private static string SafeName(string name)
    {
        string safe = new(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        safe = safe.Trim().TrimEnd('.');
        return safe.Length == 0 ? "Sheet" : safe[..Math.Min(80, safe.Length)];
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private static IEnumerable<string> WordParagraphs(ZipArchive package)
    {
        XNamespace word="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var document=OpenXmlParts.Read(package,"word/document.xml")!;
        foreach(var paragraph in document.Descendants(word+"body").Descendants(word+"p"))
            yield return string.Concat(paragraph.Descendants().Select(e=>e.Name==word+"t"?e.Value:e.Name==word+"tab"?"\t":e.Name==word+"br"?"\n":""));
    }

    private static void WriteCleanProperties(ZipArchive source,string destination,CancellationToken ct)
    {
        using var result=ZipFile.Open(destination,ZipArchiveMode.Create);
        foreach(var entry in source.Entries)
        {
            ct.ThrowIfCancellationRequested();
            using var output=result.CreateEntry(entry.FullName,CompressionLevel.Optimal).Open();
            if(entry.FullName is "docProps/core.xml" or "docProps/app.xml" or "docProps/custom.xml")
            {
                var xml=OpenXmlParts.Read(source,entry.FullName)!;
                if(entry.FullName=="docProps/custom.xml")xml.Root?.RemoveNodes();
                else foreach(var element in xml.Root?.Elements().Where(e=>e.Name.LocalName is "creator" or "lastModifiedBy" or "title" or "subject" or "description" or "keywords" or "revision" or "lastPrinted" or "created" or "modified" or "Company" or "Manager" or "HyperlinkBase" or "Template").ToArray()??Array.Empty<XElement>())element.Remove();
                xml.Save(output);
            }
            else { using var input=entry.Open();input.CopyTo(output); }
        }
    }

    private static void WritePresentationText(ZipArchive package, string destination, CancellationToken ct, IProgress<double>? progress)
    {
        var presentation = OpenXmlParts.Read(package, "ppt/presentation.xml")!;
        var relationships = OpenXmlParts.Relationships(package, "ppt/presentation.xml");
        var slides = presentation.Descendants().Where(e => e.Name.LocalName == "sldId").ToArray();
        if (slides.Length == 0 || slides.Length > 1000) throw new InvalidDataException("Text export supports 1–1,000 slides.");
        using var writer = new StreamWriter(destination, false, new UTF8Encoding(true));
        for (int index = 0; index < slides.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            string id = slides[index].Attributes().First(a => a.Name.LocalName == "id" && a.Name.NamespaceName.Contains("relationships")).Value;
            if (!relationships.TryGetValue(id, out string? part)) throw new InvalidDataException("Missing presentation slide relationship.");
            writer.WriteLine($"SLIDE {index + 1}");
            WriteParagraphs(OpenXmlParts.Read(package, part)!, writer);
            string relPart = part[..(part.LastIndexOf('/') + 1)] + "_rels/" + part[(part.LastIndexOf('/') + 1)..] + ".rels";
            var slideRelationships = OpenXmlParts.Read(package, relPart, false);
            var notes = slideRelationships?.Root?.Elements().FirstOrDefault(e => ((string?)e.Attribute("Type"))?.EndsWith("/notesSlide", StringComparison.Ordinal) == true);
            if (notes != null && !string.Equals((string?)notes.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
            {
                string notesPart = OpenXmlParts.Resolve(part, (string)notes.Attribute("Target")!);
                writer.WriteLine("NOTES"); WriteParagraphs(OpenXmlParts.Read(package, notesPart)!, writer);
            }
            writer.WriteLine(); progress?.Report(.95 * (index + 1) / slides.Length);
        }
    }

    private static void WriteParagraphs(XDocument xml, TextWriter writer)
    {
        foreach (var paragraph in xml.Descendants().Where(e => e.Name.LocalName == "p"))
        {
            string text = string.Concat(paragraph.Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));
            if (text.Length != 0) writer.WriteLine(text);
        }
    }

    private static void ExtractImages(ZipArchive package, string prefix, string destination, CancellationToken ct, IProgress<double>? progress)
    {
        var images = package.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            e.Name.Length != 0 && RasterExtensions.Contains(Path.GetExtension(e.Name))).ToArray();
        if (images.Length == 0) throw new InvalidDataException("No embedded raster images were found. Linked images and vector/animated media are not downloaded or converted by this tool.");
        if (images.Length > 5000) throw new InvalidDataException("Image extraction supports up to 5,000 images.");
        for (int index = 0; index < images.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            string name = $"{index + 1:0000} " + SafeName(Path.GetFileNameWithoutExtension(images[index].Name)) + Path.GetExtension(images[index].Name).ToLowerInvariant();
            using var source = images[index].Open(); using var file = File.Create(Path.Combine(destination, name));
            source.CopyTo(file);
            progress?.Report(.95 * (index + 1) / images.Length);
        }
    }

    private sealed record Sheet(string Name, List<Dictionary<int, string>> Rows, int Columns, int Formulas);
    private static IEnumerable<Sheet> ReadSheets(ZipArchive package, CancellationToken ct)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var strings = OpenXmlParts.Read(package, "xl/sharedStrings.xml", false)?.Descendants(ns + "si")
            .Select(e => string.Concat(e.Descendants(ns + "t").Select(t => t.Value))).ToArray() ?? Array.Empty<string>();
        var relations = OpenXmlParts.Relationships(package, "xl/workbook.xml");
        var sheets = OpenXmlParts.Read(package, "xl/workbook.xml")!.Descendants(ns + "sheet")
            .Where(e => (string?)e.Attribute("state") is not ("hidden" or "veryHidden")).ToArray();
        if (sheets.Length == 0 || sheets.Length > 100) throw new InvalidDataException("Native workbook tools support 1–100 visible sheets.");
        foreach (var sheet in sheets)
        {
            ct.ThrowIfCancellationRequested();
            string id = (string)sheet.Attribute(r + "id")!;
            if (!relations.TryGetValue(id, out string? part)) throw new InvalidDataException("Missing worksheet relationship.");
            var xml = OpenXmlParts.Read(package, part)!;
            var rows = new List<Dictionary<int, string>>(); int columns = 1, formulas = 0, populated = 0;
            foreach (var row in xml.Descendants(ns + "sheetData").Elements(ns + "row"))
            {
                ct.ThrowIfCancellationRequested();
                int rowNumber = (int?)row.Attribute("r") ?? rows.Count + 1;
                if (rowNumber <= rows.Count || rowNumber > 25000) throw new InvalidDataException("Native sheet export supports ordered rows up to row 25,000.");
                while (rows.Count < rowNumber - 1) rows.Add(new());
                var cells = new Dictionary<int, string>(); int sequential = 0;
                foreach (var cell in row.Elements(ns + "c"))
                {
                    if (++populated > 1000000) throw new InvalidDataException("A worksheet exceeds the one-million-cell export limit.");
                    string reference = (string?)cell.Attribute("r") ?? "";
                    int column = 0; foreach (char c in reference) { if (c is < 'A' or > 'Z') break; column = checked(column * 26 + c - 'A' + 1); }
                    column = column == 0 ? sequential : column - 1; sequential = column + 1;
                    if (column >= 256 || cells.ContainsKey(column)) throw new InvalidDataException("A worksheet has duplicate cells or exceeds 256 export columns.");
                    string type = (string?)cell.Attribute("t") ?? "";
                    string value = cell.Element(ns + "v")?.Value ?? "";
                    if (type == "s")
                    {
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int stringIndex) || stringIndex < 0 || stringIndex >= strings.Length) throw new InvalidDataException("Invalid shared-string reference.");
                        value = strings[stringIndex];
                    }
                    else if (type == "inlineStr") value = string.Concat(cell.Descendants(ns + "t").Select(t => t.Value));
                    else if (type == "b") value = value == "1" ? "TRUE" : "FALSE";
                    if (cell.Element(ns + "f") != null) { formulas++; if (value.Length == 0) value = "[formula needs recalculation]"; }
                    if (value.Length > 32767) throw new InvalidDataException("A cell exceeds the supported Excel text limit.");
                    // Protect text when exported files are reopened in a spreadsheet application.
                    if (type is "s" or "str" or "inlineStr" && value.TrimStart().Length > 0 && "=+-@".Contains(value.TrimStart()[0])) value = "'" + value;
                    cells[column] = value; columns = Math.Max(columns, column + 1);
                }
                rows.Add(cells);
            }
            yield return new Sheet((string?)sheet.Attribute("name") ?? "Sheet", rows, columns, formulas);
        }
    }
}

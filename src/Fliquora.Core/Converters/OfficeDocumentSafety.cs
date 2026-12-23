using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;

namespace Fliquora.Core.Converters;

/// <summary>Bounded package inspection before invoking Office or reading XML locally.</summary>
public static class OfficeDocumentSafety
{
    public static void Validate(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".xlsx" or ".pptx" or ".docx"))
            throw new NotSupportedException("Use a macro-free DOCX, XLSX or PPTX document.");
        using var file = File.OpenRead(path);
        long remaining = 1024L * 1024 * 1024;
        Inspect(file, 0, ref remaining);
    }

    private static void Inspect(Stream stream, int depth, ref long remaining)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > 20000) throw new InvalidDataException("This Office package contains too many parts.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            // Empty directory records are normal in Office/LibreOffice archives, not embedded objects.
            if (entry.Name.Length == 0) continue;
            string name = entry.FullName.ToLowerInvariant();
            if (!names.Add(name) || name.StartsWith('/') || name.Contains('\\') || name.Split('/').Any(p => p is "." or ".."))
                throw new InvalidDataException("The Office package has an invalid or duplicate part path.");
            if (entry.Length > remaining) throw new InvalidDataException("This Office document exceeds the expanded-size limit.");
            remaining -= entry.Length;
            if (name.Contains("vbaproject") || name.Contains("/macrosheets/") || name.Contains("/activex/"))
                throw new InvalidDataException("Macro or ActiveX content is not supported for offline export. Save a macro-free copy first.");
            if (name.Contains("/externallinks/") || name.EndsWith("connections.xml") || name.Contains("/querytables/"))
                throw new InvalidDataException("External workbook/data connections are not supported. Save a copy with local values first.");
            if (name.Contains("/embeddings/"))
            {
                // Embedded chart workbooks are passive Open XML, unlike executable OLE/ActiveX binaries.
                if (!name.EndsWith(".xlsx") || depth >= 2 || entry.Length > 64 * 1024 * 1024)
                    throw new InvalidDataException("An unsupported embedded object is present. Only bounded, macro-free embedded XLSX chart data is supported.");
                using var nested = new MemoryStream();
                using (var input = entry.Open()) input.CopyTo(nested);
                nested.Position = 0;
                Inspect(nested, depth + 1, ref remaining);
            }
            if (name.EndsWith(".rels")) InspectRelationships(entry);
            if (name.StartsWith("xl/worksheets/") && name.EndsWith(".xml")) InspectFormulas(entry);
            if (name.StartsWith("word/") && name.EndsWith(".xml")) InspectWordFields(entry);
        }
    }

    private static XmlReader Reader(Stream stream, long maximum = 32 * 1024 * 1024) => XmlReader.Create(stream,
        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = maximum });

    private static void InspectRelationships(ZipArchiveEntry entry)
    {
        using var stream = entry.Open(); using var xml = Reader(stream, 8 * 1024 * 1024);
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "Relationship" ||
                !string.Equals(xml.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
            string type = xml.GetAttribute("Type") ?? "";
            string target = xml.GetAttribute("Target") ?? "";
            // A clickable web/mail link is not a linked image, OLE object or data source. It is never followed here.
            if (type.EndsWith("/hyperlink", StringComparison.Ordinal) && Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
                uri.Scheme is "https" or "http" or "mailto") continue;
            throw new InvalidDataException("A linked external resource is not supported offline. Embed the linked content or remove that link; ordinary web hyperlinks are supported.");
        }
    }

    private static void InspectFormulas(ZipArchiveEntry entry)
    {
        using var stream = entry.Open(); using var xml = Reader(stream);
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "f") continue;
            using var element = xml.ReadSubtree();
            element.Read();
            string formula = element.ReadElementContentAsString();
            if (formula.Contains('|') || Regex.IsMatch(formula, @"\b(?:WEBSERVICE|RTD|CALL|REGISTER\.ID)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException("This workbook contains an external-service or executable formula. Save a copy with local values before export.");
        }
    }

    private static void InspectWordFields(ZipArchiveEntry entry)
    {
        using var stream=entry.Open();using var xml=Reader(stream);
        var instructions=new System.Text.StringBuilder();
        const string word="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        while(xml.Read())
        {
            if(xml.NodeType!=XmlNodeType.Element||xml.NamespaceURI!=word)continue;
            if(xml.LocalName=="fldSimple")instructions.Append(' ').Append(xml.GetAttribute("instr",word)).Append(' ');
            else if(xml.LocalName=="fldChar")instructions.Append(' ');
            else if(xml.LocalName=="instrText"){using var part=xml.ReadSubtree();part.Read();instructions.Append(part.ReadElementContentAsString());}
        }
        // Runs can split a field command across several instruction elements.
        if(Regex.IsMatch(instructions.ToString(),@"\b(?:DDE(?:AUTO)?|INCLUDETEXT|INCLUDEPICTURE|DATABASE|LINK)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            throw new InvalidDataException("Linked or executable Word fields are not supported. Save a copy with local text and embedded images first.");
    }
}

using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Fliquora.Core.Converters;

internal static class OpenXmlParts
{
    public static XDocument? Read(ZipArchive package, string part, bool required = true)
    {
        var entry = package.GetEntry(part);
        if (entry == null) { if (required) throw new InvalidDataException("Missing Office part: " + part); return null; }
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024 });
        return XDocument.Load(reader);
    }

    public static string Resolve(string sourcePart, string target)
    {
        if (target.Contains('\\') || target.Contains('#')) throw new InvalidDataException("Unsupported Office part relationship.");
        if (!target.StartsWith('/') && Uri.TryCreate(target, UriKind.Absolute, out _)) throw new InvalidDataException("Expected a local Office part.");
        var uri = new Uri(new Uri("https://package.invalid/" + sourcePart), target);
        if (uri.Host != "package.invalid" || uri.Scheme != "https" || uri.Query.Length != 0) throw new InvalidDataException("Expected a local Office part.");
        return Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
    }

    public static Dictionary<string, string> Relationships(ZipArchive package, string sourcePart)
    {
        int slash = sourcePart.LastIndexOf('/');
        string rels = sourcePart[..(slash + 1)] + "_rels/" + sourcePart[(slash + 1)..] + ".rels";
        var xml = Read(package, rels);
        return xml!.Root!.Elements().Where(e => !string.Equals((string?)e.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(e => (string)e.Attribute("Id")!, e => Resolve(sourcePart, (string)e.Attribute("Target")!));
    }
}

using System.IO.Compression;
using System.Text;
using System.Xml;
using DocSharp.Binary.DocFileFormat;
using DocSharp.Binary.StructuredStorage.Reader;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Bridgeway.Web.Services.Listings;

internal static class CvReader
{
    public static async Task<byte[]?> ReadIndexAsync(string name, byte[] bytes, Guid fileId, IConfiguration? config, CancellationToken ct)
    {
        try
        {
            using var input = new MemoryStream(bytes, writable: false);
            var text = Path.GetExtension(name).ToLowerInvariant() switch
            {
                ".pdf" => ReadPdf(input, ct),
                ".docx" => ReadXml(input, ct),
                ".doc" => ReadBinary(input),
                _ => ""
            };
            if (string.IsNullOrWhiteSpace(text) || text.Length > 150_000) return null;
            var aliases = await CvSkillAliases.ExtractAsync(text, config, ct);
            return InternshipMatcher.Index(text + " " + aliases, fileId);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            // The parsers use different exceptions for malformed and encrypted files.
            return null;
        }
    }

    private static string ReadPdf(Stream input, CancellationToken ct)
    {
        using var pdf = PdfDocument.Open(input);
        if (pdf.NumberOfPages > 30) throw new InvalidDataException();
        var text = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            text.AppendLine(ContentOrderTextExtractor.GetText(page));
            if (text.Length > 150_000) throw new InvalidDataException();
        }
        return text.ToString();
    }

    private static string ReadXml(Stream input, CancellationToken ct)
    {
        using var zip = new ZipArchive(input);
        var body = zip.GetEntry("word/document.xml");
        if (body is null || body.Length > 4_000_000) throw new InvalidDataException();
        using var stream = body.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4_000_000
        });
        var text = new StringBuilder();
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.LocalName == "t") text.Append(xml.ReadString());
            if (xml.LocalName is "p" or "tab" or "br") text.Append(' ');
        }
        return text.ToString();
    }

    private static string ReadBinary(Stream input)
    {
        using var storage = new StructuredStorageReader(input);
        return new string(new WordDocument(storage, 0).Text.ToArray());
    }
}

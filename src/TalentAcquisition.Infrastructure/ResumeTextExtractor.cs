using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using TalentAcquisition.Application;
using UglyToad.PdfPig;

namespace TalentAcquisition.Infrastructure;

/// <summary>Reads plain text from PDF (PdfPig) and DOCX (zip + XML). Returns an empty string for unreadable/scanned files.</summary>
public sealed class ResumeTextExtractor : IResumeTextExtractor
{
    public async Task<string> ExtractTextAsync(Stream stream, string extension, CancellationToken cancellationToken = default)
    {
        try
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            return extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? FromPdf(buffer)
                 : extension.Equals(".docx", StringComparison.OrdinalIgnoreCase) ? FromDocx(buffer)
                 : string.Empty;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return string.Empty; }
    }

    private static string FromPdf(Stream stream)
    {
        var text = new StringBuilder();
        using var document = PdfDocument.Open(stream);
        foreach (var page in document.GetPages()) text.AppendLine(page.Text);
        return text.ToString();
    }

    private static string FromDocx(Stream stream)
    {
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null) return string.Empty;
        using var entryStream = entry.Open();
        var xml = XDocument.Load(entryStream);
        var text = new StringBuilder();
        foreach (var paragraph in xml.Descendants(w + "p"))
            text.AppendLine(string.Concat(paragraph.Descendants(w + "t").Select(t => t.Value)));
        return text.ToString();
    }
}

using UglyToad.PdfPig;
using TalentAcquisition.Application;

namespace TalentAcquisition.Infrastructure;

/// <summary>
/// Reads a text-based PDF question sheet. Lines are rebuilt from word positions (PdfPig's plain page text has no reliable line breaks),
/// then handed to <see cref="QuizPdfTextParser"/>. Extracted questions are never trusted blindly: they are stored for approval.
/// </summary>
public sealed class QuizQuestionExtractor : IQuizQuestionExtractor
{
    private const int MaxPages = 100;

    public Task<IReadOnlyList<PdfQuestionReview>> ExtractAsync(Stream pdf, CancellationToken cancellationToken = default)
    {
        var lines = new List<string>();
        try
        {
            using var document = PdfDocument.Open(pdf);
            if (document.NumberOfPages > MaxPages) throw new InvalidOperationException($"The PDF has more than {MaxPages} pages. Split it into smaller files.");
            foreach (var page in document.GetPages())
            {
                cancellationToken.ThrowIfCancellationRequested();
                lines.AddRange(PageLines(page));
            }
        }
        catch (InvalidOperationException) { throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException("The PDF could not be read. It may be damaged or password-protected.", ex);
        }
        if (lines.Count == 0) throw new InvalidOperationException("The PDF contains no selectable text (it may be a scanned image). Use a text-based PDF or import a CSV instead.");
        var questions = QuizPdfTextParser.Parse(lines, cancellationToken);
        if (questions.Count == 0) throw new InvalidOperationException("No numbered questions were found. Number them 1., 2., 3. and list options as A. B. C. D. with a \"Correct Answer: B\" line, or import a CSV.");
        return Task.FromResult(questions);
    }

    /// <summary>Groups the words of a page into visual lines (top to bottom, left to right).</summary>
    private static IEnumerable<string> PageLines(UglyToad.PdfPig.Content.Page page)
    {
        var words = page.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();
        if (words.Count == 0) yield break;
        var typical = words.Select(w => w.BoundingBox.Height).OrderBy(h => h).ElementAt(words.Count / 2);
        var tolerance = Math.Max(2.0, typical * 0.55);
        var current = new List<UglyToad.PdfPig.Content.Word>();
        double? y = null;
        foreach (var word in words.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left))
        {
            if (y is null || Math.Abs(word.BoundingBox.Bottom - y.Value) <= tolerance) { current.Add(word); y ??= word.BoundingBox.Bottom; }
            else { yield return string.Join(" ", current.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)); current = [word]; y = word.BoundingBox.Bottom; }
        }
        if (current.Count > 0) yield return string.Join(" ", current.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text));
    }
}

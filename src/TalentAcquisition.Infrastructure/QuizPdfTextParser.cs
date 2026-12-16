using System.Globalization;
using System.Text.RegularExpressions;
using TalentAcquisition.Application;

namespace TalentAcquisition.Infrastructure;

/// <summary>
/// Turns the text lines of a question sheet into structured questions. Pure and deterministic (no PDF types), so it is unit tested.
/// Understands: numbered questions ("1.", "1)", "Q1.", "Question 1:"), options ("A.", "A)", "(A)"), multi-line questions, options and
/// explanations, answers ("Correct Answer: B", "Answer: A, C", "Ans - B and D", "Correct option: B) text"), inline markers
/// ("*B. text", "B. text (correct)", "B. text ✓"), True/False questions, marks ("[2 marks]", "Marks: 2") and explanations.
/// Questions are only split on the *next expected number*, so numbered lists inside explanations are not mistaken for new questions.
/// </summary>
public static class QuizPdfTextParser
{
    private static readonly Regex QuestionStart = new(@"^\s*(?:Q(?:uestion)?\s*\.?\s*)?(\d{1,3})\s*[\.\):\-]\s*(.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex OptionStart = new(@"^\s*(\*?)\(?([A-H])\s*[\.\)]\s*(.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AnswerLine = new(@"^\s*(?:Correct\s+(?:Answer|Option|Choice)s?|Answers?|Ans|Key)\s*[:\-\.]\s*(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ExplanationLine = new(@"^\s*(?:Explanation|Rationale|Reason|Solution)\s*[:\-]\s*(.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MarksInline = new(@"[\[\(]\s*(\d+(?:\.\d+)?)\s*(?:marks?|points?|pts?)\s*[\]\)]|^\s*(?:Marks?|Points?)\s*[:\-]\s*(\d+(?:\.\d+)?)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex CorrectMarker = new(@"\s*(?:\(\s*(?:correct|right)\s*\)|\[\s*(?:correct|right)\s*\]|[✓✔√])\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private sealed class Draft
    {
        public int Number;
        public string Text = "";
        public List<string> Options = [];
        public HashSet<int> Marked = [];
        public string? AnswerText;
        public string? Explanation;
        public decimal Marks = 1m;
        public string Phase = "question";   // question | option | explanation | answer
    }

    public static IReadOnlyList<PdfQuestionReview> Parse(IEnumerable<string> lines, CancellationToken cancellationToken = default)
    {
        var drafts = new List<Draft>();
        Draft? current = null;
        var expected = 0;   // 0 = accept any number for the first question

        foreach (var raw in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = Regex.Replace(raw.Replace('\u00A0', ' '), @"\s+", " ").Trim();
            if (line.Length == 0 || Regex.IsMatch(line, @"^(page\s*)?\d+\s*(of|/)\s*\d+$", RegexOptions.IgnoreCase)) continue;   // blank lines and "Page 2 of 5" footers

            // 1. a new question? Only when it carries the next expected number.
            var q = QuestionStart.Match(line);
            if (q.Success && int.TryParse(q.Groups[1].Value, out var number) && (expected == 0 || number == expected)
                && !(current is { Phase: "answer" or "explanation" } && number != expected))
            {
                current = new Draft { Number = number, Text = q.Groups[2].Value.Trim() };
                ApplyMarks(current, ref current.Text);
                drafts.Add(current);
                expected = number + 1;
                continue;
            }
            if (current is null) continue;   // preamble before the first question

            // 2. answer / explanation lines
            var answer = AnswerLine.Match(line);
            if (answer.Success && current.AnswerText is null)
            {
                current.AnswerText = answer.Groups[1].Value.Trim();
                current.Phase = "answer";
                continue;
            }
            var explanation = ExplanationLine.Match(line);
            if (explanation.Success) { current.Explanation = explanation.Groups[1].Value.Trim(); current.Phase = "explanation"; continue; }

            // 3. marks on their own line
            var marksOnly = MarksInline.Match(line);
            if (marksOnly.Success && marksOnly.Groups[2].Success && marksOnly.Length == line.Length) { SetMarks(current, marksOnly.Groups[2].Value); continue; }

            // 4. a new option? (not once the answer has been given)
            var option = OptionStart.Match(line);
            if (option.Success && current.Phase is "question" or "option" && option.Groups[3].Value.Trim().Length > 0 && NextLetterFits(current, option.Groups[2].Value))
            {
                var text = option.Groups[3].Value.Trim();
                var marked = option.Groups[1].Value == "*" || CorrectMarker.IsMatch(text);
                text = CorrectMarker.Replace(text, "").Trim();
                current.Options.Add(text);
                if (marked) current.Marked.Add(current.Options.Count - 1);
                current.Phase = "option";
                continue;
            }

            // 5. continuation of whatever came before (wrapped line)
            switch (current.Phase)
            {
                case "question":
                    var withMarks = line; ApplyMarks(current, ref withMarks);
                    current.Text = (current.Text + " " + withMarks).Trim(); break;
                case "option" when current.Options.Count > 0:
                    var last = current.Options.Count - 1;
                    var cont = line;
                    if (CorrectMarker.IsMatch(cont)) { current.Marked.Add(last); cont = CorrectMarker.Replace(cont, "").Trim(); }
                    current.Options[last] = (current.Options[last] + " " + cont).Trim(); break;
                case "explanation":
                    current.Explanation = ((current.Explanation ?? "") + " " + line).Trim(); break;
                case "answer":
                    current.AnswerText = (current.AnswerText + " " + line).Trim(); break;
            }
        }

        return drafts.Select((d, i) => ToReview(d, i)).ToList();
    }

    private static bool NextLetterFits(Draft d, string letter) => char.ToUpperInvariant(letter[0]) - 'A' == d.Options.Count;   // A, then B, then C ...

    private static void ApplyMarks(Draft d, ref string text)
    {
        var m = MarksInline.Match(text);
        if (m.Success && m.Groups[1].Success) { SetMarks(d, m.Groups[1].Value); text = (text[..m.Index] + text[(m.Index + m.Length)..]).Trim(); }
    }

    private static void SetMarks(Draft d, string value) { if (decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v > 0 && v <= 1000) d.Marks = v; }

    private static PdfQuestionReview ToReview(Draft d, int index)
    {
        var notes = new List<string>();
        var options = d.Options;
        var correct = new SortedSet<int>(d.Marked);

        if (d.AnswerText is not null)
        {
            var answer = d.AnswerText;
            var answerLower = answer.ToLowerInvariant();
            // True/False questions have no listed options.
            if (options.Count == 0 && (answerLower.StartsWith("true") || answerLower.StartsWith("false")))
            {
                options = ["True", "False"];
                correct.Add(answerLower.StartsWith("true") ? 0 : 1);
            }
            else
            {
                // Letters at the start of tokens: "B", "B) text", "A, C", "A and C", "A|C", "AC".
                var compact = Regex.Match(answer, @"^([A-H]{2,6})\s*$", RegexOptions.IgnoreCase);   // "AC"
                var head = compact.Success ? compact : Regex.Match(answer, @"^\(?([A-H]\b(?:\s*(?:,|;|\||&|and|/)?\s*\(?[A-H]\b\)?)*)", RegexOptions.IgnoreCase);
                var letters = head.Success ? Regex.Matches(head.Groups[1].Value, @"[A-H]", RegexOptions.IgnoreCase).Select(x => char.ToUpperInvariant(x.Value[0]) - 'A') : [];
                foreach (var l in letters) if (l < options.Count) correct.Add(l);
                // "Answer: Paris" - match the option text instead of a letter.
                if (correct.Count == 0)
                {
                    var byText = options.FindIndex(o => string.Equals(o.Trim().TrimEnd('.'), answer.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase));
                    if (byText >= 0) correct.Add(byText);
                }
            }
        }

        if (options.Count < 2) notes.Add("fewer than two options");
        if (correct.Count == 0) notes.Add("no correct answer found");
        if (correct.Any(i => i >= options.Count)) { correct.RemoveWhere(i => i >= options.Count); notes.Add("answer letter does not match an option"); }
        if (string.IsNullOrWhiteSpace(d.Text)) notes.Add("empty question text");

        var type = options.Count == 2 && options[0] == "True" && options[1] == "False" ? "TrueFalse" : correct.Count > 1 ? "MultipleChoice" : "SingleChoice";
        var status = notes.Count == 0 ? "Ready for approval" : "Needs review: " + string.Join(", ", notes);
        return new PdfQuestionReview(index, d.Text.Trim(), type, options, correct.ToList(), d.Explanation, null, "Medium", d.Marks, false, status);
    }
}

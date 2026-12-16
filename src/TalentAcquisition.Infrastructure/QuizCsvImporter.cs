using System.Globalization;
using System.Text;
using TalentAcquisition.Application;

namespace TalentAcquisition.Infrastructure;

/// <summary>Result of parsing a question CSV: either every row is valid, or <see cref="Errors"/> explains what to fix.</summary>
public sealed record QuizCsvResult(IReadOnlyList<QuizImportRow> Rows, IReadOnlyList<string> Errors);

/// <summary>
/// Parses the question-import CSV. Handles quoted fields (commas, doubled quotes, line breaks inside quotes), a UTF-8 BOM
/// and the semicolon delimiter that Excel produces in many locales. All-or-nothing: any invalid row blocks the import.
/// Columns: question, type, option_a..option_d, correct_answer, explanation, marks, category.
/// </summary>
public static class QuizCsvImporter
{
    public const int MaxRows = 500;
    public const long MaxBytes = 2 * 1024 * 1024;

    public static QuizCsvResult Parse(string text)
    {
        var errors = new List<string>();
        var rows = new List<QuizImportRow>();
        text = text.TrimStart('\uFEFF');
        var records = ReadRecords(text, DetectDelimiter(text));
        if (records.Count == 0) return new QuizCsvResult(rows, ["The file is empty."]);

        // The first record is the header row (it is validated loosely: only its presence matters).
        var header = records[0].Fields.Select(x => x.Trim().ToLowerInvariant()).ToList();
        if (header.Count < 7 || !header[0].StartsWith("question"))
            return new QuizCsvResult(rows, ["The first row must be the header: question,type,option_a,option_b,option_c,option_d,correct_answer,explanation,marks,category. Download the template to start."]);

        foreach (var record in records.Skip(1))
        {
            var f = record.Fields;
            if (f.All(string.IsNullOrWhiteSpace)) continue;
            if (rows.Count + errors.Count >= MaxRows) { errors.Add($"The file has more than {MaxRows} questions. Split it into smaller files."); break; }
            string Cell(int i) => i < f.Count ? f[i].Trim() : string.Empty;
            var line = $"Line {record.Line}";

            var question = Cell(0);
            if (question.Length == 0) { errors.Add($"{line}: the question text is empty."); continue; }
            if (question.Length > 1000) { errors.Add($"{line}: the question text is longer than 1000 characters."); continue; }

            var type = NormaliseType(Cell(1));
            if (type is null) { errors.Add($"{line}: type must be SingleChoice, MultipleChoice or TrueFalse (found \"{Cell(1)}\")."); continue; }

            var options = type == "TrueFalse" ? ["True", "False"] : f.Skip(2).Take(4).Select(x => x.Trim()).ToList();
            // Blank cells are dropped, but the correct answer letters refer to the original columns A-D.
            var letters = new List<int>();
            var kept = new List<string>();
            for (var i = 0; i < options.Count; i++) if (options[i].Length > 0) { letters.Add(i); kept.Add(options[i]); }
            if (kept.Count < 2) { errors.Add($"{line}: at least two answer options are required."); continue; }
            if (kept.Any(o => o.Length > 500)) { errors.Add($"{line}: an answer option is longer than 500 characters."); continue; }

            var correct = new List<int>();
            var bad = false;
            foreach (var token in Cell(6).Split(['|', ';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var column = type == "TrueFalse" ? TrueFalseIndex(token) : (token.Length == 1 && char.ToUpperInvariant(token[0]) is >= 'A' and <= 'D' ? char.ToUpperInvariant(token[0]) - 'A' : -1);
                var position = type == "TrueFalse" ? column : letters.IndexOf(column);
                if (position < 0) { bad = true; break; }
                if (!correct.Contains(position)) correct.Add(position);
            }
            if (bad || correct.Count == 0) { errors.Add($"{line}: correct_answer \"{Cell(6)}\" does not match a filled option (use A, B, C or D; separate several with |)."); continue; }
            if (type != "MultipleChoice" && correct.Count != 1) { errors.Add($"{line}: {type} needs exactly one correct answer."); continue; }
            if (type == "MultipleChoice" && correct.Count < 2) { errors.Add($"{line}: MultipleChoice needs at least two correct answers."); continue; }

            var marks = 1m;
            if (Cell(8).Length > 0 && (!decimal.TryParse(Cell(8), NumberStyles.Number, CultureInfo.InvariantCulture, out marks) || marks <= 0 || marks > 1000))
            { errors.Add($"{line}: marks must be a number greater than 0 (use a dot as the decimal separator)."); continue; }

            rows.Add(new QuizImportRow(question, type, kept, correct.OrderBy(x => x).ToList(), Cell(7).Length == 0 ? null : Cell(7), marks, Cell(9).Length == 0 ? null : Cell(9)));
        }
        if (rows.Count == 0 && errors.Count == 0) errors.Add("The file contains a header but no questions.");
        return new QuizCsvResult(rows, errors);
    }

    public const string Template =
        "question,type,option_a,option_b,option_c,option_d,correct_answer,explanation,marks,category\n" +
        "What does HTML stand for?,SingleChoice,HyperText Markup Language,HighText Machine Language,Hyper Transfer Markup Language,Home Tool Markup Language,A,HTML stands for HyperText Markup Language.,1,Web\n" +
        "Which of these are programming languages?,MultipleChoice,C#,HTML,Python,CSS,A|C,C# and Python are programming languages.,2,General\n" +
        "SQL Server is a relational database.,TrueFalse,,,,,True,It is a relational database management system.,1,Databases\n";

    private static string? NormaliseType(string value) => value.Replace(" ", "").Replace("_", "").ToLowerInvariant() switch
    {
        "singlechoice" or "single" => "SingleChoice",
        "multiplechoice" or "multiple" => "MultipleChoice",
        "truefalse" or "tf" => "TrueFalse",
        _ => null
    };

    private static int TrueFalseIndex(string token) => token.ToLowerInvariant() switch { "true" or "t" or "a" => 0, "false" or "f" or "b" => 1, _ => -1 };

    private static char DetectDelimiter(string text)
    {
        var firstLine = text.Split('\n', 2)[0];
        return firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',') ? ';' : ',';
    }

    private sealed record Record(int Line, List<string> Fields);

    private static List<Record> ReadRecords(string text, char delimiter)
    {
        var records = new List<Record>();
        var fields = new List<string>();
        var value = new StringBuilder();
        var quoted = false;
        var line = 1;
        var recordLine = 1;

        void EndField() { fields.Add(value.ToString()); value.Clear(); }
        void EndRecord() { EndField(); records.Add(new Record(recordLine, fields)); fields = []; }

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else { if (ch == '\n') line++; value.Append(ch); }
                continue;
            }
            if (ch == '"' && value.Length == 0) quoted = true;
            else if (ch == delimiter) EndField();
            else if (ch == '\r') continue;
            else if (ch == '\n') { EndRecord(); line++; recordLine = line; }
            else value.Append(ch);
        }
        if (value.Length > 0 || fields.Count > 0) EndRecord();
        return records;
    }
}

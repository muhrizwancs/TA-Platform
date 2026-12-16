using TalentAcquisition.Infrastructure;
using Xunit;

namespace TalentAcquisition.Tests;

public sealed class QuizImportTests
{
    [Fact]
    public void Pdf_parser_extracts_wrapped_lines_marks_explanations_and_ignores_footers()
    {
        var lines = new[]
        {
            "Sample Exam Paper", "1. What does HTML stand for? [2 marks]", "A. HyperText Markup Language", "B. HighText Machine Language",
            "C. Hyper Transfer Markup", "Language (wrapped option)", "D. Home Tool Markup Language", "Correct Answer: A",
            "Explanation: HTML is the standard markup", "language for web pages.", "Page 1 of 2", "2) Second?", "A) x", "B) y", "Answer: B"
        };

        var result = QuizPdfTextParser.Parse(lines);

        Assert.Equal(2, result.Count);
        Assert.Equal("What does HTML stand for?", result[0].Text);
        Assert.Equal(2m, result[0].Marks);
        Assert.Equal("Hyper Transfer Markup Language (wrapped option)", result[0].Options[2]);
        Assert.Equal(new[] { 0 }, result[0].CorrectOptions);
        Assert.Equal("HTML is the standard markup language for web pages.", result[0].Explanation);
        Assert.Equal("Ready for approval", result[0].ReviewStatus);
        Assert.Equal(new[] { 1 }, result[1].CorrectOptions);
    }

    [Fact]
    public void Pdf_parser_handles_multiple_answers_true_false_inline_markers_and_text_answers()
    {
        var lines = new[]
        {
            "1. Languages?", "A) C#", "B) HTML", "C) Python", "D) CSS", "Answer: A, C",
            "2. SQL Server is relational.", "Answer: True",
            "Q3. Capital?", "(A) Berlin", "*B. Paris", "C. Rome",
            "4. Biggest?", "A. Earth", "B. Jupiter", "Ans - Jupiter",
            "5. Pick two", "A. one", "B. two", "C. three", "Correct Answer: AC"
        };

        var result = QuizPdfTextParser.Parse(lines);

        Assert.Equal(5, result.Count);
        Assert.Equal("MultipleChoice", result[0].Type);
        Assert.Equal(new[] { 0, 2 }, result[0].CorrectOptions);
        Assert.Equal("TrueFalse", result[1].Type);
        Assert.Equal(new[] { 0 }, result[1].CorrectOptions);
        Assert.Equal(new[] { 1 }, result[2].CorrectOptions);   // *B. marker
        Assert.Equal(new[] { 1 }, result[3].CorrectOptions);   // answer given as the option text
        Assert.Equal(new[] { 0, 2 }, result[4].CorrectOptions);   // "AC"
    }

    [Fact]
    public void Pdf_parser_only_splits_on_the_next_expected_number_and_flags_incomplete_questions()
    {
        var lines = new[] { "1. First", "A. a", "B. b", "Correct Answer: A", "Explanation: Steps:", "7. not a new question", "2. Second", "A. only one" };

        var result = QuizPdfTextParser.Parse(lines);

        Assert.Equal(2, result.Count);
        Assert.Contains("7. not a new question", result[0].Explanation);
        Assert.StartsWith("Needs review", result[1].ReviewStatus);
        Assert.Contains("fewer than two options", result[1].ReviewStatus);
    }

    [Fact]
    public void Csv_parser_reads_quotes_multiline_cells_gaps_true_false_and_marks()
    {
        var csv = "\uFEFFquestion,type,option_a,option_b,option_c,option_d,correct_answer,explanation,marks,category\r\n" +
                  "\"What is 2+2, really?\",SingleChoice,3,4,5,6,B,\"Because \"\"math\"\"\",2,Math\r\n" +
                  "Pick primes,MultipleChoice,2,4,3,6,A|C,,1,\r\n" +
                  "SQL Server is relational,TrueFalse,,,,,True,,1,DB\r\n" +
                  "Gap,SingleChoice,a,,c,d,C,,1,\r\n" +
                  "\"Multi\nline\",SingleChoice,x,y,,,A,,1,\r\n";

        var result = QuizCsvImporter.Parse(csv);

        Assert.Empty(result.Errors);
        Assert.Equal(5, result.Rows.Count);
        Assert.Equal("What is 2+2, really?", result.Rows[0].Question);
        Assert.Equal("Because \"math\"", result.Rows[0].Explanation);
        Assert.Equal(2m, result.Rows[0].Marks);
        Assert.Equal(new[] { 0, 2 }, result.Rows[1].CorrectOptions);
        Assert.Equal("TrueFalse", result.Rows[2].Type);
        Assert.Equal(new[] { "a", "c", "d" }, result.Rows[3].Options);
        Assert.Equal(new[] { 1 }, result.Rows[3].CorrectOptions);   // C is the second filled option
        Assert.Contains("\n", result.Rows[4].Question);
    }

    [Fact]
    public void Csv_parser_is_all_or_nothing_with_line_numbers_and_supports_semicolons()
    {
        var bad = QuizCsvImporter.Parse("question,type,option_a,option_b,option_c,option_d,correct_answer\nQ1,SingleChoice,a,b,,,C\nQ2,Bogus,a,b,,,A\n,SingleChoice,a,b,,,A\n");
        Assert.Equal(3, bad.Errors.Count);
        Assert.Contains("Line 2", bad.Errors[0]);
        Assert.Contains("Line 3", bad.Errors[1]);
        Assert.Contains("Line 4", bad.Errors[2]);

        var semicolons = QuizCsvImporter.Parse("question;type;option_a;option_b;option_c;option_d;correct_answer\nQ;SingleChoice;a;b;c;d;D\n");
        Assert.Empty(semicolons.Errors);
        Assert.Equal(new[] { 3 }, semicolons.Rows[0].CorrectOptions);

        Assert.NotEmpty(QuizCsvImporter.Parse("not,a,question,file").Errors);
        Assert.NotEmpty(QuizCsvImporter.Parse("").Errors);
    }
}

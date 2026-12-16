using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;

namespace TalentAcquisition.Infrastructure;

public sealed class QuizQuestionAiExtractor(HttpClient http, IOptions<AiOptions> options) : IQuizQuestionAiExtractor
{
    public async Task<IReadOnlyList<PdfQuestionReview>> RefineAsync(string text, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!settings.Provider.Equals("Anthropic", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(settings.ApiKey)) return [];
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.BaseUrl.TrimEnd('/') + "/v1/messages");
        request.Headers.Add("x-api-key", settings.ApiKey); request.Headers.Add("anthropic-version", "2023-06-01");
        request.Content = JsonContent.Create(new { model = settings.Model, max_tokens = 4000, system = "Return only strict JSON with a questions array. Never guess correct answers; use an empty correctOptionIndices array when uncertain and set reviewStatus to Needs review. Each question must contain questionText, questionType, options, correctOptionIndices, explanation, category, difficulty, marks, reviewStatus.", messages = new[] { new { role = "user", content = text.Length > 50000 ? text[..50000] : text } } });
        using var response = await http.SendAsync(request, cancellationToken); response.EnsureSuccessStatusCode();
        using var outer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var content = outer.RootElement.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
        var start = content.IndexOf('{'); var end = content.LastIndexOf('}'); if (start < 0 || end <= start) throw new InvalidOperationException("AI extraction returned invalid JSON.");
        using var json = JsonDocument.Parse(content[start..(end + 1)]); var array = json.RootElement.GetProperty("questions"); var result = new List<PdfQuestionReview>(); var i = 0;
        foreach (var item in array.EnumerateArray())
        {
            var question = item.GetProperty("questionText").GetString() ?? ""; var type = item.GetProperty("questionType").GetString() ?? "SingleChoice"; var options = item.GetProperty("options").EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList(); var correct = item.GetProperty("correctOptionIndices").EnumerateArray().Select(x => x.GetInt32()).Where(x => x >= 0 && x < options.Count).Distinct().ToList();
            result.Add(new PdfQuestionReview(i++, question, type, options, correct, item.TryGetProperty("explanation", out var explanation) ? explanation.GetString() : null, item.TryGetProperty("category", out var category) ? category.GetString() : null, item.TryGetProperty("difficulty", out var difficulty) ? difficulty.GetString() ?? "Medium" : "Medium", item.TryGetProperty("marks", out var marks) && marks.TryGetDecimal(out var value) ? value : 1, false, correct.Count == 0 ? "Needs review" : "Review"));
        }
        return result;
    }
}
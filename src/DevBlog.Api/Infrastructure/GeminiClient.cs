using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace DevBlog.Api.Infrastructure;

public class GeminiClient
{
    private const string Model = "gemini-flash-latest";
    private readonly HttpClient _httpClient;
    private readonly string? _apiKey;

    public GeminiClient(HttpClient httpClient)
    {
        httpClient.BaseAddress = new Uri("https://generativelanguage.googleapis.com/v1beta/");
        _apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (!string.IsNullOrWhiteSpace(_apiKey))
        {
            httpClient.DefaultRequestHeaders.Add("x-goog-api-key", _apiKey);
        }

        _httpClient = httpClient;
    }

    public async IAsyncEnumerable<string> StreamGenerateContentAsync(
        string systemPrompt,
        string userMessage,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new InvalidOperationException(
                "GEMINI_API_KEY ortam değişkeni tanımlı değil. Gemini çağrıları yapılamaz.");
        }

        var payload = new
        {
            systemInstruction = new { parts = new[] { new { text = systemPrompt } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = userMessage } } } },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"models/{Model}:streamGenerateContent?alt=sse")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(
                $"Gemini generateContent isteği başarısız oldu ({(int)response.StatusCode}): {body}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data: "))
            {
                continue;
            }

            var json = line["data: ".Length..];
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("candidates", out var candidates) &&
                candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out var content) &&
                content.TryGetProperty("parts", out var parts) &&
                parts.GetArrayLength() > 0 &&
                parts[0].TryGetProperty("text", out var textProp))
            {
                yield return textProp.GetString() ?? "";
            }
        }
    }
}

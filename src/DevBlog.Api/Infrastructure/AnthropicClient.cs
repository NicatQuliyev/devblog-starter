using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace DevBlog.Api.Infrastructure;

public class AnthropicClient
{
    private const string Model = "claude-sonnet-5";
    private readonly HttpClient _httpClient;

    public AnthropicClient(HttpClient httpClient)
    {
        var apiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "ANTHROPIC_API_KEY ortam değişkeni tanımlı değil. Anthropic çağrıları yapılamaz.");
        }

        httpClient.BaseAddress = new Uri("https://api.deepseek.com/anthropic/");
        httpClient.DefaultRequestHeaders.Add("x-api-key", apiKey);
        httpClient.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
        httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        _httpClient = httpClient;
    }

    public async IAsyncEnumerable<string> StreamMessageAsync(
        string systemPrompt,
        string userMessage,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var payload = new
        {
            model = Model,
            max_tokens = 1024,
            system = systemPrompt,
            stream = true,
            messages = new[] { new { role = "user", content = userMessage } },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(
                $"Anthropic messages isteği başarısız oldu ({(int)response.StatusCode}): {body}");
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

            if (root.TryGetProperty("type", out var typeProp) &&
                typeProp.GetString() == "content_block_delta" &&
                root.TryGetProperty("delta", out var delta) &&
                delta.TryGetProperty("text", out var textProp))
            {
                yield return textProp.GetString() ?? "";
            }
        }
    }
}

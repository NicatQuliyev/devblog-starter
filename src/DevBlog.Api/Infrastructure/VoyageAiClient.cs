using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace DevBlog.Api.Infrastructure;

public class VoyageAiClient
{
    private const string Model = "voyage-3.5-lite";
    private readonly HttpClient _httpClient;

    public VoyageAiClient(HttpClient httpClient)
    {
        var apiKey = Environment.GetEnvironmentVariable("VOYAGE_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "VOYAGE_API_KEY ortam değişkeni tanımlı değil. VoyageAI çağrıları yapılamaz.");
        }

        httpClient.BaseAddress = new Uri("https://api.voyageai.com/v1/");
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        _httpClient = httpClient;
    }

    public async Task<List<float[]>> EmbedAsync(IReadOnlyList<string> texts, string inputType, CancellationToken ct)
    {
        var request = new VoyageEmbeddingRequest
        {
            Model = Model,
            Input = texts.ToArray(),
            InputType = inputType,
        };

        using var response = await _httpClient.PostAsJsonAsync("embeddings", request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException(
                $"VoyageAI embeddings isteği başarısız oldu ({(int)response.StatusCode}): {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<VoyageEmbeddingResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("VoyageAI yanıtı ayrıştırılamadı.");

        return result.Data
            .OrderBy(d => d.Index)
            .Select(d => d.Embedding)
            .ToList();
    }

    private class VoyageEmbeddingRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = "";

        [JsonPropertyName("input")]
        public string[] Input { get; set; } = [];

        [JsonPropertyName("input_type")]
        public string InputType { get; set; } = "";
    }

    private class VoyageEmbeddingResponse
    {
        [JsonPropertyName("data")]
        public List<VoyageEmbeddingData> Data { get; set; } = [];
    }

    private class VoyageEmbeddingData
    {
        [JsonPropertyName("embedding")]
        public float[] Embedding { get; set; } = [];

        [JsonPropertyName("index")]
        public int Index { get; set; }
    }
}

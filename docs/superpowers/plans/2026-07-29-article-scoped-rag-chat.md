# Makale İçeriğiyle Sınırlı RAG Chat Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `DevBlog.Api`'ye, blog içeriğiyle sınırlı RAG (retrieval + Claude generation) yapan, SSE ile streaming yanıt dönen bir `POST /chat` endpoint'i eklemek.

**Architecture:** `ChatEndpoint` → `ChatService` → (`IPostEmbeddingRepository` raw ADO.NET/Sqlite ile top-3 benzer post + `VoyageAiClient` sorgu embedding + `AnthropicClient` streaming generation). Misafir erişimine açık, stateless (tek soru-cevap), sadece bu endpoint'e özel rate limiting.

**Tech Stack:** .NET 9 Minimal API, `Microsoft.Data.Sqlite` (raw ADO.NET), `Microsoft.AspNetCore.RateLimiting`, `DotNetEnv`, VoyageAI embeddings API, Anthropic Messages API (streaming).

## Global Constraints

- Backend katmanlama hedefi: Endpoint → Service → Repository → AppDbContext. **Bilinçli istisna:** `IPostEmbeddingRepository`, `AppDbContext` yerine raw `Microsoft.Data.Sqlite` kullanır (kullanıcı ile onaylanmış, `PostEmbeddings` tablosu EF Core migration'ları dışında yönetildiği için).
- Response DTO'ları `record` olarak tanımlanır ve **`Response` kelimesi ile bitmelidir** (CLAUDE.md Naming Convention).
- Bu depoda backend için otomatik test altyapısı yok (CLAUDE.md Test Stratejisi); bu plan kapsamında test projesi kurulmaz. Doğrulama `dotnet build` + manuel `curl` ile yapılır.
- `.env` dosyaları asla commit edilmez (`.gitignore`'da).
- Yeni endpoint sadece kendi rate limiter'ını alır; projenin genel rate limiting borcu (`/auth/login`, yorumlar) bu planın kapsamı dışındadır.
- Model isimleri: VoyageAI `voyage-3.5-lite` (mevcut), Anthropic `claude-sonnet-5`.

---

### Task 1: Api projesine `.env` desteği ekle

**Files:**
- Modify: `src/DevBlog.Api/DevBlog.Api.csproj`
- Modify: `src/DevBlog.Api/Program.cs:1-12`
- Create: `src/DevBlog.Api/.env` (gitignored, gerçek key'lerle)
- Modify: `.gitignore`

**Interfaces:**
- Produces: `.env` yüklendikten sonra `Environment.GetEnvironmentVariable("VOYAGE_API_KEY")` ve `Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")` process içinde erişilebilir olur — sonraki task'lar bunu kullanır.

- [ ] **Step 1: `DotNetEnv` paketini ekle**

```bash
cd "src/DevBlog.Api" && dotnet add package DotNetEnv
```

- [ ] **Step 2: `Program.cs`'in başına `.env` yükleme kodu ekle**

`src/DevBlog.Api/Program.cs` dosyasının en üstüne, `using` bloklarından hemen sonra, `var builder = WebApplication.CreateBuilder(args);` satırından önce:

```csharp
var envPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".env");
if (File.Exists(envPath))
{
    DotNetEnv.Env.Load(envPath);
}

var builder = WebApplication.CreateBuilder(args);
```

- [ ] **Step 3: `.gitignore`'a `.env` girdisi ekle**

`.gitignore` dosyasında `src/DevBlog.McpServer/.env` satırının altına ekle:

```
src/DevBlog.Api/.env
```

- [ ] **Step 4: `.env` dosyasını oluştur**

`src/DevBlog.Api/.env` içeriği (gerçek key değerleriyle, kullanıcıdan alınacak):

```
VOYAGE_API_KEY=<gerçek key>
ANTHROPIC_API_KEY=<gerçek key>
```

- [ ] **Step 5: Build ile doğrula**

```bash
cd "src/DevBlog.Api" && dotnet build DevBlog.Api.csproj
```

Beklenen: `Build succeeded`, 0 hata.

- [ ] **Step 6: Commit**

```bash
git add src/DevBlog.Api/DevBlog.Api.csproj src/DevBlog.Api/Program.cs .gitignore
git commit -m "feat: DevBlog.Api'ye .env tabanlı secret yükleme desteği ekle"
```

(`.env` dosyası `.gitignore` sayesinde stage edilmeyecektir — `git add` sonrası `git status` ile `.env`'in listede olmadığını doğrula.)

---

### Task 2: `VoyageAiClient`'ı Api'ye taşı (sorgu embedding için)

**Files:**
- Create: `src/DevBlog.Api/Infrastructure/VoyageAiClient.cs`
- Modify: `src/DevBlog.Api/Program.cs`

**Interfaces:**
- Consumes: `HttpClient` (DI tarafından enjekte edilir, `AddHttpClient<VoyageAiClient>()` ile).
- Produces: `Task<List<float[]>> EmbedAsync(IReadOnlyList<string> texts, string inputType, CancellationToken ct)` — sonraki task'larda `ChatService` bunu `EmbedAsync([question], "query", ct)` şeklinde çağıracak.

- [ ] **Step 1: `Infrastructure/VoyageAiClient.cs` dosyasını oluştur**

```csharp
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
```

- [ ] **Step 2: `Program.cs`'e DI kaydını ekle**

`builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();` satırından sonra:

```csharp
builder.Services.AddHttpClient<DevBlog.Api.Infrastructure.VoyageAiClient>();
```

- [ ] **Step 3: Build ile doğrula**

```bash
cd "src/DevBlog.Api" && dotnet build DevBlog.Api.csproj
```

Beklenen: `Build succeeded`.

- [ ] **Step 4: Commit**

```bash
git add src/DevBlog.Api/Infrastructure/VoyageAiClient.cs src/DevBlog.Api/Program.cs
git commit -m "feat: Api'ye sorgu embedding için VoyageAiClient ekle"
```

---

### Task 3: `IPostEmbeddingRepository` — top-3 benzer post retrieval

**Files:**
- Create: `src/DevBlog.Api/Repositories/IPostEmbeddingRepository.cs`
- Create: `src/DevBlog.Api/Repositories/PostEmbeddingRepository.cs`
- Modify: `src/DevBlog.Api/Program.cs`
- Modify: `src/DevBlog.Api/DevBlog.Api.csproj` (Microsoft.Data.Sqlite doğrudan referans)

**Interfaces:**
- Consumes: `appsettings.json` → `ConnectionStrings:DefaultConnection` (`IConfiguration` üzerinden enjekte edilir).
- Produces: `Task<IReadOnlyList<SimilarPost>> GetTopSimilarAsync(float[] queryVector, int topK, CancellationToken ct)` — `ChatService` bunu tüketecek. `SimilarPost` record: `(string Slug, string Title, string Content, double Score)`.

- [ ] **Step 1: `Microsoft.Data.Sqlite` paket referansını ekle**

```bash
cd "src/DevBlog.Api" && dotnet add package Microsoft.Data.Sqlite
```

(Zaten `Microsoft.EntityFrameworkCore.Sqlite` üzerinden transitive olarak geliyor, ama doğrudan kullanıldığı için açık referans eklenir.)

- [ ] **Step 2: `IPostEmbeddingRepository.cs` oluştur**

```csharp
namespace DevBlog.Api.Repositories;

public record SimilarPost(string Slug, string Title, string Content, double Score);

public interface IPostEmbeddingRepository
{
    Task<IReadOnlyList<SimilarPost>> GetTopSimilarAsync(float[] queryVector, int topK, CancellationToken ct);
}
```

- [ ] **Step 3: `PostEmbeddingRepository.cs` oluştur**

```csharp
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace DevBlog.Api.Repositories;

public class PostEmbeddingRepository : IPostEmbeddingRepository
{
    private readonly string _connectionString;

    public PostEmbeddingRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection connection string tanımlı değil.");
    }

    public async Task<IReadOnlyList<SimilarPost>> GetTopSimilarAsync(float[] queryVector, int topK, CancellationToken ct)
    {
        var rows = new List<(string Slug, string Title, string Content, float[] Embedding)>();

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT p.Slug, p.Title, p.Content, e.Embedding
                FROM PostEmbeddings e
                JOIN Posts p ON p.Id = e.PostId
                """;
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var slug = reader.GetString(0);
                var title = reader.GetString(1);
                var content = reader.GetString(2);
                var bytes = (byte[])reader[3];
                var vector = new float[bytes.Length / sizeof(float)];
                Buffer.BlockCopy(bytes, 0, vector, 0, bytes.Length);
                rows.Add((slug, title, content, vector));
            }
        }

        return rows
            .Select(r => new SimilarPost(r.Slug, r.Title, r.Content, CosineSimilarity(queryVector, r.Embedding)))
            .OrderByDescending(r => r.Score)
            .Take(topK)
            .ToList();
    }

    private static double CosineSimilarity(float[] a, float[] b)
    {
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        if (normA == 0 || normB == 0)
        {
            return 0;
        }

        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
```

- [ ] **Step 4: `Program.cs`'e DI kaydını ekle**

`builder.Services.AddScoped<ILikeService, LikeService>();` satırından sonra:

```csharp
builder.Services.AddScoped<IPostEmbeddingRepository, PostEmbeddingRepository>();
```

- [ ] **Step 5: Build ile doğrula**

```bash
cd "src/DevBlog.Api" && dotnet build DevBlog.Api.csproj
```

Beklenen: `Build succeeded`.

- [ ] **Step 6: Commit**

```bash
git add src/DevBlog.Api/Repositories/IPostEmbeddingRepository.cs src/DevBlog.Api/Repositories/PostEmbeddingRepository.cs src/DevBlog.Api/Program.cs src/DevBlog.Api/DevBlog.Api.csproj
git commit -m "feat: PostEmbeddings tablosundan top-k benzer post okuyan repository ekle"
```

---

### Task 4: `AnthropicClient` — streaming generation

**Files:**
- Create: `src/DevBlog.Api/Infrastructure/AnthropicClient.cs`
- Modify: `src/DevBlog.Api/Program.cs`

**Interfaces:**
- Consumes: `HttpClient` (DI, `AddHttpClient<AnthropicClient>()`).
- Produces: `IAsyncEnumerable<string> StreamMessageAsync(string systemPrompt, string userMessage, CancellationToken ct)` — her `string` bir metin delta parçasıdır. `ChatService` bunu tüketip `ChatStreamEvent.Delta` olarak yield edecek.

- [ ] **Step 1: `Infrastructure/AnthropicClient.cs` dosyasını oluştur**

```csharp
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

        httpClient.BaseAddress = new Uri("https://api.anthropic.com/v1/");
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
```

- [ ] **Step 2: `Program.cs`'e DI kaydını ekle**

`builder.Services.AddHttpClient<DevBlog.Api.Infrastructure.VoyageAiClient>();` satırından sonra:

```csharp
builder.Services.AddHttpClient<DevBlog.Api.Infrastructure.AnthropicClient>();
```

- [ ] **Step 3: Build ile doğrula**

```bash
cd "src/DevBlog.Api" && dotnet build DevBlog.Api.csproj
```

Beklenen: `Build succeeded`.

- [ ] **Step 4: Commit**

```bash
git add src/DevBlog.Api/Infrastructure/AnthropicClient.cs src/DevBlog.Api/Program.cs
git commit -m "feat: Anthropic Messages API için streaming client ekle"
```

---

### Task 5: `IChatService` — RAG orkestrasyonu

**Files:**
- Create: `src/DevBlog.Api/Services/IChatService.cs`
- Create: `src/DevBlog.Api/Services/ChatService.cs`
- Modify: `src/DevBlog.Api/Program.cs`

**Interfaces:**
- Consumes: `IPostEmbeddingRepository.GetTopSimilarAsync(float[], int, CancellationToken)` (Task 3), `VoyageAiClient.EmbedAsync(IReadOnlyList<string>, string, CancellationToken)` (Task 2), `AnthropicClient.StreamMessageAsync(string, string, CancellationToken)` (Task 4).
- Produces: `IAsyncEnumerable<ChatStreamEvent> StreamAsync(string question, CancellationToken ct)` — `ChatEndpoint` (Task 6) bunu tüketecek. `ChatStreamEvent` bir taban record, alt tipleri `ChatStreamEvent.Delta(string Text)`, `ChatStreamEvent.Sources(IReadOnlyList<ChatSourceItem> Items)`, `ChatStreamEvent.Error(string Message)`. `ChatSourceItem` record: `(string Slug, string Title, double Score)`.

- [ ] **Step 1: `IChatService.cs` oluştur**

```csharp
namespace DevBlog.Api.Services;

public record ChatSourceItem(string Slug, string Title, double Score);

public abstract record ChatStreamEvent
{
    public sealed record Delta(string Text) : ChatStreamEvent;
    public sealed record Sources(IReadOnlyList<ChatSourceItem> Items) : ChatStreamEvent;
    public sealed record Error(string Message) : ChatStreamEvent;
}

public interface IChatService
{
    IAsyncEnumerable<ChatStreamEvent> StreamAsync(string question, CancellationToken ct);
}
```

- [ ] **Step 2: `ChatService.cs` oluştur**

```csharp
using DevBlog.Api.Infrastructure;
using DevBlog.Api.Repositories;

namespace DevBlog.Api.Services;

public class ChatService : IChatService
{
    private const int TopK = 3;
    private const double RelevanceThreshold = 0.3;

    private readonly VoyageAiClient _voyageAiClient;
    private readonly IPostEmbeddingRepository _postEmbeddingRepository;
    private readonly AnthropicClient _anthropicClient;

    public ChatService(
        VoyageAiClient voyageAiClient,
        IPostEmbeddingRepository postEmbeddingRepository,
        AnthropicClient anthropicClient)
    {
        _voyageAiClient = voyageAiClient;
        _postEmbeddingRepository = postEmbeddingRepository;
        _anthropicClient = anthropicClient;
    }

    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        string question,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        List<float[]> queryEmbeddings;
        try
        {
            queryEmbeddings = await _voyageAiClient.EmbedAsync([question], "query", ct);
        }
        catch (InvalidOperationException ex)
        {
            yield return new ChatStreamEvent.Error(ex.Message);
            yield break;
        }

        var similarPosts = await _postEmbeddingRepository.GetTopSimilarAsync(queryEmbeddings[0], TopK, ct);

        var systemPrompt = BuildSystemPrompt(similarPosts, out var relevantPosts);

        IAsyncEnumerable<string> deltas;
        try
        {
            deltas = _anthropicClient.StreamMessageAsync(systemPrompt, question, ct);
        }
        catch (InvalidOperationException ex)
        {
            yield return new ChatStreamEvent.Error(ex.Message);
            yield break;
        }

        await foreach (var delta in deltas)
        {
            yield return new ChatStreamEvent.Delta(delta);
        }

        yield return new ChatStreamEvent.Sources(
            relevantPosts.Select(p => new ChatSourceItem(p.Slug, p.Title, p.Score)).ToList());
    }

    private static string BuildSystemPrompt(IReadOnlyList<SimilarPost> similarPosts, out IReadOnlyList<SimilarPost> relevantPosts)
    {
        relevantPosts = similarPosts.Any(p => p.Score >= RelevanceThreshold)
            ? similarPosts.Where(p => p.Score >= RelevanceThreshold).ToList()
            : [];

        if (relevantPosts.Count == 0)
        {
            return """
                Sen bir blog asistanısın. Kullanıcının sorusuyla alakalı hiçbir blog içeriği bulunamadı.
                Kullanıcıya, bu konuda blogda içerik bulunamadığını nazikçe belirt. Genel bilgi kullanarak cevap verme.
                """;
        }

        var context = string.Join(
            "\n\n---\n\n",
            relevantPosts.Select(p => $"# {p.Title}\n\n{p.Content}"));

        return $"""
            Sen bir blog asistanısın. Sadece aşağıda verilen blog yazılarının içeriğine dayanarak cevap ver.
            Bu içeriklerin dışında genel bilgi kullanma. Soru bu içeriklerle alakasızsa, bunu açıkça belirt.

            {context}
            """;
    }
}
```

- [ ] **Step 3: `Program.cs`'e DI kaydını ekle**

`builder.Services.AddScoped<IPostEmbeddingRepository, PostEmbeddingRepository>();` satırından sonra:

```csharp
builder.Services.AddScoped<IChatService, ChatService>();
```

- [ ] **Step 4: Build ile doğrula**

```bash
cd "src/DevBlog.Api" && dotnet build DevBlog.Api.csproj
```

Beklenen: `Build succeeded`.

- [ ] **Step 5: Commit**

```bash
git add src/DevBlog.Api/Services/IChatService.cs src/DevBlog.Api/Services/ChatService.cs src/DevBlog.Api/Program.cs
git commit -m "feat: RAG orkestrasyonu yapan ChatService ekle"
```

---

### Task 6: `ChatEndpoint` + rate limiting + uçtan uca doğrulama

**Files:**
- Create: `src/DevBlog.Api/Endpoints/ChatEndpoint.cs`
- Modify: `src/DevBlog.Api/Program.cs`

**Interfaces:**
- Consumes: `IChatService.StreamAsync(string, CancellationToken)` (Task 5).
- Produces: `POST /chat` HTTP endpoint (dış dünyaya açık sözleşme, başka task tarafından tüketilmiyor).

- [ ] **Step 1: `Endpoints/ChatEndpoint.cs` dosyasını oluştur**

```csharp
using System.Text.Json;
using DevBlog.Api.Services;

namespace DevBlog.Api.Endpoints;

public static class ChatEndpoint
{
    public static void Map(WebApplication app)
    {
        app.MapPost("/chat", async (ChatRequest req, IChatService chatService, HttpContext httpContext, CancellationToken ct) =>
        {
            httpContext.Response.Headers.ContentType = "text/event-stream";
            httpContext.Response.Headers.CacheControl = "no-cache";
            httpContext.Response.Headers["X-Accel-Buffering"] = "no";

            await foreach (var evt in chatService.StreamAsync(req.Question, ct))
            {
                var (eventName, json) = evt switch
                {
                    ChatStreamEvent.Delta d => ("delta", JsonSerializer.Serialize(new ChatDeltaResponse(d.Text))),
                    ChatStreamEvent.Sources s => ("sources", JsonSerializer.Serialize(
                        new ChatSourcesResponse(s.Items.Select(i => new ChatSourceResponse(i.Slug, i.Title, i.Score)).ToList()))),
                    ChatStreamEvent.Error e => ("error", JsonSerializer.Serialize(new ChatErrorResponse(e.Message))),
                    _ => throw new InvalidOperationException("Bilinmeyen ChatStreamEvent türü."),
                };

                await httpContext.Response.WriteAsync($"event: {eventName}\ndata: {json}\n\n", ct);
                await httpContext.Response.Body.FlushAsync(ct);
            }
        }).RequireRateLimiting("chat");
    }
}

public record ChatRequest(string Question);
public record ChatDeltaResponse(string Text);
public record ChatSourceResponse(string Slug, string Title, double Score);
public record ChatSourcesResponse(IReadOnlyList<ChatSourceResponse> Sources);
public record ChatErrorResponse(string Message);
```

- [ ] **Step 2: `Program.cs`'e rate limiter servisini ekle**

`builder.Services.AddAuthorization();` satırından sonra:

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("chat", limiterOptions =>
    {
        limiterOptions.PermitLimit = 10;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit = 0;
    });
});
```

Dosyanın başına `using Microsoft.AspNetCore.RateLimiting;` ekle.

- [ ] **Step 3: `Program.cs`'e middleware ve endpoint mapping ekle**

`app.UseAuthorization();` satırından sonra:

```csharp
app.UseRateLimiter();
```

`AuthEndpoint.Map(app);` satırından sonra:

```csharp
ChatEndpoint.Map(app);
```

- [ ] **Step 4: Build ile doğrula**

```bash
cd "src/DevBlog.Api" && dotnet build DevBlog.Api.csproj
```

Beklenen: `Build succeeded`.

- [ ] **Step 5: API'yi çalıştır ve manuel SSE testi yap**

```bash
cd "src/DevBlog.Api" && dotnet run --project DevBlog.Api.csproj
```

Ayrı bir terminalde (API ayakta iken):

```bash
curl -N -X POST http://localhost:56267/chat \
  -H "Content-Type: application/json" \
  -d '{"question":"Angular signals nedir?"}'
```

Beklenen: `event: delta` satırlarının aktığı bir stream, sonda bir `event: sources` satırı; `sources` içinde `angular-signals-explained` slug'ının geçtiğini doğrula.

- [ ] **Step 6: Alakasız bir soru ile eşik davranışını doğrula**

```bash
curl -N -X POST http://localhost:56267/chat \
  -H "Content-Type: application/json" \
  -d '{"question":"Yarın hava nasıl olacak?"}'
```

Beklenen: Cevap metninde blogda ilgili içerik bulunamadığına dair bir ifade, `sources` event'inde boş liste.

- [ ] **Step 7: Rate limit davranışını doğrula**

Aynı terminalden 11 kez art arda (döngüyle) `/chat`'e istek at:

```bash
for i in $(seq 1 11); do curl -s -o /dev/null -w "%{http_code}\n" -X POST http://localhost:56267/chat -H "Content-Type: application/json" -d '{"question":"test"}'; done
```

Beklenen: İlk 10 istek `200`, 11. istek `429`.

- [ ] **Step 8: API'yi durdur, commit**

```bash
git add src/DevBlog.Api/Endpoints/ChatEndpoint.cs src/DevBlog.Api/Program.cs
git commit -m "feat: POST /chat endpoint'ini rate limiting ile ekle"
```

---

## Spec Coverage Check

- Retrieval (VoyageAI query embedding + top-3 cosine similarity) → Task 2, Task 3. ✅
- Eşik altı skorlarda "içerik bulunamadı" davranışı → Task 5 (`RelevanceThreshold`). ✅
- Anthropic streaming generation, sadece verilen içerikle sınırlı cevap → Task 4, Task 5 (`BuildSystemPrompt`). ✅
- SSE `delta`/`sources`/`error` event sözleşmesi → Task 6. ✅
- Misafir erişim (auth yok) → Task 6 (`.RequireRateLimiting` var, `.RequireAuthorization()` yok). ✅
- Rate limiting → Task 6, Step 2-3, 7. ✅
- `.env` tabanlı config → Task 1. ✅
- Raw ADO.NET istisna (repository) → Task 3. ✅
- Manuel test stratejisi (otomatik test yok) → Task 6, Step 5-7. ✅

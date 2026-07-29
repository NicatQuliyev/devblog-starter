# VoyageAI Embedding Integration for DevBlog.McpServer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add VoyageAI embedding integration to `src/DevBlog.McpServer` so posts can be vectorized into the existing `devblog.db` SQLite database and searched semantically via two new MCP tools.

**Architecture:** A typed `HttpClient` wrapper (`VoyageAiClient`) calls VoyageAI's `/v1/embeddings` endpoint. A new `EmbeddingTools` static class (same style as the existing `PostTools`) exposes `vectorize_posts` (hashes post content, embeds only new/changed posts, upserts into a new `PostEmbeddings` table) and `search_posts_semantic` (embeds a query, computes in-memory cosine similarity against stored vectors, returns top matches).

**Tech Stack:** .NET 9, `ModelContextProtocol` 2.0.0, `Microsoft.Data.Sqlite`, `Microsoft.Extensions.Http`, VoyageAI REST API (`voyage-3.5-lite` model).

## Global Constraints

- Target framework: `net9.0` (matches existing `DevBlog.McpServer.csproj`).
- Follow the existing `PostTools.cs` pattern: raw `SqliteConnection` opened inline inside each tool method, no repository/service layer — McpServer is not subject to DevBlog.Api's target Endpoint→Service→Repository architecture (that rule is Api-specific per CLAUDE.md).
- Embedding model is fixed: `voyage-3.5-lite`.
- API key comes only from the `VOYAGE_API_KEY` environment variable — never hardcoded, never written to `appsettings.json`.
- Tool errors (missing API key, VoyageAI HTTP failure, empty `PostEmbeddings` table) must be returned as `CallToolResult { IsError = true, Content = [...] }`, not thrown as unhandled exceptions — matches `PostTools.GetPostBySlug`'s existing error convention.
- No automated test infrastructure exists for this repo or for `DevBlog.McpServer` (per CLAUDE.md → Test Stratejisi); this plan does not introduce one. Verification is `dotnet build` per task plus a final manual end-to-end check.
- Spec: `docs/superpowers/specs/2026-07-29-voyageai-embeddings-design.md`.

---

### Task 1: VoyageAiClient + HttpClient registration

**Files:**
- Create: `src/DevBlog.McpServer/VoyageAiClient.cs`
- Modify: `src/DevBlog.McpServer/Program.cs`
- Modify: `src/DevBlog.McpServer/DevBlog.McpServer.csproj`

**Interfaces:**
- Produces: `public class VoyageAiClient` with constructor `VoyageAiClient(HttpClient httpClient)` (reads `VOYAGE_API_KEY` env var, throws `InvalidOperationException` if missing) and method `Task<List<float[]>> EmbedAsync(IReadOnlyList<string> texts, string inputType, CancellationToken ct)`. Later tasks depend on this exact signature.

- [ ] **Step 1: Add the `Microsoft.Extensions.Http` package reference**

Edit `src/DevBlog.McpServer/DevBlog.McpServer.csproj`, add inside the existing `<ItemGroup>`:

```xml
    <PackageReference Include="Microsoft.Extensions.Http" Version="9.0.0" />
```

- [ ] **Step 2: Create `VoyageAiClient.cs`**

```csharp
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace DevBlog.McpServer;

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

- [ ] **Step 3: Register the typed HttpClient in `Program.cs`**

In `src/DevBlog.McpServer/Program.cs`, add the registration before `.AddMcpServer(...)`:

```csharp
        builder.Services.AddHttpClient<VoyageAiClient>();

        builder.Services
            .AddMcpServer(options =>
```

(This replaces the existing `builder.Services\n            .AddMcpServer(options =>` block start — insert the new line directly above it, keep everything else unchanged.)

- [ ] **Step 4: Verify it builds**

Run: `dotnet build src/DevBlog.McpServer/DevBlog.McpServer.csproj`
Expected: `Build succeeded.` with no errors.

- [ ] **Step 5: Commit**

```bash
git add src/DevBlog.McpServer/VoyageAiClient.cs src/DevBlog.McpServer/Program.cs src/DevBlog.McpServer/DevBlog.McpServer.csproj
git commit -m "feat: DevBlog.McpServer'a VoyageAI HTTP client'ı ekle"
```

---

### Task 2: `PostEmbeddings` table + `vectorize_posts` tool

**Files:**
- Create: `src/DevBlog.McpServer/EmbeddingTools.cs`

**Interfaces:**
- Consumes: `VoyageAiClient.EmbedAsync(IReadOnlyList<string> texts, string inputType, CancellationToken ct)` from Task 1; `Program.SqliteDbPath` (existing static field).
- Produces: `PostEmbeddings` SQLite table (`PostId INTEGER PK, Model TEXT, ContentHash TEXT, Embedding BLOB, Dimensions INTEGER, CreatedAt TEXT`), created via `CREATE TABLE IF NOT EXISTS`. Task 3 reads from this table.

- [ ] **Step 1: Create `EmbeddingTools.cs` with the table DDL and `vectorize_posts` tool**

```csharp
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DevBlog.McpServer;

[McpServerToolType]
public static class EmbeddingTools
{
    private const string EmbeddingModel = "voyage-3.5-lite";

    private const string CreateTableSql = """
        CREATE TABLE IF NOT EXISTS PostEmbeddings (
            PostId      INTEGER PRIMARY KEY,
            Model       TEXT NOT NULL,
            ContentHash TEXT NOT NULL,
            Embedding   BLOB NOT NULL,
            Dimensions  INTEGER NOT NULL,
            CreatedAt   TEXT NOT NULL,
            FOREIGN KEY (PostId) REFERENCES Posts(Id)
        )
        """;

    [McpServerTool(Name = "vectorize_posts"), Description("Tüm postları VoyageAI ile vektörleyip PostEmbeddings tablosuna yazar. Sadece yeni eklenmiş veya içeriği son vektörlemeden sonra değişmiş postlar işlenir; değişmeyenler atlanır.")]
    public static async Task<CallToolResult> VectorizePosts(VoyageAiClient voyageAiClient, CancellationToken cancellationToken)
    {
        using var connection = new SqliteConnection($"Data Source={Program.SqliteDbPath}");
        connection.Open();

        using (var createTable = connection.CreateCommand())
        {
            createTable.CommandText = CreateTableSql;
            createTable.ExecuteNonQuery();
        }

        var posts = new List<(int Id, string Title, string Content)>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, Title, Content FROM Posts";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                posts.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        var existingHashes = new Dictionary<int, string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT PostId, ContentHash FROM PostEmbeddings";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                existingHashes[reader.GetInt32(0)] = reader.GetString(1);
            }
        }

        var pending = new List<(int Id, string Text, string Hash)>();
        foreach (var post in posts)
        {
            var text = $"{post.Title}\n\n{post.Content}";
            var hash = ComputeHash(text);
            if (!existingHashes.TryGetValue(post.Id, out var existingHash) || existingHash != hash)
            {
                pending.Add((post.Id, text, hash));
            }
        }

        if (pending.Count == 0)
        {
            return BuildSummary(posts.Count, embedded: 0, skipped: posts.Count);
        }

        List<float[]> embeddings;
        try
        {
            embeddings = await voyageAiClient.EmbedAsync(
                pending.Select(p => p.Text).ToList(), "document", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = ex.Message }],
            };
        }

        var createdAt = DateTime.UtcNow.ToString("O");
        for (var i = 0; i < pending.Count; i++)
        {
            var (id, _, hash) = pending[i];
            var vector = embeddings[i];
            var bytes = new byte[vector.Length * sizeof(float)];
            Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);

            using var upsert = connection.CreateCommand();
            upsert.CommandText = """
                INSERT INTO PostEmbeddings (PostId, Model, ContentHash, Embedding, Dimensions, CreatedAt)
                VALUES ($postId, $model, $hash, $embedding, $dimensions, $createdAt)
                ON CONFLICT(PostId) DO UPDATE SET
                    Model = excluded.Model,
                    ContentHash = excluded.ContentHash,
                    Embedding = excluded.Embedding,
                    Dimensions = excluded.Dimensions,
                    CreatedAt = excluded.CreatedAt
                """;
            upsert.Parameters.AddWithValue("$postId", id);
            upsert.Parameters.AddWithValue("$model", EmbeddingModel);
            upsert.Parameters.AddWithValue("$hash", hash);
            upsert.Parameters.AddWithValue("$embedding", bytes);
            upsert.Parameters.AddWithValue("$dimensions", vector.Length);
            upsert.Parameters.AddWithValue("$createdAt", createdAt);
            upsert.ExecuteNonQuery();
        }

        return BuildSummary(posts.Count, embedded: pending.Count, skipped: posts.Count - pending.Count);
    }

    private static CallToolResult BuildSummary(int totalPosts, int embedded, int skipped)
    {
        return new CallToolResult
        {
            Content = [new TextContentBlock
            {
                Text = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["total_posts"] = totalPosts,
                    ["embedded"] = embedded,
                    ["skipped_unchanged"] = skipped,
                    ["model"] = EmbeddingModel,
                }),
            }],
        };
    }

    private static string ComputeHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes);
    }
}
```

- [ ] **Step 2: Verify it builds**

Run: `dotnet build src/DevBlog.McpServer/DevBlog.McpServer.csproj`
Expected: `Build succeeded.` with no errors.

- [ ] **Step 3: Commit**

```bash
git add src/DevBlog.McpServer/EmbeddingTools.cs
git commit -m "feat: vectorize_posts MCP tool'unu ve PostEmbeddings tablosunu ekle"
```

---

### Task 3: `search_posts_semantic` tool

**Files:**
- Modify: `src/DevBlog.McpServer/EmbeddingTools.cs`

**Interfaces:**
- Consumes: `PostEmbeddings` table and `VoyageAiClient.EmbedAsync` from Tasks 1–2.
- Produces: `search_posts_semantic` MCP tool returning `List<Dictionary<string, object?>>` with keys `slug`, `title`, `score`.

- [ ] **Step 1: Append `search_posts_semantic` and `CosineSimilarity` to `EmbeddingTools.cs`**

Add these two methods inside the `EmbeddingTools` class, after `VectorizePosts` (before the closing brace of the class):

```csharp
    [McpServerTool(Name = "search_posts_semantic"), Description("Sorgu metnini VoyageAI ile vektörleyip, PostEmbeddings tablosundaki vektörlerle kosinüs benzerliğine göre en alakalı postları döndürür. Önce vectorize_posts tool'u çalıştırılmış olmalıdır.")]
    public static async Task<CallToolResult> SearchPostsSemantic(
        VoyageAiClient voyageAiClient,
        [Description("Aranacak sorgu metni.")] string query,
        CancellationToken cancellationToken,
        [Description("Döndürülecek maksimum post sayısı. Varsayılan değer 5'tir.")] int limit = 5)
    {
        using var connection = new SqliteConnection($"Data Source={Program.SqliteDbPath}");
        connection.Open();

        var rows = new List<(string Slug, string Title, float[] Embedding)>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT p.Slug, p.Title, e.Embedding
                FROM PostEmbeddings e
                JOIN Posts p ON p.Id = e.PostId
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var slug = reader.GetString(0);
                var title = reader.GetString(1);
                var bytes = (byte[])reader[2];
                var vector = new float[bytes.Length / sizeof(float)];
                Buffer.BlockCopy(bytes, 0, vector, 0, bytes.Length);
                rows.Add((slug, title, vector));
            }
        }

        if (rows.Count == 0)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = "PostEmbeddings tablosu boş. Önce vectorize_posts tool'unu çalıştırın." }],
            };
        }

        List<float[]> queryEmbeddings;
        try
        {
            queryEmbeddings = await voyageAiClient.EmbedAsync([query], "query", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = ex.Message }],
            };
        }

        var queryVector = queryEmbeddings[0];
        var results = rows
            .Select(r => new
            {
                r.Slug,
                r.Title,
                Score = CosineSimilarity(queryVector, r.Embedding),
            })
            .OrderByDescending(r => r.Score)
            .Take(limit)
            .Select(r => new Dictionary<string, object?>
            {
                ["slug"] = r.Slug,
                ["title"] = r.Title,
                ["score"] = r.Score,
            })
            .ToList();

        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = System.Text.Json.JsonSerializer.Serialize(results) }],
        };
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
```

- [ ] **Step 2: Verify it builds**

Run: `dotnet build src/DevBlog.McpServer/DevBlog.McpServer.csproj`
Expected: `Build succeeded.` with no errors.

- [ ] **Step 3: Commit**

```bash
git add src/DevBlog.McpServer/EmbeddingTools.cs
git commit -m "feat: search_posts_semantic MCP tool'unu ekle"
```

---

### Task 4: Schema resource text, `.mcp.json` env passthrough, end-to-end manual verification

**Files:**
- Modify: `src/DevBlog.McpServer/SchemaResources.cs`
- Modify: `.mcp.json`

**Interfaces:**
- Consumes: `vectorize_posts` and `search_posts_semantic` tools from Tasks 2–3 (manual verification only, no new code interfaces produced).

- [ ] **Step 1: Add `PostEmbeddings` to the schema resource text**

In `src/DevBlog.McpServer/SchemaResources.cs`, edit the `SchemaText` constant — add a new table block after the `PostLikes` block (before the closing `"""`):

```csharp
        Tablo: PostLikes
          - Id                 INTEGER  (PK)
          - PostId             INTEGER  (FK -> Posts.Id)
          - IpHash             TEXT
          - CreatedAt          TEXT     (DATETIME)
          - (PostId, IpHash)   UNIQUE

        Tablo: PostEmbeddings
          - PostId             INTEGER  (PK, FK -> Posts.Id)
          - Model              TEXT
          - ContentHash        TEXT
          - Embedding          BLOB     (float32 vektör, paketlenmiş)
          - Dimensions         INTEGER
          - CreatedAt          TEXT     (DATETIME)
        """;
```

(This replaces the existing `PostLikes` block's ending — the new `PostEmbeddings` block is inserted between it and the closing `""";`.)

- [ ] **Step 2: Add `VOYAGE_API_KEY` env passthrough to `.mcp.json`**

Edit `.mcp.json` so the `devblog-data` entry becomes:

```json
{
  "mcpServers": {
    "devblog-post-search": {
      "command": "node",
      "args": ["mcp-server/index.js"]
    },
    "devblog-data": {
      "command": "dotnet",
      "args": ["run", "--project", "src/DevBlog.McpServer/DevBlog.McpServer.csproj"],
      "env": {
        "VOYAGE_API_KEY": "${VOYAGE_API_KEY}"
      }
    }
  }
}
```

- [ ] **Step 3: Verify it builds**

Run: `dotnet build src/DevBlog.McpServer/DevBlog.McpServer.csproj`
Expected: `Build succeeded.` with no errors.

- [ ] **Step 4: Commit**

```bash
git add src/DevBlog.McpServer/SchemaResources.cs .mcp.json
git commit -m "docs: PostEmbeddings tablosunu şema kaynağına ekle, VOYAGE_API_KEY'i mcp.json'a ekle"
```

- [ ] **Step 5: Manual end-to-end verification**

Prerequisite: `VOYAGE_API_KEY` must be set in the environment that launches Claude Code / the `devblog-data` MCP server (this is an external setup step for the user, not something to automate).

1. Restart the `devblog-data` MCP server connection (e.g. reload the MCP client / restart Claude Code) so it picks up the new tools and `.mcp.json` env entry.
2. Call the `vectorize_posts` tool with no arguments. Expected: a JSON result like `{"total_posts": N, "embedded": N, "skipped_unchanged": 0, "model": "voyage-3.5-lite"}` (not `IsError: true`).
3. Call `vectorize_posts` again. Expected: `"embedded": 0, "skipped_unchanged": N` (hash-based skip works).
4. Call `search_posts_semantic` with a `query` matching a topic from one of the seeded posts and `limit: 3`. Expected: a JSON array of up to 3 `{slug, title, score}` objects, sorted by descending `score`, with the most topically relevant post first.
5. If `VOYAGE_API_KEY` is intentionally unset, calling either tool should return `IsError: true` with the message from `VoyageAiClient`'s constructor — confirms the error path doesn't crash the server process.

No commit for this step — it's verification only.

---

## Self-Review Notes

- **Spec coverage:** `VoyageAiClient` (Task 1), `EmbeddingTools.vectorize_posts` + `PostEmbeddings` table (Task 2), `EmbeddingTools.search_posts_semantic` (Task 3), `SchemaResources.cs` + `.mcp.json` env (Task 4) — all spec sections have a corresponding task.
- **Type consistency:** `VoyageAiClient.EmbedAsync(IReadOnlyList<string>, string, CancellationToken) -> Task<List<float[]>>` defined in Task 1 is called identically in Tasks 2 and 3. `Program.SqliteDbPath` (existing field) used consistently across Tasks 2–3.
- **No placeholders:** all steps contain full, runnable code; no TBD/TODO markers.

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

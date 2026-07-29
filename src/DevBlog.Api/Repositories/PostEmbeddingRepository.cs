using Microsoft.Data.Sqlite;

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

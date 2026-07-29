namespace DevBlog.Api.Repositories;

public record SimilarPost(string Slug, string Title, string Content, double Score);

public interface IPostEmbeddingRepository
{
    Task<IReadOnlyList<SimilarPost>> GetTopSimilarAsync(float[] queryVector, int topK, CancellationToken ct);
}

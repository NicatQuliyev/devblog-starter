using System.Runtime.CompilerServices;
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
        [EnumeratorCancellation] CancellationToken ct)
    {
        List<float[]>? queryEmbeddings = null;
        string? embedError = null;
        try
        {
            queryEmbeddings = await _voyageAiClient.EmbedAsync([question], "query", ct);
        }
        catch (InvalidOperationException ex)
        {
            embedError = ex.Message;
        }

        if (embedError is not null)
        {
            yield return new ChatStreamEvent.Error(embedError);
            yield break;
        }

        var similarPosts = await _postEmbeddingRepository.GetTopSimilarAsync(queryEmbeddings![0], TopK, ct);

        var systemPrompt = BuildSystemPrompt(similarPosts, out var relevantPosts);

        var deltas = _anthropicClient.StreamMessageAsync(systemPrompt, question, ct);
        await using var enumerator = deltas.GetAsyncEnumerator(ct);

        string? generationError = null;
        while (true)
        {
            string current;
            try
            {
                if (!await enumerator.MoveNextAsync())
                {
                    break;
                }
                current = enumerator.Current;
            }
            catch (InvalidOperationException ex)
            {
                generationError = ex.Message;
                break;
            }

            yield return new ChatStreamEvent.Delta(current);
        }

        if (generationError is not null)
        {
            yield return new ChatStreamEvent.Error(generationError);
            yield break;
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

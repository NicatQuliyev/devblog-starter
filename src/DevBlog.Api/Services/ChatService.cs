using System.Runtime.CompilerServices;
using DevBlog.Api.Infrastructure;
using DevBlog.Api.Repositories;

namespace DevBlog.Api.Services;

public class ChatService : IChatService
{
    private const int TopK = 3;
    // Repository'den skorlanmış tüm postları alacak kadar büyük olmalı; aksi halde
    // threshold/margin filtrelemesi zaten TopK'ya kırpılmış bir alt kümeye uygulanır.
    private const int CandidatePoolSize = 1000;
    private const double RelevanceThreshold = 0.45;
    private const double RelativeMargin = 0.6;

    private readonly VoyageAiClient _voyageAiClient;
    private readonly IPostEmbeddingRepository _postEmbeddingRepository;
    private readonly GeminiClient _geminiClient;
    private readonly AnthropicClient _anthropicClient;

    public ChatService(
        VoyageAiClient voyageAiClient,
        IPostEmbeddingRepository postEmbeddingRepository,
        GeminiClient geminiClient,
        AnthropicClient anthropicClient)
    {
        _voyageAiClient = voyageAiClient;
        _postEmbeddingRepository = postEmbeddingRepository;
        _geminiClient = geminiClient;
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

        var similarPosts = await _postEmbeddingRepository.GetTopSimilarAsync(queryEmbeddings![0], CandidatePoolSize, ct);

        var systemPrompt = BuildSystemPrompt(similarPosts, out var relevantPosts);

        // Gemini (free tier) varsayılan sağlayıcıdır. İlk chunk alınmadan hata olursa
        // (ör. GEMINI_API_KEY eksik/kota doldu) Anthropic'e sessizce düşülür. Stream
        // başladıktan sonra bir hata olursa akış zaten kullanıcıya ulaşmış demektir,
        // bu durumda temiz bir şekilde yeniden başlatmak yerine hata olarak bildirilir.
        var geminiDeltas = _geminiClient.StreamGenerateContentAsync(systemPrompt, question, ct);
        var geminiEnumerator = geminiDeltas.GetAsyncEnumerator(ct);

        string? firstChunk = null;
        var geminiAvailable = false;
        try
        {
            if (await geminiEnumerator.MoveNextAsync())
            {
                firstChunk = geminiEnumerator.Current;
                geminiAvailable = true;
            }
        }
        catch (InvalidOperationException)
        {
            geminiAvailable = false;
        }

        string? generationError;
        if (geminiAvailable)
        {
            if (firstChunk is not null)
            {
                yield return new ChatStreamEvent.Delta(firstChunk);
            }

            generationError = null;
            while (true)
            {
                string current;
                try
                {
                    if (!await geminiEnumerator.MoveNextAsync())
                    {
                        break;
                    }
                    current = geminiEnumerator.Current;
                }
                catch (InvalidOperationException ex)
                {
                    generationError = ex.Message;
                    break;
                }

                yield return new ChatStreamEvent.Delta(current);
            }

            await geminiEnumerator.DisposeAsync();
        }
        else
        {
            await geminiEnumerator.DisposeAsync();

            var anthropicDeltas = _anthropicClient.StreamMessageAsync(systemPrompt, question, ct);
            await using var anthropicEnumerator = anthropicDeltas.GetAsyncEnumerator(ct);

            generationError = null;
            while (true)
            {
                string current;
                try
                {
                    if (!await anthropicEnumerator.MoveNextAsync())
                    {
                        break;
                    }
                    current = anthropicEnumerator.Current;
                }
                catch (InvalidOperationException ex)
                {
                    generationError = ex.Message;
                    break;
                }

                yield return new ChatStreamEvent.Delta(current);
            }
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
        // similarPosts zaten skora göre azalan sırada (bkz. PostEmbeddingRepository).
        // Önce mutlak eşik + en iyi skora göre göreli marj ile alakasız komşular elenir,
        // ardından en fazla TopK sonuç gösterilir. Eşik yalnızca sabit boyutlu bir
        // top-K penceresine değil, tüm sıralı listeye uygulanır.
        var topScore = similarPosts.Count > 0 ? similarPosts[0].Score : 0;
        var minScore = Math.Max(RelevanceThreshold, topScore * RelativeMargin);

        relevantPosts = similarPosts
            .Where(p => p.Score >= minScore)
            .Take(TopK)
            .ToList();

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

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

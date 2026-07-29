using System.Text.Json;
using DevBlog.Api.Services;

namespace DevBlog.Api.Endpoints;

public static class ChatEndpoint
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
                    ChatStreamEvent.Delta d => ("delta", JsonSerializer.Serialize(new ChatDeltaResponse(d.Text), JsonOptions)),
                    ChatStreamEvent.Sources s => ("sources", JsonSerializer.Serialize(
                        new ChatSourcesResponse(s.Items.Select(i => new ChatSourceResponse(i.Slug, i.Title, i.Score)).ToList()), JsonOptions)),
                    ChatStreamEvent.Error e => ("error", JsonSerializer.Serialize(new ChatErrorResponse(e.Message), JsonOptions)),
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

using System.Security.Claims;
using DevBlog.Api.Data;
using DevBlog.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Endpoints;

public static class PostsEndpoint
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/posts", async (IPostService postService, int page = 1, int pageSize = 10, string? tag = null) =>
            Results.Ok(await postService.GetPostsAsync(page, pageSize, tag)));

        app.MapGet("/posts/{slug}", async (string slug, AppDbContext db) =>
        {
            var post = await db.Posts
                .Include(p => p.Author)
                .Include(p => p.Comments)
                .Where(p => p.Slug == slug)
                .Select(p => new
                {
                    p.Id,
                    p.Title,
                    p.Content,
                    p.Slug,
                    p.Tags,
                    p.PublishedAt,
                    Author = p.Author.Username,
                    Comments = p.Comments.OrderBy(c => c.CreatedAt).Select(c => new
                    {
                        c.Id,
                        c.AuthorName,
                        c.Body,
                        c.CreatedAt
                    })
                })
                .FirstOrDefaultAsync();

            return post is null ? Results.NotFound() : Results.Ok(post);
        });

        app.MapPost("/posts", async (CreatePostRequest req, IPostService postService, ClaimsPrincipal user) =>
        {
            var authorId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var (success, post) = await postService.CreatePostAsync(req, authorId);

            return success
                ? Results.Created($"/posts/{post!.Slug}", post)
                : Results.Conflict(new { message = $"'{req.Slug}' slug'ına sahip bir yazı zaten mevcut." });
        }).RequireAuthorization();
    }
}

public record CreatePostRequest(string Title, string Content, string Slug, string Tags);
public record CreatePostResponse(int Id, string Slug);
public record PostSummaryResponse(int Id, string Title, string Slug, string Tags, DateTime PublishedAt, string Author);
public record GetPostsResponse(IEnumerable<PostSummaryResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages);

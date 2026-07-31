using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DevBlog.Api.Data;
using DevBlog.Api.Repositories;
using DevBlog.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Endpoints;

public static class PostsEndpoint
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/posts", async (IPostService postService, int page = 1, int pageSize = 10, string? tag = null) =>
            Results.Ok(await postService.GetPostsAsync(page, pageSize, tag)));

        app.MapGet("/posts/search", async (IPostService postService, string q, int page = 1, int pageSize = 10) =>
        {
            var (success, result) = await postService.SearchPostsAsync(q, page, pageSize);
            return success
                ? Results.Ok(result)
                : Results.BadRequest(new { message = "Arama sorgusu en az 2 karakter olmalıdır." });
        });

        app.MapGet("/posts/{slug}", async (string slug, AppDbContext db, IPostLikeRepository postLikeRepository, HttpContext httpContext) =>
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

            if (post is null) return Results.NotFound();

            var likeCount = await postLikeRepository.GetLikeCountAsync(post.Id);
            var ipHash = HashIpAddress(httpContext);
            var hasLiked = await postLikeRepository.HasLikedAsync(post.Id, ipHash);

            return Results.Ok(new
            {
                post.Id,
                post.Title,
                post.Content,
                post.Slug,
                post.Tags,
                post.PublishedAt,
                post.Author,
                post.Comments,
                CommentCount = post.Comments.Count(),
                LikeCount = likeCount,
                HasLiked = hasLiked
            });
        });

        app.MapPost("/posts", async (CreatePostRequest req, IPostService postService, ClaimsPrincipal user) =>
        {
            var authorId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var (success, post) = await postService.CreatePostAsync(req, authorId);

            return success
                ? Results.Created($"/posts/{post!.Slug}", post)
                : Results.Conflict(new { message = $"'{req.Slug}' slug'ına sahip bir yazı zaten mevcut." });
        }).RequireAuthorization();

        app.MapPost("/posts/{slug}/like", async (string slug, ILikeService likeService, HttpContext httpContext) =>
        {
            var ipHash = HashIpAddress(httpContext);
            var result = await likeService.LikePostAsync(slug, ipHash);

            return result is null ? Results.NotFound() : Results.Ok(result);
        });
    }

    private static string HashIpAddress(HttpContext httpContext)
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(ip));
        return Convert.ToHexString(bytes);
    }
}

public record CreatePostRequest(string Title, string Content, string Slug, string Tags);
public record CreatePostResponse(int Id, string Slug);
public record PostSummaryResponse(int Id, string Title, string Slug, string Tags, DateTime PublishedAt, string Author, int LikeCount, int CommentCount);
public record GetPostsResponse(IEnumerable<PostSummaryResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages);
public record LikePostResponse(int LikeCount, bool AlreadyLiked);

using DevBlog.Api.Data;
using DevBlog.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Repositories;

public class PostRepository(AppDbContext db) : IPostRepository
{
    public Task<bool> SlugExistsAsync(string slug) =>
        db.Posts.AnyAsync(p => p.Slug == slug);

    public Task<Post?> GetBySlugAsync(string slug) =>
        db.Posts.FirstOrDefaultAsync(p => p.Slug == slug);

    public async Task AddAsync(Post post)
    {
        db.Posts.Add(post);
        await db.SaveChangesAsync();
    }

    public async Task<(IReadOnlyList<Post> Items, int TotalCount)> GetAllAsync(int page, int pageSize, string? tag)
    {
        var query = db.Posts.Include(p => p.Author).OrderByDescending(p => p.PublishedAt).AsQueryable();

        if (!string.IsNullOrWhiteSpace(tag))
        {
            query = query.Where(p => ("," + p.Tags + ",").Contains("," + tag + ","));
        }

        var totalCount = await query.CountAsync();

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<(IReadOnlyList<Post> Items, int TotalCount)> SearchAsync(string query, int page, int pageSize)
    {
        var pattern = $"%{query}%";
        var q = db.Posts
            .Include(p => p.Author)
            .Where(p =>
                EF.Functions.Like(p.Title, pattern) ||
                EF.Functions.Like(p.Content, pattern) ||
                EF.Functions.Like(p.Tags, pattern))
            .OrderByDescending(p => p.PublishedAt)
            .AsQueryable();

        var totalCount = await q.CountAsync();

        var items = await q
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }
}

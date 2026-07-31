using DevBlog.Api.Data;
using DevBlog.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Repositories;

public class CommentRepository(AppDbContext db) : ICommentRepository
{
    public async Task<(IReadOnlyList<Comment> Items, int TotalCount)> GetAllAsync(int page, int pageSize)
    {
        var query = db.Comments.Include(c => c.Post).OrderByDescending(c => c.CreatedAt);

        var totalCount = await query.CountAsync();

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<Dictionary<int, int>> GetCommentCountsAsync(IEnumerable<int> postIds)
    {
        var ids = postIds.ToList();

        return await db.Comments
            .Where(c => ids.Contains(c.PostId))
            .GroupBy(c => c.PostId)
            .Select(g => new { PostId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PostId, x => x.Count);
    }
}

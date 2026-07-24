using DevBlog.Api.Data;
using DevBlog.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Repositories;

public class PostLikeRepository(AppDbContext db) : IPostLikeRepository
{
    public Task<bool> HasLikedAsync(int postId, string ipHash) =>
        db.PostLikes.AnyAsync(pl => pl.PostId == postId && pl.IpHash == ipHash);

    public async Task AddLikeAsync(int postId, string ipHash)
    {
        db.PostLikes.Add(new PostLike
        {
            PostId = postId,
            IpHash = ipHash,
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
    }

    public Task<int> GetLikeCountAsync(int postId) =>
        db.PostLikes.CountAsync(pl => pl.PostId == postId);

    public async Task<Dictionary<int, int>> GetLikeCountsAsync(IEnumerable<int> postIds)
    {
        var ids = postIds.ToList();

        return await db.PostLikes
            .Where(pl => ids.Contains(pl.PostId))
            .GroupBy(pl => pl.PostId)
            .Select(g => new { PostId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PostId, x => x.Count);
    }
}

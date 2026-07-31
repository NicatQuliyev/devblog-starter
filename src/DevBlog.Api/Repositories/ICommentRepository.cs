using DevBlog.Api.Models;

namespace DevBlog.Api.Repositories;

public interface ICommentRepository
{
    Task<(IReadOnlyList<Comment> Items, int TotalCount)> GetAllAsync(int page, int pageSize);
    Task<Dictionary<int, int>> GetCommentCountsAsync(IEnumerable<int> postIds);
}

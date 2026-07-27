using DevBlog.Api.Models;

namespace DevBlog.Api.Repositories;

public interface IPostRepository
{
    Task<bool> SlugExistsAsync(string slug);
    Task AddAsync(Post post);
    Task<(IReadOnlyList<Post> Items, int TotalCount)> GetAllAsync(int page, int pageSize, string? tag);
    Task<Post?> GetBySlugAsync(string slug);
    Task<(IReadOnlyList<Post> Items, int TotalCount)> SearchAsync(string query, int page, int pageSize);
}

namespace DevBlog.Api.Repositories;

public interface IPostLikeRepository
{
    Task<bool> HasLikedAsync(int postId, string ipHash);
    Task AddLikeAsync(int postId, string ipHash);
    Task<int> GetLikeCountAsync(int postId);
    Task<Dictionary<int, int>> GetLikeCountsAsync(IEnumerable<int> postIds);
}

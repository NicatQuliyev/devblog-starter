using DevBlog.Api.Endpoints;

namespace DevBlog.Api.Services;

public interface IPostService
{
    Task<(bool Success, CreatePostResponse? Post)> CreatePostAsync(CreatePostRequest request, int authorId);
    Task<GetPostsResponse> GetPostsAsync(int page, int pageSize, string? tag);
    Task<(bool Success, GetPostsResponse? Result)> SearchPostsAsync(string query, int page, int pageSize);
}

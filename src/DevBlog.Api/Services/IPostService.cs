using DevBlog.Api.Endpoints;

namespace DevBlog.Api.Services;

public interface IPostService
{
    Task<(bool Success, CreatePostResponse? Post)> CreatePostAsync(CreatePostRequest request, int authorId);
    Task<GetPostsResponse> GetPostsAsync(int page, int pageSize, string? tag);
}

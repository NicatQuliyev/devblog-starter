using DevBlog.Api.Endpoints;

namespace DevBlog.Api.Services;

public interface ICommentService
{
    Task<GetCommentsResponse> GetAllAsync(int page, int pageSize);
}

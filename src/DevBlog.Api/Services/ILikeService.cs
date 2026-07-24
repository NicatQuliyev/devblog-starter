using DevBlog.Api.Endpoints;

namespace DevBlog.Api.Services;

public interface ILikeService
{
    Task<LikePostResponse?> LikePostAsync(string slug, string ipHash);
}

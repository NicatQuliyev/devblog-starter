using DevBlog.Api.Endpoints;
using DevBlog.Api.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Services;

public class LikeService(IPostRepository postRepository, IPostLikeRepository postLikeRepository) : ILikeService
{
    public async Task<LikePostResponse?> LikePostAsync(string slug, string ipHash)
    {
        var post = await postRepository.GetBySlugAsync(slug);
        if (post is null)
        {
            return null;
        }

        var alreadyLiked = await postLikeRepository.HasLikedAsync(post.Id, ipHash);

        if (!alreadyLiked)
        {
            try
            {
                await postLikeRepository.AddLikeAsync(post.Id, ipHash);
            }
            catch (DbUpdateException)
            {
                // Eşzamanlı istek aynı (PostId, IpHash) çiftini zaten eklemiş olabilir
                // (unique index ihlali) — bu durumda beğeni zaten kaydedilmiş sayılır.
                alreadyLiked = true;
            }
        }

        var likeCount = await postLikeRepository.GetLikeCountAsync(post.Id);

        return new LikePostResponse(likeCount, alreadyLiked);
    }
}

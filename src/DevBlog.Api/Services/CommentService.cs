using DevBlog.Api.Endpoints;
using DevBlog.Api.Repositories;

namespace DevBlog.Api.Services;

public class CommentService(ICommentRepository commentRepository) : ICommentService
{
    public async Task<GetCommentsResponse> GetAllAsync(int page, int pageSize)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (items, totalCount) = await commentRepository.GetAllAsync(page, pageSize);

        var responseItems = items.Select(c => new CommentResponse(
            c.Id,
            c.AuthorName,
            c.Body,
            c.CreatedAt,
            c.PostId,
            c.Post.Slug,
            c.Post.Title));

        return new GetCommentsResponse(
            responseItems,
            page,
            pageSize,
            totalCount,
            (int)Math.Ceiling(totalCount / (double)pageSize));
    }
}

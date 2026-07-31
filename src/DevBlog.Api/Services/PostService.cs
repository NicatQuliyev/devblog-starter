using DevBlog.Api.Endpoints;
using DevBlog.Api.Models;
using DevBlog.Api.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Services;

public class PostService(IPostRepository postRepository, IPostLikeRepository postLikeRepository, ICommentRepository commentRepository) : IPostService
{
    public async Task<(bool Success, CreatePostResponse? Post)> CreatePostAsync(CreatePostRequest request, int authorId)
    {
        if (await postRepository.SlugExistsAsync(request.Slug))
        {
            return (false, null);
        }

        var post = new Post
        {
            Title = request.Title,
            Content = request.Content,
            Slug = request.Slug,
            Tags = request.Tags,
            PublishedAt = DateTime.UtcNow,
            AuthorId = authorId
        };

        try
        {
            await postRepository.AddAsync(post);
        }
        catch (DbUpdateException)
        {
            return (false, null);
        }

        return (true, new CreatePostResponse(post.Id, post.Slug));
    }

    public async Task<GetPostsResponse> GetPostsAsync(int page, int pageSize, string? tag)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (items, totalCount) = await postRepository.GetAllAsync(page, pageSize, tag);

        var likeCounts = await postLikeRepository.GetLikeCountsAsync(items.Select(p => p.Id));
        var commentCounts = await commentRepository.GetCommentCountsAsync(items.Select(p => p.Id));

        var responseItems = items.Select(p => new PostSummaryResponse(
            p.Id, p.Title, p.Slug, p.Tags, p.PublishedAt, p.Author.Username,
            likeCounts.GetValueOrDefault(p.Id), commentCounts.GetValueOrDefault(p.Id)));

        return new GetPostsResponse(
            responseItems,
            page,
            pageSize,
            totalCount,
            (int)Math.Ceiling(totalCount / (double)pageSize));
    }

    public async Task<(bool Success, GetPostsResponse? Result)> SearchPostsAsync(string query, int page, int pageSize)
    {
        var trimmedQuery = query?.Trim() ?? "";
        if (trimmedQuery.Length < 2)
        {
            return (false, null);
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (items, totalCount) = await postRepository.SearchAsync(trimmedQuery, page, pageSize);

        var likeCounts = await postLikeRepository.GetLikeCountsAsync(items.Select(p => p.Id));
        var commentCounts = await commentRepository.GetCommentCountsAsync(items.Select(p => p.Id));

        var responseItems = items.Select(p => new PostSummaryResponse(
            p.Id, p.Title, p.Slug, p.Tags, p.PublishedAt, p.Author.Username,
            likeCounts.GetValueOrDefault(p.Id), commentCounts.GetValueOrDefault(p.Id)));

        var result = new GetPostsResponse(
            responseItems,
            page,
            pageSize,
            totalCount,
            (int)Math.Ceiling(totalCount / (double)pageSize));

        return (true, result);
    }
}

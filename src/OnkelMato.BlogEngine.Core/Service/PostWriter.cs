using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;

namespace OnkelMato.BlogEngine.Core.Service;

public sealed class PostWriter(IBlogEngineRepositoryFactory repositories)
{
    public Task<PostWriteResult> CreateAsync(Guid blogId, PostWriteInput input, CancellationToken cancellationToken = default) =>
        SaveAsync(blogId, null, input, cancellationToken);

    public Task<PostWriteResult> UpdateAsync(Guid blogId, Guid postId, PostWriteInput input, CancellationToken cancellationToken = default) =>
        SaveAsync(blogId, postId, input, cancellationToken);

    private async Task<PostWriteResult> SaveAsync(Guid blogId, Guid? postId, PostWriteInput input, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(input.ShowState))
            return new(PostWriteStatus.InvalidShowState, "Invalid showState.");

        var reader = repositories.Read(blogId);
        var post = postId is Guid id ? await reader.PostAsync(id, cancellationToken) : new Post();
        if (post is null)
            return new(PostWriteStatus.NotFound, $"Post {postId} was not found.");

        var image = input.HeaderImageId is Guid imageId ? await reader.PostImageAsync(imageId, cancellationToken) : null;
        if (input.HeaderImageId.HasValue && image is null)
            return new(PostWriteStatus.InvalidHeaderImage, "headerImageId does not belong to this blog.");

        post.Title = input.Title;
        post.MdPreview = input.MdPreview;
        post.MdContent = input.MdContent;
        post.ShowState = input.ShowState;
        post.PublishedAt = input.PublishedAt;
        post.Order = input.Order;
        post.HeaderImage = image;
        post.PostTags = (input.Tags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var writer = repositories.Edit(blogId);
        var result = postId.HasValue
            ? await writer.UpdatePost(post, cancellationToken)
            : await writer.AddPost(post, cancellationToken);
        return result.IsSuccess
            ? new(PostWriteStatus.Saved, Post: result.Value)
            : new(PostWriteStatus.Conflict, result.ErrorMessage);
    }
}

public sealed record PostWriteInput(
    string Title,
    string MdPreview,
    string? MdContent,
    ShowState ShowState,
    DateTime PublishedAt,
    int Order,
    Guid? HeaderImageId,
    IEnumerable<string>? Tags);

public enum PostWriteStatus
{
    Saved,
    InvalidShowState,
    InvalidHeaderImage,
    NotFound,
    Conflict
}

public sealed record PostWriteResult(PostWriteStatus Status, string? Message = null, Post? Post = null);

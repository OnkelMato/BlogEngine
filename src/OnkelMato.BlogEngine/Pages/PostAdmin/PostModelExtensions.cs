using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Pages.PostAdmin;

public static class PostModelExtensions
{
    public static PostModel ToModel(this Post post, string? publicLink = null)
    {
        if (post == null) throw new ArgumentNullException(nameof(post));

        return new PostModel()
        {
            UniqueId = post.UniqueId,
            Title = post.Title,
            MdContent = post.MdContent,
            UpdatedAt = post.UpdatedAt,
            PublishedAt = post.PublishedAt,
            Order = post.Order,
            ShowState = post.ShowState.FromShowState(),
            HeaderImage = post.HeaderImage?.UniqueId,
            MdPreview = post.MdPreview,
            Tags = string.Join(',', post.PostTags.ToArray()),
            PublicLink = publicLink,
        };
    }

    internal static PostWriteInput ToWriteInput(this PostModel model) =>
        new(model.Title, model.MdPreview, model.MdContent, model.ShowState.ToShowState(),
            model.PublishedAt, model.Order, model.HeaderImage,
            model.Tags?.Split(',').Select(tag => tag.Trim()));

    public static Post FromModel(this PostModel postModel, PostImage? headerImage, IEnumerable<string> tags)
    {
        if (postModel == null) throw new ArgumentNullException(nameof(postModel));

        return new Post()
        {
            UniqueId = postModel.UniqueId,
            Title = postModel.Title,
            MdContent = postModel.MdContent,
            UpdatedAt = postModel.UpdatedAt,
            PublishedAt = postModel.PublishedAt,
            Order = postModel.Order,
            HeaderImage = headerImage,
            ShowState = postModel.ShowState.ToShowState(),
            MdPreview = postModel.MdPreview,
            PostTags = tags.ToList(),
        };
    }
}
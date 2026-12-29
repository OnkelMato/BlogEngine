using FluentAssertions;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Pages.PostAdmin;

namespace OnkelMato.BlogEngine.Tests.PostAdmin;

[TestFixture]
public sealed class PostModelExtensionsTests
{
    [Test]
    public void ToModel_MapsPostFieldsAndTags()
    {
        var post = new Post
        {
            UniqueId = Guid.NewGuid(),
            Title = "Test post",
            MdPreview = "Preview",
            MdContent = "Body",
            ShowState = ShowState.BlogAndFooter,
            UpdatedAt = new DateTime(2026, 1, 2),
            PublishedAt = new DateTime(2026, 1, 1),
            Order = 7,
            PostTags = ["markdown", "testing"]
        };

        var model = post.ToModel();

        model.UniqueId.Should().Be(post.UniqueId);
        model.Title.Should().Be(post.Title);
        model.MdPreview.Should().Be(post.MdPreview);
        model.MdContent.Should().Be(post.MdContent);
        model.ShowState.Should().Be(ShowStateModel.BlogAndFooter);
        model.Tags.Should().Be("markdown,testing");
    }

    [Test]
    public void FromModel_MapsFieldsAndSplitsSuppliedTags()
    {
        var model = new PostModel
        {
            Title = "Mapped post",
            MdPreview = "Preview",
            MdContent = "Body",
            ShowState = ShowStateModel.BlogAndMenu,
            Order = 3
        };

        var post = model.FromModel(null, ["c#", "markdig"]);

        post.Title.Should().Be(model.Title);
        post.MdPreview.Should().Be(model.MdPreview);
        post.MdContent.Should().Be(model.MdContent);
        post.ShowState.Should().Be(ShowState.BlogAndMenu);
        post.PostTags.Should().Equal("c#", "markdig");
    }
}

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class RssIntegrationTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineEditRepository _edit = null!;
    private BlogEngineRssProvider _rss = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        var id = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = id, Title = "Test blog", Description = "Description", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
        var provider = new StaticBlogIdProvider(id);
        _edit = new BlogEngineEditRepository(_db, provider);
        var links = Substitute.For<ILinkFactory>();
        links.CreatePostLink(Arg.Any<Post>()).Returns(call => "https://example.test/posts/" + call.Arg<Post>().UniqueId);
        var renderer = Substitute.For<IMarkdownHtmlRenderer>();
        renderer.RenderToHtml(Arg.Any<string>()).Returns(call => "<p>" + call.Arg<string>() + "</p>");
        _rss = new BlogEngineRssProvider(new BlogEngineReadRepository(_db, provider), links, renderer);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task Feed_ContainsOnlyPublishedPostsAndRendersMarkdown()
    {
        var published = new Post { Title = "Published", MdPreview = "preview", MdContent = "body", ShowState = ShowState.Blog, PublishedAt = DateTime.UtcNow, PostTags = ["tag"] };
        await _edit.AddPost(published);
        await _edit.AddPost(new Post { Title = "Draft", MdPreview = "preview", ShowState = ShowState.None, PublishedAt = DateTime.UtcNow });
        var feed = await _rss.RetrieveSyndicationFeed();
        feed.Title.Text.Should().Be("Test blog");
        var item = feed.Items.Should().ContainSingle().Subject;
        item.Title.Text.Should().Be("Published");
        item.Summary.Text.Should().Be("<p>preview</p>");
        item.Id.Should().Be(published.UniqueId.ToString());
        item.Categories.Select(x => x.Name).Should().Equal("tag");
        item.Links.Should().ContainSingle().Which.Uri.AbsoluteUri.Should().EndWith(published.UniqueId.ToString());
    }

    [Test]
    public async Task DisabledFeed_ExplainsThatRssIsUnavailable()
    {
        var feed = await _rss.RetrieveEmptyFeed();
        feed.Title.Text.Should().Be("Test blog");
        feed.Items.Should().ContainSingle().Which.Title.Text.Should().Contain("not enabled");
    }

    [Test]
    public async Task Feed_WithNoPublishedPosts_ReturnsAnEmptyFeed()
    {
        var feed = await _rss.RetrieveSyndicationFeed();
        feed.Items.Should().BeEmpty();
    }
}

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class RepositoryIntegrationTests
{
    private SqliteBlogEngineContext _db = null!;
    private Guid _blogId;
    private BlogEngineEditRepository _edit = null!;
    private BlogEngineReadRepository _read = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        _blogId = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = _blogId, Title = "Test", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
        var provider = new StaticBlogIdProvider(_blogId);
        _edit = new BlogEngineEditRepository(_db, provider);
        _read = new BlogEngineReadRepository(_db, provider);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task BlogUpdate_PersistsValuesAndMissingBlogReturnsFalse()
    {
        (await _edit.UpdateBlog("New", "Description", "body{} ")).Should().BeTrue();
        _db.ChangeTracker.Clear();
        _read.Blog().Should().BeEquivalentTo(new { Title = "New", Description = "Description", CSS = "body{} " }, o => o.ExcludingMissingMembers());
        var missing = new BlogEngineEditRepository(_db, new StaticBlogIdProvider(Guid.NewGuid()));
        (await missing.UpdateBlog("x", null, null)).Should().BeFalse();
        Action getBlog = () => _ = missing.Blog;
        getBlog.Should().Throw<InvalidOperationException>().WithMessage("Blog not found");
    }

    [Test]
    public async Task PostLifecycle_PreservesContentAndReplacesTags()
    {
        var post = new Post { Title = "First", MdPreview = "Preview", MdContent = "Body", ShowState = ShowState.Blog, PublishedAt = new DateTime(2026, 1, 1), PostTags = ["one", "one", "two"] };
        (await _edit.AddPost(post)).IsSuccess.Should().BeTrue();
        post.UniqueId.Should().NotBeEmpty();
        var loaded = await _read.PostAsync(post.UniqueId);
        loaded!.PostTags.Should().BeEquivalentTo("one", "two");
        post.Title = "Changed";
        post.PostTags = ["two", "three", "three"];
        (await _edit.UpdatePost(post)).IsSuccess.Should().BeTrue();
        _db.ChangeTracker.Clear();
        var updated = await _read.PostAsync(post.UniqueId);
        updated!.Title.Should().Be("Changed");
        updated.PostTags.Should().BeEquivalentTo("two", "three");
        await _edit.Delete(post);
        (await _read.PostAsync(post.UniqueId)).Should().BeNull();
    }

    [Test]
    public async Task ImageLifecycle_TracksVisibilityAndRejectsUnknownImage()
    {
        var image = new PostImage { Name = "cover.png", ContentType = "image/png", Image = [1, 2, 3], IsPublished = false };
        (await _edit.AddImage(image)).IsSuccess.Should().BeTrue();
        image.UniqueId.Should().NotBeEmpty();
        image.IsPublished = true;
        image.AltText = "cover";
        (await _edit.UpdateImage(image)).IsSuccess.Should().BeTrue();
        _db.ChangeTracker.Clear();
        (await _read.PostImageAsync(image.UniqueId)).Should().BeEquivalentTo(new { IsPublished = true, AltText = "cover", Image = new byte[] { 1, 2, 3 } }, o => o.ExcludingMissingMembers());
        var missing = await _edit.UpdateImage(new PostImage { UniqueId = Guid.NewGuid() });
        missing.IsFailure.Should().BeTrue();
        missing.ErrorMessage.Should().Contain("Cannot find image");
        (await _edit.DeleteImage(image)).IsSuccess.Should().BeTrue();
        (await _read.PostImageAsync(image.UniqueId)).Should().BeNull();
    }

    [Test]
    public async Task ReadPosts_FiltersVisibilityTagsAndPages()
    {
        foreach (var (title, state, order, tag) in new[] { ("draft", ShowState.None, 0, "x"), ("first", ShowState.Blog, 1, "x"), ("second", ShowState.BlogAndMenu, 2, "y"), ("footer", ShowState.Footer, 3, "x") })
            await _edit.AddPost(new Post { Title = title, MdPreview = title, ShowState = state, Order = order, PublishedAt = DateTime.UtcNow, PostTags = [tag] });
        _read.PostsOnBlogCount().Should().Be(2);
        _read.PostsOnBlog(1, 1).Select(p => p.Title).Should().Equal("first");
        _read.PostsOnBlog(2, 1).Select(p => p.Title).Should().Equal("second");
        _read.PostsOnBlog(1, 10, "x").Select(p => p.Title).Should().Equal("first");
        _read.PostsOnBlog(1, 10, "missing").Should().BeEmpty();
        _read.PostsInMenu().Select(p => p.Title).Should().Equal("second");
        _read.PostsInFooter().Select(p => p.Title).Should().Equal("footer");
        (await _read.GetAllPosts()).Should().HaveCount(4);
        Action invalidSize = () => _read.PostsOnBlog(1, 0).ToArray();
        invalidSize.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ReadRepository_DoesNotReturnOtherBlogsContent()
    {
        var post = new Post { Title = "Private", MdPreview = "text", ShowState = ShowState.Blog, PublishedAt = DateTime.UtcNow };
        await _edit.AddPost(post);
        var otherId = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = otherId, Title = "Other", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        var other = new BlogEngineReadRepository(_db, new StaticBlogIdProvider(otherId));
        (await other.PostAsync(post.UniqueId)).Should().BeNull();
        other.PostsOnBlogCount().Should().Be(0);
        other.GetAllImages().Should().BeEmpty();
        (await other.GetAllPosts()).Should().BeEmpty();
    }

    [Test]
    public async Task UpdatePost_WithUnknownHeaderImage_RejectsUpdateWithoutRemovingExistingImage()
    {
        var image = new PostImage { Name = "cover.png", ContentType = "image/png", Image = [1] };
        await _edit.AddImage(image);
        var post = new Post { Title = "Post", MdPreview = "Preview", ShowState = ShowState.Blog, PublishedAt = DateTime.UtcNow, HeaderImage = image };
        await _edit.AddPost(post);
        post.HeaderImage = new PostImage { UniqueId = Guid.NewGuid() };

        var result = await _edit.UpdatePost(post);

        result.IsFailure.Should().BeTrue("an unknown image must not silently clear the current header image");
        _db.ChangeTracker.Clear();
        (await _read.PostAsync(post.UniqueId))!.HeaderImage!.UniqueId.Should().Be(image.UniqueId);
    }
}

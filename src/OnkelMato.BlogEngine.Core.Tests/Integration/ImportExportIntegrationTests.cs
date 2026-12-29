using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class ImportExportIntegrationTests
{
    private SqliteBlogEngineContext _db = null!;
    private Guid _blog;
    private BlogEngineImportExportRepository _import = null!;
    private BlogEngineReadRepository _read = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        _blog = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = _blog, Title = "Original", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
        var provider = new StaticBlogIdProvider(_blog);
        _import = new BlogEngineImportExportRepository(_db, provider);
        _read = new BlogEngineReadRepository(_db, provider);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task FullImport_CreatesImagesAndPostsAndUpdatesExistingItems()
    {
        var created = new DateTime(2020, 1, 2);
        var imageId = Guid.NewGuid();
        var postId = Guid.NewGuid();
        var data = new BlogExportModel
        {
            IsFullExport = true, Title = "Imported", Description = "description", CreatedAt = created,
            PostImages = [new() { UniqueId = imageId, Name = "cover.png", ContentType = "image/png", Image = [1, 2], CreatedAt = created, UpdatedAt = created, IsPublished = true }],
            Posts = [new() { UniqueId = postId, Title = "Post", MdPreview = "preview", MdContent = "body", ShowState = (int)ShowState.Blog, HeaderImage = imageId, CreatedAt = created, PublishedAt = created }]
        };
        await _import.DoImportBlog(data);
        _db.ChangeTracker.Clear();
        _read.Blog()!.Title.Should().Be("Imported");
        var post = await _read.PostAsync(postId);
        post!.HeaderImage!.UniqueId.Should().Be(imageId);
        post.MdContent.Should().Be("body");
        (await _read.PostImageAsync(imageId))!.Image.Should().Equal(1, 2);
        _import = new BlogEngineImportExportRepository(_db, new StaticBlogIdProvider(_blog));
        data.Posts[0].Title = "Updated";
        data.Posts[0].PublishedAt = DateTime.MinValue;
        data.PostImages[0].AltText = "alt";
        await _import.DoImportBlog(data);
        _db.ChangeTracker.Clear();
        post = await _read.PostAsync(postId);
        post!.Title.Should().Be("Updated");
        post.PublishedAt.Should().Be(created);
        (await _read.PostImageAsync(imageId))!.AltText.Should().Be("alt");
        _db.Posts.Should().ContainSingle();
        _db.PostImages.Should().ContainSingle();
    }

    [Test]
    public async Task PartialImport_DoesNotOverwriteBlogMetadata()
    {
        await _import.DoImportBlog(new BlogExportModel { Title = "Ignored", Description = "Ignored", IsFullExport = false });
        _db.ChangeTracker.Clear();
        _read.Blog()!.Title.Should().Be("Original");
    }

    [Test]
    public async Task FullImport_WithDuplicateBlogTitle_UsesDistinctName()
    {
        _db.Blogs.Add(new BlogDb { UniqueId = Guid.NewGuid(), Title = "Taken", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        await _import.DoImportBlog(new BlogExportModel { Title = "Taken", IsFullExport = true });
        _db.ChangeTracker.Clear();
        _read.Blog()!.Title.Should().Be($"Taken ({_blog})");
    }

    [Test]
    public async Task Import_RoundTripsPostTags()
    {
        var post = new Post { UniqueId = Guid.NewGuid(), Title = "Tagged", MdPreview = "preview", PostTags = ["one", "two"] };
        await _import.DoImportBlog(new BlogExportModel { Posts = [post.ToPostExportModel()] });
        _db.ChangeTracker.Clear();
        (await _read.PostAsync(post.UniqueId))!.PostTags.Should().BeEquivalentTo(new[] { "one", "two" }, because: "tags are part of the export and should survive import");
    }
}

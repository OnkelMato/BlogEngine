using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class BlogManagementTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineMgmtRepository _management = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        _management = new BlogEngineMgmtRepository(_db, new StaticBlogIdProvider(Guid.Empty));
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task CreateAndDeleteBlog_ManagesDefaultContent()
    {
        (await _management.CreateBlog(Guid.Empty)).Should().BeEmpty();
        _management.GetAllBlogs().Should().BeEmpty();
        var id = Guid.NewGuid();
        (await _management.CreateBlog(id)).Should().Be(id);
        _management.HasBlog(id).Should().BeTrue();
        (await _management.GetFirstBlogOrDefault())!.UniqueId.Should().Be(id);
        _management.GetAllBlogs().Should().ContainSingle().Which.UniqueId.Should().Be(id);
        var read = new BlogEngineReadRepository(_db, new StaticBlogIdProvider(id));
        read.PostsInFooter().Should().HaveCount(5);
        await _management.DeleteBlog(id);
        _management.HasBlog(id).Should().BeFalse();
        (await _management.GetFirstBlogOrDefault()).Should().BeNull();
        await _management.DeleteBlog(id);
    }

    [Test]
    public async Task ClearPostsAndImages_OnlyRemovesRequestedBlogContents()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await _management.CreateBlog(first);
        await _management.CreateBlog(second);
        await _management.ClearPostsAndImages(first);
        await _db.SaveChangesAsync();
        var one = new BlogEngineReadRepository(_db, new StaticBlogIdProvider(first));
        var two = new BlogEngineReadRepository(_db, new StaticBlogIdProvider(second));
        (await one.GetAllPosts()).Should().BeEmpty();
        (await two.GetAllPosts()).Should().HaveCount(6);
    }
}

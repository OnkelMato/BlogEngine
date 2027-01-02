using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.MCP;
using OnkelMato.BlogEngine.REST;

namespace OnkelMato.BlogEngine.Core.Tests.Repository;

public sealed class PublishedTagsTests
{
    [Test]
    public async Task PublicTagEndpoints_ReturnFeedTagsWithoutLoadingPostsOrImages()
    {
        await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var blogId = Guid.NewGuid();
        var blog = new BlogDb { UniqueId = blogId, Title = "Test blog" };
        var first = CreatePost(blog, "First", ShowStateDb.BlogAndFooter, 0, "Zebra", "DotNet");
        first.HeaderImage = new PostImageDb
        {
            Blog = blog, UniqueId = Guid.NewGuid(), Name = "Header", ContentType = "image/png", Image = [1, 2, 3]
        };
        db.Posts.AddRange(
            first,
            CreatePost(blog, "Second", ShowStateDb.Blog, 1, "dotnet", "apple"),
            CreatePost(blog, "Draft", ShowStateDb.None, 2, "draft-only"),
            CreatePost(blog, "Menu", ShowStateDb.Menu, 3, "menu-only"),
            CreatePost(new BlogDb { UniqueId = Guid.NewGuid(), Title = "Other blog" },
                "Other post", ShowStateDb.Blog, 0, "other-blog"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repositories = new BlogEngineRepositoryFactory(db);
        var options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        options.CurrentValue.Returns(new BlogConfiguration
        {
            EnableRestEndpoints = true, EnableMcpServer = true, AllowAdministration = true
        });
        var rest = new BlogRestController(repositories, options, Substitute.For<IOptionsMonitor<ImportExportConfiguration>>());

        var response = await rest.GetTags(blogId);
        response.Should().BeOfType<OkObjectResult>().Which.Value.Should()
            .BeAssignableTo<IEnumerable<string>>().Which.Should().Equal("apple", "DotNet", "Zebra");
        (await BlogEngineMcpTools.ListTags(blogId, repositories, options)).Should().Equal("apple", "DotNet", "Zebra");
        db.ChangeTracker.Entries<PostDb>().Should().BeEmpty();
        db.ChangeTracker.Entries<PostImageDb>().Should().BeEmpty();
    }

    private static PostDb CreatePost(BlogDb blog, string title, ShowStateDb state, int order, params string[] tags) =>
        new()
        {
            Blog = blog,
            UniqueId = Guid.NewGuid(),
            Title = title,
            MdPreview = "Preview",
            MdContent = "Body",
            ShowState = state,
            Order = order,
            PostTags = tags.Select(tag => new PostTagDb { Blog = blog, Title = tag }).ToList()
        };
}

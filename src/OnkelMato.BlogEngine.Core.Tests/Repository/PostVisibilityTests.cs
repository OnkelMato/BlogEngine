using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;
using OnkelMato.BlogEngine.MCP;
using OnkelMato.BlogEngine.REST;
using OnkelMato.BlogEngine.Web.Pages;

namespace OnkelMato.BlogEngine.Core.Tests.Repository;

public sealed class PostVisibilityTests
{
    [TestCase(ShowState.None, false, false)]
    [TestCase(ShowState.Blog, true, true)]
    [TestCase(ShowState.Menu, false, true)]
    [TestCase(ShowState.Footer, false, true)]
    [TestCase(ShowState.BlogAndMenu, true, true)]
    [TestCase(ShowState.BlogAndFooter, true, true)]
    [TestCase(ShowState.LinkAndMenu, false, true)]
    [TestCase(ShowState.LinkAndFooter, false, true)]
    public async Task PublicReads_ApplyFeedAndWebsiteRules(ShowState state, bool inFeed, bool onWebsite)
    {
        await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var blogId = Guid.NewGuid();
        var postId = Guid.NewGuid();
        db.Posts.Add(new PostDb
        {
            Blog = new BlogDb { UniqueId = blogId, Title = "Test blog" },
            UniqueId = postId,
            Title = "Post",
            MdPreview = "Preview",
            ShowState = state.FromModel()
        });
        await db.SaveChangesAsync();

        var repositories = new BlogEngineRepositoryFactory(db);
        var reader = repositories.Read(blogId);
        var configuration = new BlogConfiguration { EnableMcpServer = true, EnableRestEndpoints = true };
        var options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        options.CurrentValue.Returns(configuration);
        var rest = new BlogRestController(repositories, options, Substitute.For<IOptionsMonitor<ImportExportConfiguration>>());
        var web = new PostsModel(reader, options, Substitute.For<IMarkdownHtmlRenderer>()) { Id = postId };

        reader.PostsOnBlogCount().Should().Be(inFeed ? 1 : 0);
        var restResponse = await rest.GetPost(blogId, postId);
        var webResponse = await web.OnGetAsync();
        if (inFeed)
        {
            restResponse.Should().BeOfType<OkObjectResult>();
            (await BlogEngineMcpTools.GetPost(blogId, postId, repositories, options)).UniqueId.Should().Be(postId);
            (await BlogEngineMcpResources.GetPost(blogId, postId, repositories, options)).Text.Should().Contain(postId.ToString());
        }
        else
        {
            restResponse.Should().BeOfType<NotFoundResult>();
            await FluentActions.Awaiting(() => BlogEngineMcpTools.GetPost(blogId, postId, repositories, options))
                .Should().ThrowAsync<McpException>();
            await FluentActions.Awaiting(() => BlogEngineMcpResources.GetPost(blogId, postId, repositories, options))
                .Should().ThrowAsync<McpException>();
        }

        if (onWebsite)
            webResponse.Should().BeOfType<PageResult>();
        else
            webResponse.Should().BeOfType<NotFoundObjectResult>();
    }
}

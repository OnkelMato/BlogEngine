using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;
using OnkelMato.BlogEngine.Pages.PostAdmin;

namespace OnkelMato.BlogEngine.Core.Tests.Repository;

public sealed class PostWriterTests
{
    [Test]
    public async Task EditPage_ShowsTitleConflictAndKeepsOriginalPost()
    {
        await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var blogId = Guid.NewGuid();
        db.Blogs.Add(new BlogDb { UniqueId = blogId, Title = "Test blog" });
        await db.SaveChangesAsync();

        var repositories = new BlogEngineRepositoryFactory(db);
        var writer = new PostWriter(repositories);
        var input = new PostWriteInput("Original", "Preview", null, ShowState.Blog, DateTime.Today, 0, null,
            ["Markdown", "markdown"]);
        var created = await writer.CreateAsync(blogId, input);
        created.Status.Should().Be(PostWriteStatus.Saved);
        var original = created.Post!;
        original.PostTags.Should().Equal("Markdown");
        await writer.CreateAsync(blogId, input with { Title = "Existing title" });

        var options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        options.CurrentValue.Returns(new BlogConfiguration { AllowAdministration = true });
        var page = new EditModel(repositories.Read(blogId), writer, new StaticBlogIdProvider(blogId),
            options, Substitute.For<IMarkdownHtmlRenderer>())
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
            Post = new PostModel { UniqueId = original.UniqueId, Title = "Existing title", MdPreview = "Changed" }
        };

        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState[string.Empty]!.Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("already exists");

        db.ChangeTracker.Clear();
        var persisted = await repositories.Read(blogId).PostAsync(original.UniqueId);
        persisted.Should().BeEquivalentTo(new { Title = "Original", MdPreview = "Preview" });
    }
}

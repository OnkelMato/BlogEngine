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
using OnkelMato.BlogEngine.REST;

namespace OnkelMato.BlogEngine.REST.Tests;

[TestFixture]
public sealed class BlogRestControllerTests
{
    [Test]
    public void GetPosts_ReturnsNotFoundWhenRestIsDisabled()
    {
        var repositories = Substitute.For<IBlogEngineRepositoryFactory>();
        var blogOptions = OptionsMonitor(new BlogConfiguration { EnableRestEndpoints = false });
        var controller = new BlogRestController(repositories, blogOptions, OptionsMonitor(new ImportExportConfiguration()));

        var result = controller.GetPosts(Guid.NewGuid());

        result.Should().BeOfType<NotFoundResult>();
        repositories.DidNotReceiveWithAnyArgs().Read(default);
    }

    [Test]
    public void GetPosts_RejectsInvalidPageNumber()
    {
        var blogId = Guid.NewGuid();
        using var context = new SqliteBlogEngineContext("Data Source=:memory:");
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.Blogs.Add(new BlogDb
        {
            UniqueId = blogId,
            Title = "Test blog",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        context.SaveChanges();

        var controller = new BlogRestController(
            new BlogEngineRepositoryFactory(context),
            OptionsMonitor(new BlogConfiguration { EnableRestEndpoints = true }),
            OptionsMonitor(new ImportExportConfiguration()));

        var result = controller.GetPosts(blogId, page: 0);

        result.Should().BeOfType<BadRequestObjectResult>()
            .Which.Value.Should().Be("page must be positive and pageSize must be between 1 and 100.");
    }

    private static IOptionsMonitor<T> OptionsMonitor<T>(T value) where T : class
    {
        var monitor = Substitute.For<IOptionsMonitor<T>>();
        monitor.CurrentValue.Returns(value);
        return monitor;
    }
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Repository;

namespace OnkelMato.BlogEngine.REST;

[ApiController]
[Route("api/blogs")]
public sealed class BlogListController : ControllerBase
{
    private readonly BlogEngineMgmtRepository _repository;
    private readonly IOptionsMonitor<BlogConfiguration> _blogConfiguration;

    public BlogListController(
        BlogEngineMgmtRepository repository,
        IOptionsMonitor<BlogConfiguration> blogConfiguration)
    {
        _repository = repository;
        _blogConfiguration = blogConfiguration;
    }

    /// <summary>Lists blog IDs and public metadata for all blogs.</summary>
    /// <remarks>Returns 404 when REST endpoints are disabled.</remarks>
    /// <response code="200">Returns blog IDs, titles, descriptions, and timestamps.</response>
    /// <response code="404">REST endpoints are disabled.</response>
    [HttpGet]
    public IActionResult GetBlogs()
    {
        if (!_blogConfiguration.CurrentValue.EnableRestEndpoints)
            return NotFound();

        var blogs = _repository.GetAllBlogs()
            .Select(blog => new BlogSummary(
                blog.UniqueId,
                blog.Title,
                blog.Description,
                blog.CreatedAt,
                blog.UpdatedAt));

        return Ok(blogs);
    }

    /// <summary>Public metadata for a blog.</summary>
    public sealed record BlogSummary(Guid UniqueId, string Title, string? Description, DateTime CreatedAt, DateTime UpdatedAt);
}

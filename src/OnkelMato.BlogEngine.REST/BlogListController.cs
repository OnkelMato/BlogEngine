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

    public sealed record BlogSummary(Guid UniqueId, string Title, string? Description, DateTime CreatedAt, DateTime UpdatedAt);
}

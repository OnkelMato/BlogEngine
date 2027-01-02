using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Web.Pages;

public class PostsModel(
    BlogEngineReadRepository readRepository,
    IOptionsMonitor<BlogConfiguration> postsConfiguration,
    IMarkdownHtmlRenderer markdownHtmlRenderer) : PageModel
{
    public class PostModel
    {
        public Guid UniqueId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string HtmlContent { get; set; } = string.Empty;
        public string HtmlPreview { get; set; } = string.Empty;
        [DataType(DataType.Date)]
        [DisplayFormat(DataFormatString = "{0:dd MMM yyyy}")]
        public DateTime UpdatedAt { get; set; }

        public Guid? HeaderImage { get; set; }

        public DateTime PublishedAt { get; set; }
    }

    private readonly BlogEngineReadRepository _readRepository = readRepository ?? throw new ArgumentNullException(nameof(readRepository));
    private readonly IOptionsMonitor<BlogConfiguration> _postsConfiguration = postsConfiguration ?? throw new ArgumentNullException(nameof(postsConfiguration));
    private readonly IMarkdownHtmlRenderer _markdownHtmlRenderer = markdownHtmlRenderer ?? throw new ArgumentNullException(nameof(markdownHtmlRenderer));

    public bool AllowBlogAdministration => _postsConfiguration.CurrentValue.AllowAdministration;
    public PostModel Post { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public Guid Id { get; set; } = Guid.Empty;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken = default)
    {
        var dbPost = await _readRepository.PostAsync(Id, cancellationToken);
        if (dbPost == null)
        {
            TempData["StatusMessage"] = "Post does not exist. Sending you back to index page.";
            return RedirectToPage(nameof(Index));
        }

        if (!dbPost.ShowState.CanReadOnWebsite(AllowBlogAdministration))
            return NotFound($"Post {Id} is in draft mode.");

        Post = new PostModel()
        {
            Title = dbPost.Title,
            UniqueId = dbPost.UniqueId,
            UpdatedAt = dbPost.UpdatedAt,
            PublishedAt = dbPost.PublishedAt,
            HeaderImage = dbPost.HeaderImage?.UniqueId,
            HtmlPreview = _markdownHtmlRenderer.RenderToHtml(dbPost.MdPreview),
            HtmlContent = _markdownHtmlRenderer.RenderToHtml(dbPost.MdContent ?? string.Empty)
        };

        return Page();
    }
}

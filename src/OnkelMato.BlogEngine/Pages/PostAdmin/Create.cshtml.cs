using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Pages.PostAdmin;

public class CreateModel : PageModel
{
    private readonly BlogEngineReadRepository _readRepository;
    private readonly PostWriter _postWriter;
    private readonly IBlogIdProvider _blogId;
    private readonly IOptionsMonitor<BlogConfiguration> _postsConfiguration;
    private readonly IMarkdownHtmlRenderer _markdownHtmlRenderer;

    public CreateModel(
        BlogEngineReadRepository readRepository,
        PostWriter postWriter,
        IBlogIdProvider blogId,
        IOptionsMonitor<BlogConfiguration> blogConfiguration,
        IMarkdownHtmlRenderer markdownHtmlRenderer)
    {
        _readRepository = readRepository ?? throw new ArgumentNullException(nameof(readRepository));
        _postWriter = postWriter;
        _blogId = blogId;
        _postsConfiguration = blogConfiguration ?? throw new ArgumentNullException(nameof(blogConfiguration));
        _markdownHtmlRenderer = markdownHtmlRenderer ?? throw new ArgumentNullException(nameof(markdownHtmlRenderer));

        Post = new PostModel();
    }

    public async Task<IActionResult> OnGetAsync()
    {
        // make sure it cannot be accessed if new posts are not allowed
        if (!_postsConfiguration.CurrentValue.AllowAdministration)
            return RedirectToPage("/Index");

        return await EditorPageAsync();
    }

    [BindProperty]
    public PostModel Post { get; set; } = null!;

    public IReadOnlyList<PostImageOption> ImageOptions { get; private set; } = [];

    public IActionResult OnPostMarkdownPreview([FromBody] MarkdownPreviewRequest request)
    {
        if (!_postsConfiguration.CurrentValue.AllowAdministration)
            return Forbid();

        return Content(_markdownHtmlRenderer.RenderToHtml(request.Markdown ?? string.Empty), "text/html; charset=utf-8");
    }

    // For more information, see https://aka.ms/RazorPagesCRUD.
    public async Task<IActionResult> OnPostAsync()
    {
        // make sure it cannot be accessed if new posts are not allowed
        if (!_postsConfiguration.CurrentValue.AllowAdministration)
            return RedirectToPage("/Index");

        if (!ModelState.IsValid)
            return await EditorPageAsync();

        var result = await _postWriter.CreateAsync(_blogId.Id, Post.ToWriteInput(), HttpContext.RequestAborted);
        if (result.Status != PostWriteStatus.Saved)
        {
            var field = result.Status == PostWriteStatus.InvalidHeaderImage ? "Post.HeaderImage" : string.Empty;
            ModelState.AddModelError(field, result.Message!);
            return await EditorPageAsync();
        }

        return RedirectToPage("./Index");
    }

    private async Task<PageResult> EditorPageAsync()
    {
        ImageOptions = await _readRepository.GetImageOptionsAsync(HttpContext.RequestAborted);
        return Page();
    }
}

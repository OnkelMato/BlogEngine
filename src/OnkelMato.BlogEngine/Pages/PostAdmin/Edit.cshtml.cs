using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Pages.PostAdmin;

public class EditModel(
    BlogEngineReadRepository readRepository,
    PostWriter postWriter,
    IBlogIdProvider blogId,
    IOptionsMonitor<BlogConfiguration> postsConfiguration,
    IMarkdownHtmlRenderer markdownHtmlRenderer)
    : PageModel
{
    private readonly BlogEngineReadRepository _readRepository = readRepository ?? throw new ArgumentNullException(nameof(readRepository));
    private readonly IOptionsMonitor<BlogConfiguration> _postsConfiguration = postsConfiguration ?? throw new ArgumentNullException(nameof(postsConfiguration));
    private readonly IMarkdownHtmlRenderer _markdownHtmlRenderer = markdownHtmlRenderer ?? throw new ArgumentNullException(nameof(markdownHtmlRenderer));

    [BindProperty]
    public PostModel Post { get; set; } = null!;

    public IReadOnlyList<PostImageOption> ImageOptions { get; private set; } = [];

    [BindProperty(Name = "redirect_uri", SupportsGet = true)]
    public string? RedirectUri { get; set; }

    public IActionResult OnPostMarkdownPreview([FromBody] MarkdownPreviewRequest request)
    {
        if (!_postsConfiguration.CurrentValue.AllowAdministration)
            return Forbid();

        return Content(_markdownHtmlRenderer.RenderToHtml(request.Markdown ?? string.Empty), "text/html; charset=utf-8");
    }

    public async Task<IActionResult> OnGetAsync(Guid? id)
    {
        if (!_postsConfiguration.CurrentValue.AllowAdministration)
            return RedirectToPage(RedirectUri ?? "/");

        if (id == null)
        {
            return NotFound();
        }

        var post = await _readRepository.PostAsync(id.Value, HttpContext.RequestAborted);
        if (post == null)
        {
            return NotFound();
        }

        Post = post.ToModel();
        Post.UpdatedAt = DateTime.Now;
        return await EditorPageAsync();
    }

    // To protect from overposting attacks, enable the specific properties you want to bind to.
    // For more information, see https://aka.ms/RazorPagesCRUD.
    public async Task<IActionResult> OnPostAsync()
    {
        if (!_postsConfiguration.CurrentValue.AllowAdministration)
            return StatusCode(StatusCodes.Status403Forbidden);

        if (!ModelState.IsValid)
        {
            return await EditorPageAsync();
        }

        var result = await postWriter.UpdateAsync(blogId.Id, Post.UniqueId, Post.ToWriteInput(), HttpContext.RequestAborted);
        if (result.Status == PostWriteStatus.NotFound)
            return NotFound();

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

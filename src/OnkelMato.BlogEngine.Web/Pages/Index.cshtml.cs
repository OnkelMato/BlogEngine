using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using MarkdownProcessor = Markdig.Markdown;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Web.Pages;

public class IndexModel(
    BlogEngineReadRepository repository, 
    ILinkFactory linkFactory,
    IMarkdownPipelineFactory markdownPipelineFactory,
    IOptionsMonitor<BlogConfiguration> postsConfiguration)
    : PageModel
{

    public class PostModel
    {
        public Guid UniqueId { get; set; }
        [DataType(DataType.Date)]
        [DisplayFormat(DataFormatString = "{0:dd MMM yyyy}")]
        public DateTime UpdatedAt { get; set; }
        public string Title { get; set; } = string.Empty;
        public string TitleSEO { get; set; } = string.Empty;
        public string HtmlPreview { get; set; } = string.Empty;
        public bool HasContent { get; set; }
        public Guid? HeaderImage { get; set; }

        public DateTime PublishedAt { get; set; }
        public IEnumerable<string> Tags { get; set; } = [];
    }

    private readonly BlogEngineReadRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly IOptionsMonitor<BlogConfiguration> _postsConfiguration = postsConfiguration ?? throw new ArgumentNullException(nameof(postsConfiguration));
    private readonly IMarkdownPipelineFactory _markdownPipelineFactory = markdownPipelineFactory ?? throw new ArgumentNullException(nameof(markdownPipelineFactory));

    public IList<PostModel> Posts { get; set; } = [];

    public bool AllowBlogAdministration => _postsConfiguration.CurrentValue.AllowAdministration;

    [BindProperty(SupportsGet = true)]
    public int CurrentPage { get; set; } = 1;

    [BindProperty(SupportsGet = true)]
    public string? Tag { get; set; }

    public int NumOfPages { get; set; }

    public IActionResult OnGet()
    {
        // load blog data
        var blog = _repository.Blog()!;

        Title = blog.Title;

        Description = blog.Description;

        // load posts
        var numOfPosts = _repository.PostsOnBlogCount();
        // cf: https://stackoverflow.com/questions/4846493/how-to-always-round-up-to-the-next-integer
        NumOfPages = (numOfPosts + (_postsConfiguration.CurrentValue.PostsPerPage - 1)) / _postsConfiguration.CurrentValue.PostsPerPage;

        Posts = _repository.PostsOnBlog(CurrentPage, _postsConfiguration.CurrentValue.PostsPerPage, Tag)
            .Select(x => new PostModel()
            {
                Title = x.Title,
                TitleSEO = linkFactory.GetSEOTitle(x.Title),
                UniqueId = x.UniqueId,
                UpdatedAt = x.UpdatedAt,
                PublishedAt = x.PublishedAt,
                HasContent = x.MdContent != null,
                HeaderImage = x.HeaderImage?.UniqueId,
                HtmlPreview = MarkdownProcessor.ToHtml(x.MdPreview, _markdownPipelineFactory.CreatePipeline()),
                Tags = x.PostTags.ToArray()

            }).ToList();

        return Page();
    }

    public string Title { get; set; } = "";
    public string? Description { get; set; } = "";
}

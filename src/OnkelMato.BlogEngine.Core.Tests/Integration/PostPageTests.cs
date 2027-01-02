using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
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
using OnkelMato.BlogEngine.Web.Pages;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class PostPageTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineReadRepository _read = null!;
    private BlogEngineEditRepository _edit = null!;
    private IOptionsMonitor<BlogConfiguration> _monitor = null!;
    private BlogConfiguration _settings = null!;
    private IMarkdownHtmlRenderer _renderer = null!;
    private ILinkFactory _links = null!;
    private IBlogIdProvider _provider = null!;
    private PostWriter _writer = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        var id = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = id, Title = "Blog", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
        _provider = new StaticBlogIdProvider(id);
        _read = new BlogEngineReadRepository(_db, _provider);
        _edit = new BlogEngineEditRepository(_db, _provider);
        _writer = new PostWriter(new BlogEngineRepositoryFactory(_db));
        _settings = new BlogConfiguration { AllowAdministration = true, PostsPerPage = 1 };
        _monitor = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        _monitor.CurrentValue.Returns(_settings);
        _renderer = Substitute.For<IMarkdownHtmlRenderer>();
        _renderer.RenderToHtml(Arg.Any<string>()).Returns(c => "<p>" + c.Arg<string>() + "</p>");
        _links = Substitute.For<ILinkFactory>();
        _links.GetSEOTitle(Arg.Any<string>()).Returns(c => c.Arg<string>().ToLowerInvariant());
    }

    [TearDown]
    public void TearDown() => _db.Dispose();
    private static TempDataDictionary TempData() => new(new DefaultHttpContext(), Substitute.For<ITempDataProvider>());
    private static PageContext PageContext() => new() { HttpContext = new DefaultHttpContext() };

    [Test]
    public async Task Index_PaginatesPublishedPostsAndRendersPreview()
    {
        await _edit.AddPost(new Post { Title = "First", MdPreview = "preview", MdContent = "body", ShowState = ShowState.Blog, PublishedAt = DateTime.UtcNow, Order = 1, PostTags = ["tag"] });
        await _edit.AddPost(new Post { Title = "Second", MdPreview = "second", ShowState = ShowState.Blog, PublishedAt = DateTime.UtcNow, Order = 2 });
        var page = new OnkelMato.BlogEngine.Web.Pages.IndexModel(_read, _links, _renderer, _monitor);
        page.OnGet().Should().BeOfType<PageResult>();
        page.NumOfPages.Should().Be(2);
        page.Posts.Should().ContainSingle().Which.HtmlPreview.Should().Be("<p>preview</p>");
        page.CurrentPage = 2;
        page.OnGet();
        page.Posts.Should().ContainSingle().Which.Title.Should().Be("Second");
    }

    [Test]
    public async Task PostDetail_HidesDraftUnlessAdministrationIsEnabled()
    {
        var post = new Post { Title = "Draft", MdPreview = "preview", MdContent = "body", ShowState = ShowState.None, PublishedAt = DateTime.UtcNow };
        await _edit.AddPost(post);
        var page = new PostsModel(_read, _monitor, _renderer) { Id = post.UniqueId, TempData = TempData(), PageContext = PageContext() };
        _settings.AllowAdministration = false;
        (await page.OnGetAsync()).Should().BeOfType<NotFoundObjectResult>();
        _settings.AllowAdministration = true;
        (await page.OnGetAsync()).Should().BeOfType<PageResult>();
        page.Post.HtmlContent.Should().Be("<p>body</p>");
        page.Id = Guid.NewGuid();
        (await page.OnGetAsync()).Should().BeOfType<RedirectToPageResult>();
    }

    [Test]
    public async Task CreatePage_RequiresAdministrationAndValidModel()
    {
        var page = new CreateModel(_read, _writer, _provider, _monitor, _renderer) { PageContext = PageContext() };
        _settings.AllowAdministration = false;
        (await page.OnGetAsync()).Should().BeOfType<RedirectToPageResult>();
        (await page.OnPostAsync()).Should().BeOfType<RedirectToPageResult>();
        page.OnPostMarkdownPreview(new MarkdownPreviewRequest(null)).Should().BeOfType<ForbidResult>();
        _settings.AllowAdministration = true;
        (await page.OnGetAsync()).Should().BeOfType<PageResult>();
        page.ModelState.AddModelError("Post.Title", "Required");
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState.Clear();
        page.Post.Title = "New";
        page.Post.MdPreview = "Preview";
        page.Post.Tags = "one, two";
        (await page.OnPostAsync()).Should().BeOfType<RedirectToPageResult>();
        (await _read.GetAllPosts()).Should().ContainSingle().Which.PostTags.Should().BeEquivalentTo("one", "two");
    }

    [Test]
    public async Task EditPage_RejectsMissingPostAndUnknownHeaderImage()
    {
        var page = new EditModel(_read, _writer, _provider, _monitor, _renderer) { TempData = TempData(), PageContext = PageContext() };
        (await page.OnGetAsync(null)).Should().BeOfType<NotFoundResult>();
        (await page.OnGetAsync(Guid.NewGuid())).Should().BeOfType<NotFoundResult>();
        var post = new Post { Title = "Post", MdPreview = "text", PublishedAt = DateTime.UtcNow };
        await _edit.AddPost(post);
        (await page.OnGetAsync(post.UniqueId)).Should().BeOfType<PageResult>();
        page.Post.HeaderImage = Guid.NewGuid();
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState["Post.HeaderImage"]!.Errors.Should().ContainSingle();
    }

    [Test]
    public async Task EditPage_DoesNotAllowPostingWhenAdministrationIsDisabled()
    {
        var post = new Post { Title = "Original", MdPreview = "preview", PublishedAt = DateTime.UtcNow };
        await _edit.AddPost(post);
        var page = new EditModel(_read, _writer, _provider, _monitor, _renderer) { TempData = TempData(), PageContext = PageContext() };
        await page.OnGetAsync(post.UniqueId);
        page.Post.Title = "Unauthorized";
        _settings.AllowAdministration = false;
        (await page.OnPostAsync()).Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _db.ChangeTracker.Clear();
        (await _read.PostAsync(post.UniqueId))!.Title.Should().Be("Original");
    }
}

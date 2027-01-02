using System.ServiceModel.Syndication;
using System.Text;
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
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;
using OnkelMato.BlogEngine.Pages;
using OnkelMato.BlogEngine.Web.ViewComponents;
using BlogPages = OnkelMato.BlogEngine.Pages.BlogAdmin;
using PostPages = OnkelMato.BlogEngine.Pages.PostAdmin;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class AdminPageTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineMgmtRepository _management = null!;
    private BlogEngineReadRepository _read = null!;
    private BlogEngineEditRepository _edit = null!;
    private IOptionsMonitor<BlogConfiguration> _monitor = null!;
    private IOptionsMonitor<ImportExportConfiguration> _importOptions = null!;
    private BlogConfiguration _settings = null!;
    private ImportExportConfiguration _imports = null!;
    private StaticBlogIdProvider _id = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        await _db.Database.OpenConnectionAsync();
        await _db.Database.EnsureCreatedAsync();
        _id = new StaticBlogIdProvider(Guid.NewGuid());
        _management = new BlogEngineMgmtRepository(_db, _id);
        await _management.CreateBlog(_id.Id);
        _read = new BlogEngineReadRepository(_db, _id);
        _edit = new BlogEngineEditRepository(_db, _id);
        _settings = new BlogConfiguration { AllowAdministration = true, BlogUniqueId = _id.Id };
        _monitor = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        _monitor.CurrentValue.Returns(_settings);
        _imports = new ImportExportConfiguration { EnableJsonExport = false, EnableJwtExport = false };
        _importOptions = Substitute.For<IOptionsMonitor<ImportExportConfiguration>>();
        _importOptions.CurrentValue.Returns(_imports);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();
    private static TempDataDictionary TempData() => new(new DefaultHttpContext(), Substitute.For<ITempDataProvider>());
    private static PageContext PageContext() => new() { HttpContext = new DefaultHttpContext() };

    [Test]
    public async Task BlogEditing_RequiresAdministrationAndPersistsChanges()
    {
        var page = new BlogPages.EditModel(_edit, _management, _monitor);
        (await page.OnGetAsync()).Should().BeOfType<PageResult>();
        page.Blog.UniqueId.Should().Be(_id.Id);
        page.Blog.Title = "Changed";
        _settings.AllowAdministration = false;
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        _read.Blog()!.Title.Should().NotBe("Changed");
        _settings.AllowAdministration = true;
        page.ModelState.AddModelError("Blog.Title", "invalid");
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState.Clear();
        (await page.OnPostAsync()).Should().BeOfType<RedirectToPageResult>();
        _db.ChangeTracker.Clear();
        _read.Blog()!.Title.Should().Be("Changed");
    }

    [Test]
    public async Task BlogDeletion_RequiresConfigurationAndListRequiresSync()
    {
        var list = new BlogPages.ListModel(_management, _importOptions);
        list.OnGet().Should().BeOfType<UnauthorizedResult>();
        _imports.EnableBlogImportSync = true;
        list.OnGet().Should().BeOfType<JsonResult>();
        var page = new BlogPages.DeleteModel(_id, _monitor, _management) { BlogId = _id.Id, TempData = TempData() };
        (await page.OnGet()).Should().BeOfType<RedirectResult>();
        _management.HasBlog(_id.Id).Should().BeTrue();
        _settings.AllowBlogDeletion = true;
        await page.OnGet();
        _management.HasBlog(_id.Id).Should().BeFalse();
    }

    [Test]
    public async Task PostIndexAndDelete_HandleVisibilityAndMissingIds()
    {
        var links = Substitute.For<ILinkFactory>();
        links.CreatePostLink(Arg.Any<Post>()).Returns("https://example.test/post");
        var index = new PostPages.IndexModel(_read, _monitor, links, _importOptions) { PageContext = PageContext() };
        (await index.OnGetAsync(null)).Should().BeOfType<PageResult>();
        index.Posts.Should().HaveCount(6);
        _settings.AllowAdministration = false;
        (await index.OnGetAsync(null)).Should().BeOfType<RedirectToPageResult>();
        var delete = new PostPages.DeleteModel(_read, _edit, _monitor) { PageContext = PageContext() };
        (await delete.OnGetAsync(null)).Should().BeOfType<RedirectToPageResult>();
        _settings.AllowAdministration = true;
        (await delete.OnGetAsync(null)).Should().BeOfType<NotFoundResult>();
        (await delete.OnGetAsync(Guid.NewGuid())).Should().BeOfType<NotFoundResult>();
        var post = (await _read.GetAllPosts()).First();
        (await delete.OnGetAsync(post.UniqueId)).Should().BeOfType<PageResult>();
        (await delete.OnPostAsync(post.UniqueId)).Should().BeOfType<RedirectToPageResult>();
        (await _read.PostAsync(post.UniqueId)).Should().BeNull();
    }

    [Test]
    public void FooterAndMenuComponents_ExposeLinksAndTitles()
    {
        var footer = new BlogFooterViewComponent(_read, _monitor);
        footer.Invoke(0, false).Should().BeAssignableTo<IViewComponentResult>();
        footer.MenuPosts.Should().HaveCount(5);
        footer.MenuPosts.Should().Contain(x => x.Url == "/Admin");
        var menu = new BlogMenuViewComponent(_read, _monitor);
        menu.Invoke(0, false).Should().BeAssignableTo<IViewComponentResult>();
        menu.MenuPosts.Should().ContainSingle().Which.Title.Should().Be("Tags");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RssPage_UsesConfiguredFeedAndProducesXml(bool enabled)
    {
        _settings.EnableRssFeed = enabled;
        var provider = Substitute.For<IBlogEngineRssProvider>();
        var feed = new SyndicationFeed("Title", "Description", new Uri("https://example.test/"));
        provider.RetrieveSyndicationFeed().Returns(Task.FromResult(feed));
        provider.RetrieveEmptyFeed().Returns(Task.FromResult(feed));
        var file = (await new RssModel(provider, _monitor).OnGet()).Should().BeOfType<FileContentResult>().Subject;
        file.ContentType.Should().Contain("application/rss+xml");
        Encoding.UTF8.GetString(file.FileContents).Should().Contain("<title>Title</title>");
        if (enabled) await provider.Received(1).RetrieveSyndicationFeed();
        else await provider.Received(1).RetrieveEmptyFeed();
    }
}

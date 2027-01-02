using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
using OnkelMato.BlogEngine.REST;
using static OnkelMato.BlogEngine.REST.BlogRestController;

namespace OnkelMato.BlogEngine.REST.Tests;

[TestFixture]
public sealed class BlogRestIntegrationTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogRestController _controller = null!;
    private BlogConfiguration _settings = null!;
    private ImportExportConfiguration _imports = null!;
    private PostWriter _postWriter = null!;
    private Guid _blog;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        _blog = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = _blog, Title = "Test", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
        _settings = new BlogConfiguration { EnableRestEndpoints = true, AllowAdministration = true };
        _imports = new ImportExportConfiguration { EnableJsonStringImport = false };
        var options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        options.CurrentValue.Returns(_settings);
        var imports = Substitute.For<IOptionsMonitor<ImportExportConfiguration>>();
        imports.CurrentValue.Returns(_imports);
        var repositories = new BlogEngineRepositoryFactory(_db);
        _postWriter = new PostWriter(repositories);
        _controller = new BlogRestController(repositories, options, imports);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task BlogAndPostEndpoints_EnforceAccessAndVisibility()
    {
        _controller.GetBlog(_blog).Should().BeOfType<OkObjectResult>();
        _controller.GetBlog(Guid.Empty).Should().BeOfType<NotFoundResult>();
        (await _controller.UpdateBlog(_blog, new BlogUpdateRequest { Title = "Updated", Description = "text" })).Should().BeOfType<OkObjectResult>();
        _settings.AllowAdministration = false;
        (await _controller.CreatePost(_blog, new PostWriteRequest(), _postWriter)).Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(403);
        _settings.AllowAdministration = true;
        var created = (await _controller.CreatePost(_blog, new PostWriteRequest { Title = "Draft", MdPreview = "Preview", ShowState = ShowState.None }, _postWriter)).Should().BeOfType<CreatedAtActionResult>().Subject;
        var draft = created.Value.Should().BeOfType<PostResponse>().Subject;
        (await _controller.GetPost(_blog, draft.UniqueId)).Should().BeOfType<NotFoundResult>();
        (await _controller.GetAdminPost(_blog, draft.UniqueId)).Should().BeOfType<OkObjectResult>();
        (await _controller.UpdatePost(_blog, draft.UniqueId, new PostWriteRequest { Title = "Published", MdPreview = "preview", ShowState = ShowState.Blog, PostTags = ["Tag", "tag"] }, _postWriter)).Should().BeOfType<OkObjectResult>();
        (await _controller.GetPost(_blog, draft.UniqueId)).Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<PostResponse>().Which.PostTags.Should().ContainSingle();
        (await _controller.DeletePost(_blog, draft.UniqueId)).Should().BeOfType<NoContentResult>();
        (await _controller.DeletePost(_blog, draft.UniqueId)).Should().BeOfType<NotFoundResult>();
    }

    [Test]
    public async Task PostEndpoints_RejectInvalidStateAndForeignImage()
    {
        var request = new PostWriteRequest { Title = "Test", MdPreview = "text", ShowState = (ShowState)999 };
        (await _controller.CreatePost(_blog, request, _postWriter)).Should().BeOfType<BadRequestObjectResult>();
        request.ShowState = ShowState.Blog;
        request.HeaderImageId = Guid.NewGuid();
        (await _controller.CreatePost(_blog, request, _postWriter)).Should().BeOfType<BadRequestObjectResult>();
        request.HeaderImageId = null;
        (await _controller.UpdatePost(_blog, Guid.NewGuid(), request, _postWriter)).Should().BeOfType<NotFoundResult>();
    }

    [Test]
    public async Task ImageEndpoints_HideUnpublishedImagesAndHonorUpdates()
    {
        (await _controller.CreateImage(_blog, new ImageCreateRequest { Name = "missing", IsPublished = false })).Should().BeOfType<BadRequestObjectResult>();
        using var stream = new MemoryStream([1, 2, 3]);
        var file = new FormFile(stream, 0, stream.Length, "File", "cover.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        var created = (await _controller.CreateImage(_blog, new ImageCreateRequest { Name = "cover.png", File = file, IsPublished = false })).Should().BeOfType<CreatedAtActionResult>().Subject;
        var id = created.Value.Should().BeOfType<ImageResponse>().Subject.UniqueId;
        (await _controller.GetImage(_blog, id)).Should().BeOfType<NotFoundResult>();
        (await _controller.GetAdminImageContent(_blog, id)).Should().BeOfType<FileContentResult>().Which.FileContents.Should().Equal(1, 2, 3);
        (await _controller.UpdateImage(_blog, id, new ImageUpdateRequest { Name = "cover.png", IsPublished = true })).Should().BeOfType<OkObjectResult>();
        (await _controller.GetImage(_blog, id)).Should().BeOfType<FileContentResult>().Which.ContentType.Should().Be("image/png");
        (await _controller.DeleteImage(_blog, id)).Should().BeOfType<NoContentResult>();
        (await _controller.GetAdminImage(_blog, id)).Should().BeOfType<NotFoundResult>();
    }

    [Test]
    public async Task Import_RejectsDisabledUnsignedAndMalformedRequests()
    {
        var request = new BlogImportRequest { Document = "{" };
        (await _controller.Import(_blog, request)).Should().BeOfType<NotFoundResult>();
        _imports.EnableJsonStringImport = true;
        _imports.ValidateCertificates = true;
        (await _controller.Import(_blog, request)).Should().BeOfType<UnauthorizedObjectResult>();
        _imports.ValidateCertificates = false;
        (await _controller.Import(_blog, request)).Should().BeOfType<BadRequestObjectResult>();
        request.Document = "null";
        (await _controller.Import(_blog, request)).Should().BeOfType<BadRequestObjectResult>();
    }

    [Test]
    public async Task BlogListAndNavigation_ReturnOnlyEnabledPublicContent()
    {
        var management = new BlogEngineMgmtRepository(_db, new OnkelMato.BlogEngine.Core.Service.StaticBlogIdProvider(_blog));
        var options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        options.CurrentValue.Returns(_settings);
        var list = new BlogListController(management, options);
        list.GetBlogs().Should().BeOfType<OkObjectResult>().Which.Value.Should().BeAssignableTo<IEnumerable<BlogListController.BlogSummary>>().Which.Should().ContainSingle().Which.Title.Should().Be("Test");
        _settings.EnableRestEndpoints = false;
        list.GetBlogs().Should().BeOfType<NotFoundResult>();
        _settings.EnableRestEndpoints = true;
        await _controller.CreatePost(_blog, new PostWriteRequest { Title = "Menu", MdPreview = "x", ShowState = ShowState.BlogAndMenu, PostTags = ["Tag", "tag"] }, _postWriter);
        await _controller.CreatePost(_blog, new PostWriteRequest { Title = "Footer", MdPreview = "x", ShowState = ShowState.BlogAndFooter, PostTags = ["Other"] }, _postWriter);
        await _controller.CreatePost(_blog, new PostWriteRequest { Title = "Draft", MdPreview = "x", ShowState = ShowState.None, PostTags = ["Hidden"] }, _postWriter);
        (await _controller.GetTags(_blog)).Should().BeOfType<OkObjectResult>().Which.Value.Should().BeAssignableTo<IEnumerable<string>>().Which.Should().BeEquivalentTo("Tag", "Other");
        _controller.GetMenuPosts(_blog).Should().BeOfType<OkObjectResult>().Which.Value.Should().BeAssignableTo<IEnumerable<PostResponse>>().Which.Should().ContainSingle().Which.Title.Should().Be("Menu");
        _controller.GetFooterPosts(_blog).Should().BeOfType<OkObjectResult>().Which.Value.Should().BeAssignableTo<IEnumerable<PostResponse>>().Which.Should().ContainSingle().Which.Title.Should().Be("Footer");
        (await _controller.GetAllPosts(_blog)).Should().BeOfType<OkObjectResult>();
        (await _controller.Export(_blog)).Should().BeOfType<OkObjectResult>();
    }
}

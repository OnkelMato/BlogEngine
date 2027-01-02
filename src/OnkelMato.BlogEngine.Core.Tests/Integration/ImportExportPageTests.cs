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
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;
using OnkelMato.BlogEngine.Pages;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class ImportExportPageTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineReadRepository _read = null!;
    private BlogEngineEditRepository _edit = null!;
    private BlogEngineImportExportRepository _imports = null!;
    private BlogEngineMgmtRepository _management = null!;
    private ImportExportConfiguration _settings = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        _db.Database.OpenConnection();
        _db.Database.EnsureCreated();
        var id = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = id, Title = "Test blog", Description = "Description", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        _db.SaveChanges();
        var provider = new StaticBlogIdProvider(id);
        _read = new BlogEngineReadRepository(_db, provider);
        _edit = new BlogEngineEditRepository(_db, provider);
        _imports = new BlogEngineImportExportRepository(_db, provider);
        _management = new BlogEngineMgmtRepository(_db, provider);
        _settings = new ImportExportConfiguration { ValidateCertificates = false, BlogSyncSecret = "secret" };
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    private static TempDataDictionary TempData() => new(new DefaultHttpContext(), Substitute.For<ITempDataProvider>());
    private static PageContext PageContext() => new() { HttpContext = new DefaultHttpContext() };
    private ExportModel Export() => new(_read, Options.Create(_settings)) { TempData = TempData(), PageContext = PageContext() };
    private ImportModel Import()
    {
        var monitor = Substitute.For<IOptionsMonitor<ImportExportConfiguration>>();
        monitor.CurrentValue.Returns(_settings);
        return new ImportModel(_management, _imports, monitor) { TempData = TempData(), PageContext = PageContext() };
    }

    [Test]
    public async Task ExportPage_ShowsScopeAndExposesConfiguration()
    {
        var page = Export();
        (await page.OnGetAsync()).Should().BeOfType<PageResult>();
        page.Scope.Should().Be("Entire Blog");
        page.AllowExportJson.Should().BeTrue();
        page.ExportType = "post";
        (await page.OnGetAsync()).Should().BeOfType<PageResult>();
        page.Scope.Should().Be("All Posts");
        page.ExportType = "postimage";
        await page.OnGetAsync();
        page.Scope.Should().Be("All Post Images");
    }

    [Test]
    public async Task ExportJson_IncludesBlogPostAndReferencedImage()
    {
        var image = new PostImage { Name = "cover.png", ContentType = "image/png", Image = [1, 2] };
        await _edit.AddImage(image);
        var post = new Post { Title = "Example", MdPreview = "image?id=" + image.UniqueId, ShowState = ShowState.Blog, PublishedAt = DateTime.UtcNow };
        await _edit.AddPost(post);
        var page = Export();
        page.FormType = "json";
        var blog = (await page.OnPostAsync()).Should().BeOfType<FileContentResult>().Subject;
        Encoding.UTF8.GetString(blog.FileContents).Should().Contain("Test blog").And.Contain("Example").And.Contain("cover.png");
        page.ExportType = "post";
        page.Id = post.UniqueId;
        var single = (await page.OnPostAsync()).Should().BeOfType<FileContentResult>().Subject;
        Encoding.UTF8.GetString(single.FileContents).Should().Contain("Example").And.Contain("cover.png");
        page.ExportType = "postimage";
        page.Id = image.UniqueId;
        var imageFile = (await page.OnPostAsync()).Should().BeOfType<FileContentResult>().Subject;
        Encoding.UTF8.GetString(imageFile.FileContents).Should().Contain("cover.png");
    }

    [Test]
    public async Task Export_RejectsInvalidScopeAndChecksSyncSecret()
    {
        var page = Export();
        page.ExportType = "unknown";
        page.FormType = "json";
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.TempData["StatusMessage"].Should().Be("No valid export data found.");
        page.ExportType = "blog";
        page.FormType = "jsonSync";
        page.Secret = "wrong";
        _settings.EnableBlogExportSync = true;
        (await page.OnGetAsync()).Should().BeOfType<UnauthorizedResult>();
        page.Secret = "secret";
        (await page.OnGetAsync()).Should().BeOfType<FileContentResult>();
    }

    [Test]
    public async Task ImportJson_HandlesValidMalformedAndUnsignedDocuments()
    {
        var page = Import();
        page.FormType = "jsonText";
        page.JsonDocument = "{";
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.TempData["StatusMessage"].Should().BeOfType<string>().Which.Should().Contain("Cannot deserialize");
        _settings.ValidateCertificates = true;
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState[nameof(page.Signature)]!.Errors.Should().ContainSingle();
        _settings.ValidateCertificates = false;
        page.JsonDocument = "{\"Title\":\"Imported\",\"IsFullExport\":true}";
        (await page.OnPostAsync()).Should().BeOfType<RedirectResult>().Which.Url.Should().Be("/");
        _db.ChangeTracker.Clear();
        _read.Blog()!.Title.Should().Be("Imported");
    }

    [Test]
    public async Task Export_ReportsMissingCertificatesAndUnknownExportTypes()
    {
        var page = Export();
        page.FormType = "jwt";
        page.SelectedCertificate = -1;
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState[nameof(page.SelectedCertificate)]!.Errors.Should().ContainSingle();
        page.ModelState.Clear();
        page.FormType = "sync";
        _settings.EnableSyncToRemote = true;
        page.SelectedCertificateRemote = -1;
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState[nameof(page.SelectedCertificateRemote)]!.Errors.Should().ContainSingle();
        page.ModelState.Clear();
        _settings.JwtPrivateCertificates = ["unused"];
        page.SelectedCertificateRemote = 0;
        page.RemoteSyncUrl = null;
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.ModelState[nameof(page.RemoteSyncUrl)]!.Errors.Should().ContainSingle();
        page.FormType = "unknown";
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.TempData["StatusMessage"].Should().Be("No valid export type selected.");
    }

    [Test]
    public async Task ImportJsonFile_ImportsDocumentAndRejectsMalformedJson()
    {
        var page = Import();
        page.FormType = "jsonFile";
        using var badStream = new MemoryStream(Encoding.UTF8.GetBytes("{"));
        page.JsonDocumentFile = new FormFile(badStream, 0, badStream.Length, "file", "bad.json");
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        page.TempData["StatusMessage"].Should().BeOfType<string>().Which.Should().Contain("Cannot deserialize");
        using var goodStream = new MemoryStream(Encoding.UTF8.GetBytes("{\"Title\":\"File import\",\"IsFullExport\":true}"));
        page.JsonDocumentFile = new FormFile(goodStream, 0, goodStream.Length, "file", "good.json");
        (await page.OnPostAsync()).Should().BeOfType<RedirectResult>();
        _db.ChangeTracker.Clear();
        _read.Blog()!.Title.Should().Be("File import");
    }
}

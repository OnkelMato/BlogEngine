using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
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
using OnkelMato.BlogEngine.Pages.ImageAdmin;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class ImagePageTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineReadRepository _read = null!;
    private BlogEngineEditRepository _edit = null!;
    private BlogConfiguration _settings = null!;
    private IOptionsMonitor<BlogConfiguration> _monitor = null!;
    private PostImage _image = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = new SqliteBlogEngineContext("Data Source=:memory:");
        await _db.Database.OpenConnectionAsync();
        await _db.Database.EnsureCreatedAsync();
        var id = Guid.NewGuid();
        _db.Blogs.Add(new BlogDb { UniqueId = id, Title = "Blog", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        var provider = new StaticBlogIdProvider(id);
        _read = new BlogEngineReadRepository(_db, provider);
        _edit = new BlogEngineEditRepository(_db, provider);
        _settings = new BlogConfiguration { AllowAdministration = true };
        _monitor = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        _monitor.CurrentValue.Returns(_settings);
        _image = new PostImage { Name = "cover.png", ContentType = "image/png", Image = [1, 2] };
        await _edit.AddImage(_image);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task DetailsAndIndex_RespectAccessAndHandleMissingImages()
    {
        var details = new DetailsModel(_read, _monitor);
        (await details.OnGetAsync(null)).Should().BeOfType<NotFoundResult>();
        (await details.OnGetAsync(Guid.NewGuid())).Should().BeOfType<NotFoundResult>();
        (await details.OnGetAsync(_image.UniqueId)).Should().BeOfType<PageResult>();
        details.PostImage.Name.Should().Be("cover.png");
        var config = Substitute.For<IOptionsMonitor<ImportExportConfiguration>>();
        config.CurrentValue.Returns(new ImportExportConfiguration { EnableJsonExport = false, EnableJwtExport = false });
        var index = new IndexModel(_read, _monitor, config);
        (await index.OnGetAsync()).Should().BeOfType<PageResult>();
        index.PostImage.Should().ContainSingle();
        _settings.AllowAdministration = false;
        (await details.OnGetAsync(_image.UniqueId)).Should().BeOfType<RedirectToPageResult>();
        (await index.OnGetAsync()).Should().BeOfType<RedirectToPageResult>();
    }

    [Test]
    public async Task CreatePage_RequiresAdministrationAndAFile()
    {
        var page = new CreateModel(_edit, _monitor);
        page.OnGet().Should().BeOfType<PageResult>();
        (await page.OnPostAsync()).Should().BeOfType<PageResult>();
        _settings.AllowAdministration = false;
        page.OnGet().Should().BeOfType<RedirectToPageResult>();
        (await page.OnPostAsync()).Should().BeOfType<RedirectToPageResult>();
    }

    [Test]
    public async Task CreatePage_UploadsImageWithContentAndMetadata()
    {
        using var stream = new MemoryStream([4, 5, 6]);
        var file = new FormFile(stream, 0, stream.Length, "File", "new.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        var page = new CreateModel(_edit, _monitor);
        page.PostImage.Name = "new.png";
        page.PostImage.AltText = "Example";
        page.PostImage.IsPublished = true;
        page.PostImage.File = file;
        (await page.OnPostAsync()).Should().BeOfType<RedirectToPageResult>();
        var image = _read.GetAllImages().Should().ContainSingle(x => x.Name == "new.png").Subject;
        image.Image.Should().Equal(4, 5, 6);
        image.ContentType.Should().Be("image/png");
        image.AltText.Should().Be("Example");
        image.IsPublished.Should().BeTrue();
    }

    [Test]
    public async Task EditAndDelete_ChangeExistingImage()
    {
        var edit = new EditModel(_edit, _read, _monitor);
        (await edit.OnGetAsync(Guid.NewGuid())).Should().BeOfType<NotFoundObjectResult>();
        (await edit.OnGetAsync(_image.UniqueId)).Should().BeOfType<PageResult>();
        edit.PostImage.Name = "changed.png";
        edit.PostImage.IsPublished = true;
        (await edit.OnPostAsync()).Should().BeOfType<RedirectToPageResult>();
        (await _read.PostImageAsync(_image.UniqueId))!.Name.Should().Be("changed.png");
        var delete = new DeleteModel(_read, _edit, _monitor);
        (await delete.OnGetAsync(_image.UniqueId)).Should().BeOfType<PageResult>();
        (await delete.OnPostAsync(_image.UniqueId)).Should().BeOfType<RedirectToPageResult>();
        (await _read.PostImageAsync(_image.UniqueId)).Should().BeNull();
    }

    [Test]
    public async Task Edit_DoesNotModifyImageWhenAdministrationIsDisabled()
    {
        var edit = new EditModel(_edit, _read, _monitor);
        await edit.OnGetAsync(_image.UniqueId);
        edit.PostImage.Name = "unauthorized.png";
        _settings.AllowAdministration = false;
        await edit.OnPostAsync();
        _db.ChangeTracker.Clear();
        (await _read.PostImageAsync(_image.UniqueId))!.Name.Should().Be("cover.png");
    }

    [Test]
    public async Task Delete_DoesNotRemoveImageWhenAdministrationIsDisabled()
    {
        var delete = new DeleteModel(_read, _edit, _monitor);
        _settings.AllowAdministration = false;
        await delete.OnPostAsync(_image.UniqueId);
        (await _read.PostImageAsync(_image.UniqueId)).Should().NotBeNull();
    }
}

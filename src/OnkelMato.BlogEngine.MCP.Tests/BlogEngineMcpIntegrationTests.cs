using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;
using OnkelMato.BlogEngine.MCP;

namespace OnkelMato.BlogEngine.MCP.Tests;

[TestFixture]
public sealed class BlogEngineMcpIntegrationTests
{
    private SqliteBlogEngineContext _db = null!;
    private BlogEngineRepositoryFactory _factory = null!;
    private PostWriter _postWriter = null!;
    private IOptionsMonitor<BlogConfiguration> _options = null!;
    private BlogConfiguration _settings = null!;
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
        _factory = new BlogEngineRepositoryFactory(_db);
        _postWriter = new PostWriter(_factory);
        _settings = new BlogConfiguration { EnableMcpServer = true, AllowAdministration = true };
        _options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        _options.CurrentValue.Returns(_settings);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [TestCase(0, 20)]
    [TestCase(1, 0)]
    [TestCase(1, 101)]
    public void ListPosts_RejectsInvalidPaging(int page, int pageSize)
    {
        Action action = () => BlogEngineMcpTools.ListPosts(_factory, _options, _blog, page, pageSize);
        action.Should().Throw<McpException>().WithMessage("page must be positive and pageSize must be between 1 and 100.");
    }

    [Test]
    public void GetBlog_RejectsUnknownAndEmptyIds()
    {
        Action empty = () => BlogEngineMcpTools.GetBlog(Guid.Empty, _factory, _options);
        Action missing = () => BlogEngineMcpTools.GetBlog(Guid.NewGuid(), _factory, _options);
        empty.Should().Throw<McpException>().WithMessage("*was not found.");
        missing.Should().Throw<McpException>().WithMessage("*was not found.");
        BlogEngineMcpTools.GetBlog(_blog, _factory, _options).Title.Should().Be("Test");
    }

    [Test]
    public async Task AdminOperations_RejectWhenAdministrationDisabled()
    {
        _settings.AllowAdministration = false;
        Func<Task> action = async () => await BlogEngineMcpTools.ListAdminPosts(_blog, _factory, _options);
        await action.Should().ThrowAsync<McpException>().WithMessage("Administration is disabled.");
    }

    [TestCase("invalid!", "imageBase64 must contain valid base64 data.")]
    [TestCase("", "Image data is empty.")]
    public async Task UploadImage_RejectsInvalidOrEmptyData(string data, string message)
    {
        Func<Task> action = async () => await BlogEngineMcpTools.UploadImage(_blog, "x.png", "image/png", data, null, false, _factory, _options);
        await action.Should().ThrowAsync<McpException>().WithMessage(message);
        _factory.Read(_blog).GetAllImages().Should().BeEmpty();
    }

    [Test]
    public async Task ImageVisibility_FollowsAdministrationSetting()
    {
        var image = await BlogEngineMcpTools.UploadImage(_blog, "x.png", "image/png", "AQID", "alt", false, _factory, _options);
        BlogEngineMcpTools.ListImages(_blog, _factory, _options).Should().ContainSingle();
        _settings.AllowAdministration = false;
        BlogEngineMcpTools.ListImages(_blog, _factory, _options).Should().BeEmpty();
        Func<Task> hidden = async () => await BlogEngineMcpTools.GetImage(_blog, image.UniqueId, _factory, _options);
        await hidden.Should().ThrowAsync<McpException>().WithMessage("*was not found.");
        _settings.AllowAdministration = true;
        (await BlogEngineMcpTools.GetImage(_blog, image.UniqueId, _factory, _options)).ImageBase64.Should().Be("AQID");
        await BlogEngineMcpTools.UpdateImage(_blog, image.UniqueId, "new.png", null, true, _factory, _options);
        _settings.AllowAdministration = false;
        BlogEngineMcpTools.ListImages(_blog, _factory, _options).Should().ContainSingle().Which.Name.Should().Be("new.png");
        (await BlogEngineMcpTools.GetImage(_blog, image.UniqueId, _factory, _options)).ImageBase64.Should().Be("AQID");
    }

    [Test]
    public async Task PostVisibility_HidesDraftAndTagsUntilPublished()
    {
        var draft = await BlogEngineMcpTools.CreatePost(_blog, "Draft", "preview", null, (int)ShowState.None, null, 1, null, ["Secret"], _postWriter, _factory, _options);
        var published = await BlogEngineMcpTools.CreatePost(_blog, "Published", "preview", "body", (int)ShowState.Blog, null, 2, null, ["Tag", "tag"], _postWriter, _factory, _options);
        _settings.AllowAdministration = false;
        BlogEngineMcpTools.ListPosts(_factory, _options, _blog).Items.Should().ContainSingle().Which.Title.Should().Be("Published");
        (await BlogEngineMcpTools.ListTags(_blog, _factory, _options)).Should().Equal("Tag");
        Func<Task> hidden = async () => await BlogEngineMcpTools.GetPost(_blog, draft.UniqueId, _factory, _options);
        await hidden.Should().ThrowAsync<McpException>().WithMessage("*was not found.");
        (await BlogEngineMcpTools.GetPost(_blog, published.UniqueId, _factory, _options)).MdContent.Should().Be("body");
        _settings.AllowAdministration = true;
        (await BlogEngineMcpTools.ListAdminPosts(_blog, _factory, _options)).Should().HaveCount(2);
    }

    [Test]
    public async Task Resources_ExposeOnlyPermittedBlogContent()
    {
        var image = await BlogEngineMcpTools.UploadImage(_blog, "private.png", "image/png", "AQID", null, false, _factory, _options);
        var post = await BlogEngineMcpTools.CreatePost(_blog, "Draft", "preview", null, (int)ShowState.None, null, 1, null, null, _postWriter, _factory, _options);
        var management = new BlogEngineMgmtRepository(_db, new OnkelMato.BlogEngine.Core.Service.StaticBlogIdProvider(_blog));
        BlogEngineMcpResources.GetBlogs(management, _options).Text.Should().Contain("Test");
        BlogEngineMcpResources.GetBlog(_blog, _factory, _options).Text.Should().Contain("Test");
        (await BlogEngineMcpResources.GetPost(_blog, post.UniqueId, _factory, _options)).Text.Should().Contain("Draft");
        (await BlogEngineMcpResources.GetImage(_blog, image.UniqueId, _factory, _options)).MimeType.Should().Be("image/png");
        _settings.AllowAdministration = false;
        Func<Task> postAccess = async () => await BlogEngineMcpResources.GetPost(_blog, post.UniqueId, _factory, _options);
        Func<Task> imageAccess = async () => await BlogEngineMcpResources.GetImage(_blog, image.UniqueId, _factory, _options);
        await postAccess.Should().ThrowAsync<McpException>().WithMessage("*was not found*");
        await imageAccess.Should().ThrowAsync<McpException>().WithMessage("*was not found*");
        Action missing = () => BlogEngineMcpResources.GetBlog(Guid.Empty, _factory, _options);
        missing.Should().Throw<McpException>().WithMessage("*was not found*");
        _settings.EnableMcpServer = false;
        Action disabled = () => BlogEngineMcpResources.GetBlogs(management, _options);
        disabled.Should().Throw<McpException>().WithMessage("The MCP server is disabled.");
    }

    [Test]
    public async Task PostOperations_CreateUpdateDeleteAndValidateInputs()
    {
        Func<Task> invalid = async () => await BlogEngineMcpTools.CreatePost(_blog, "x", "preview", null, 999, null, 1, null, null, _postWriter, _factory, _options);
        await invalid.Should().ThrowAsync<McpException>().WithMessage("Invalid showState.");
        Func<Task> missingImage = async () => await BlogEngineMcpTools.CreatePost(_blog, "x", "preview", null, 1, null, 1, Guid.NewGuid(), null, _postWriter, _factory, _options);
        await missingImage.Should().ThrowAsync<McpException>().WithMessage("headerImageId does not belong to this blog.");
        var image = await BlogEngineMcpTools.UploadImage(_blog, "cover", "image/png", "AQID", null, true, _factory, _options);
        var post = await BlogEngineMcpTools.CreatePost(_blog, "First", "preview", null, 1, null, 1, image.UniqueId, ["tag"], _postWriter, _factory, _options);
        var updated = await BlogEngineMcpTools.UpdatePost(_blog, post.UniqueId, "Second", "new", "body", 3, DateTime.UtcNow, 2, null, ["new", "NEW"], _postWriter, _factory, _options);
        updated.Title.Should().Be("Second");
        updated.PostTags.Should().ContainSingle();
        updated.HeaderImageId.Should().BeNull();
        (await BlogEngineMcpTools.DeletePost(_blog, post.UniqueId, _factory, _options)).Should().Contain("deleted");
        Func<Task> missingPost = async () => await BlogEngineMcpTools.DeletePost(_blog, post.UniqueId, _factory, _options);
        await missingPost.Should().ThrowAsync<McpException>().WithMessage("*was not found.");
        (await BlogEngineMcpTools.DeleteImage(_blog, image.UniqueId, _factory, _options)).Should().Contain("deleted");
        Func<Task> missing = async () => await BlogEngineMcpTools.GetImage(_blog, image.UniqueId, _factory, _options);
        await missing.Should().ThrowAsync<McpException>().WithMessage("*was not found.");
    }

    [Test]
    public async Task ImportExport_EnforcesSettingsAndParsesInput()
    {
        var importConfig = new ImportExportConfiguration { EnableJsonExport = false, EnableJsonStringImport = false, ValidateCertificates = true };
        var monitor = Substitute.For<IOptionsMonitor<ImportExportConfiguration>>();
        monitor.CurrentValue.Returns(importConfig);
        Func<Task> disabledExport = async () => await BlogEngineMcpTools.ExportBlog(_blog, _factory, _options, monitor);
        await disabledExport.Should().ThrowAsync<McpException>().WithMessage("JSON export is disabled.");
        Func<Task> disabledImport = async () => await BlogEngineMcpTools.ImportBlog(_blog, "{}", null, _factory, _options, monitor);
        await disabledImport.Should().ThrowAsync<McpException>().WithMessage("JSON string import is disabled.");
        importConfig.EnableJsonStringImport = true;
        Func<Task> unsigned = async () => await BlogEngineMcpTools.ImportBlog(_blog, "{}", null, _factory, _options, monitor);
        await unsigned.Should().ThrowAsync<McpException>().WithMessage("Import signature is invalid.");
        importConfig.ValidateCertificates = false;
        Func<Task> invalid = async () => await BlogEngineMcpTools.ImportBlog(_blog, "{", null, _factory, _options, monitor);
        await invalid.Should().ThrowAsync<McpException>().WithMessage("Import JSON is invalid:*");
        (await BlogEngineMcpTools.ImportBlog(_blog, "{}", null, _factory, _options, monitor)).Should().Be("Blog import completed.");
        importConfig.EnableJsonExport = true;
        (await BlogEngineMcpTools.ExportBlog(_blog, _factory, _options, monitor)).Title.Should().Be("Test");
        (await BlogEngineMcpTools.UpdateBlog(_blog, "Changed", null, null, _factory, _options)).Title.Should().Be("Changed");
    }
}

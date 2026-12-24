using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Api;

[ApiController]
[Route("api/blogs/{blogId:guid}")]
public sealed class BlogRestController : ControllerBase
{
    private readonly BlogEngineContext _context;
    private readonly IOptionsMonitor<BlogConfiguration> _blogConfiguration;
    private readonly IOptionsMonitor<ImportExportConfiguration> _importExportConfiguration;

    public BlogRestController(
        BlogEngineContext context,
        IOptionsMonitor<BlogConfiguration> blogConfiguration,
        IOptionsMonitor<ImportExportConfiguration> importExportConfiguration)
    {
        _context = context;
        _blogConfiguration = blogConfiguration;
        _importExportConfiguration = importExportConfiguration;
    }

    [HttpGet]
    public IActionResult GetBlog(Guid blogId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;

        var blog = ReadRepository(blogId).Blog();
        return blog == null
            ? NotFound()
            : Ok(new BlogResponse(blog.UniqueId, blog.Title, blog.Description, blog.CSS, blog.CreatedAt, blog.UpdatedAt));
    }

    [HttpPut]
    public async Task<IActionResult> UpdateBlog(Guid blogId, [FromBody] BlogUpdateRequest request)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;

        var updated = await EditRepository(blogId).UpdateBlog(request.Title, request.Description, request.CSS);
        if (!updated) return NotFound();

        var blog = ReadRepository(blogId).Blog();
        return Ok(new BlogResponse(blog!.UniqueId, blog.Title, blog.Description, blog.CSS, blog.CreatedAt, blog.UpdatedAt));
    }

    [HttpGet("posts")]
    public IActionResult GetPosts(Guid blogId, [FromQuery] int page = 1, [FromQuery] int pageSize = 12, [FromQuery] string? tag = null)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;
        if (page < 1 || pageSize < 1 || pageSize > 100) return BadRequest("page must be positive and pageSize must be between 1 and 100.");

        var posts = ReadRepository(blogId).PostsOnBlog(page, pageSize, tag).ToArray();
        return Ok(new PostPageResponse(page, pageSize, posts.Select(ToResponse).ToArray()));
    }

    [HttpGet("posts/{postId:guid}")]
    public async Task<IActionResult> GetPost(Guid blogId, Guid postId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;

        var post = await ReadRepository(blogId).PostAsync(postId);
        return post == null || !IsPublicPost(post) ? NotFound() : Ok(ToResponse(post));
    }

    [HttpGet("posts/menu")]
    public IActionResult GetMenuPosts(Guid blogId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;
        return Ok(ReadRepository(blogId).PostsInMenu().Select(ToResponse));
    }

    [HttpGet("posts/footer")]
    public IActionResult GetFooterPosts(Guid blogId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;
        return Ok(ReadRepository(blogId).PostsInFooter().Select(ToResponse));
    }

    [HttpGet("tags")]
    public async Task<IActionResult> GetTags(Guid blogId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;

        var tags = (await ReadRepository(blogId).GetAllPosts())
            .Where(IsPublicPost)
            .SelectMany(x => x.PostTags)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
        return Ok(tags);
    }

    [HttpPost("posts")]
    public async Task<IActionResult> CreatePost(Guid blogId, [FromBody] PostWriteRequest request)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        if (!Enum.IsDefined(request.ShowState)) return BadRequest("Invalid showState.");

        var headerImage = await ResolveHeaderImage(blogId, request.HeaderImageId);
        if (request.HeaderImageId.HasValue && headerImage == null) return BadRequest("headerImageId does not belong to this blog.");

        var post = new Post
        {
            Title = request.Title,
            MdPreview = request.MdPreview,
            MdContent = request.MdContent,
            ShowState = request.ShowState,
            PublishedAt = request.PublishedAt,
            Order = request.Order,
            HeaderImage = headerImage,
            PostTags = (request.PostTags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        };
        var result = await EditRepository(blogId).AddPost(post);
        if (result.IsFailure) return Conflict(result.ErrorMessage);
        return CreatedAtAction(nameof(GetAdminPost), new { blogId, postId = post.UniqueId }, ToResponse(post));
    }

    [HttpGet("admin/posts")]
    public async Task<IActionResult> GetAllPosts(Guid blogId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        return Ok((await ReadRepository(blogId).GetAllPosts()).Select(ToResponse));
    }

    [HttpGet("admin/posts/{postId:guid}")]
    public async Task<IActionResult> GetAdminPost(Guid blogId, Guid postId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var post = await ReadRepository(blogId).PostAsync(postId);
        return post == null ? NotFound() : Ok(ToResponse(post));
    }

    [HttpPut("posts/{postId:guid}")]
    public async Task<IActionResult> UpdatePost(Guid blogId, Guid postId, [FromBody] PostWriteRequest request)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        if (!Enum.IsDefined(request.ShowState)) return BadRequest("Invalid showState.");

        var readRepository = ReadRepository(blogId);
        var existing = await readRepository.PostAsync(postId);
        if (existing == null) return NotFound();
        var headerImage = await ResolveHeaderImage(blogId, request.HeaderImageId);
        if (request.HeaderImageId.HasValue && headerImage == null) return BadRequest("headerImageId does not belong to this blog.");

        existing.Title = request.Title;
        existing.MdPreview = request.MdPreview;
        existing.MdContent = request.MdContent;
        existing.ShowState = request.ShowState;
        existing.PublishedAt = request.PublishedAt;
        existing.Order = request.Order;
        existing.HeaderImage = headerImage;
        existing.PostTags = (request.PostTags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var result = await EditRepository(blogId).UpdatePost(existing);
        return result.IsFailure ? Conflict(result.ErrorMessage) : Ok(ToResponse(existing));
    }

    [HttpDelete("posts/{postId:guid}")]
    public async Task<IActionResult> DeletePost(Guid blogId, Guid postId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var post = await ReadRepository(blogId).PostAsync(postId);
        if (post == null) return NotFound();
        await EditRepository(blogId).Delete(post);
        return NoContent();
    }

    [HttpGet("images/{imageId:guid}")]
    public async Task<IActionResult> GetImage(Guid blogId, Guid imageId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;

        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        return image == null || !image.IsPublished ? NotFound() : File(image.Image, image.ContentType);
    }

    [HttpGet("admin/images")]
    public IActionResult GetImages(Guid blogId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        return Ok(ReadRepository(blogId).GetAllImages().Select(ToResponse));
    }

    [HttpGet("admin/images/{imageId:guid}")]
    public async Task<IActionResult> GetAdminImage(Guid blogId, Guid imageId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        return image == null ? NotFound() : Ok(ToResponse(image));
    }

    [HttpGet("admin/images/{imageId:guid}/content")]
    public async Task<IActionResult> GetAdminImageContent(Guid blogId, Guid imageId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        return image == null ? NotFound() : File(image.Image, image.ContentType);
    }

    [HttpPost("images")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CreateImage(Guid blogId, [FromForm] ImageCreateRequest request)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        if (request.File == null || request.File.Length == 0) return BadRequest("An image file is required.");

        await using var stream = new MemoryStream();
        await request.File.CopyToAsync(stream);
        var image = new PostImage
        {
            Image = stream.ToArray(),
            Name = request.Name,
            ContentType = string.IsNullOrWhiteSpace(request.ContentType) ? request.File.ContentType : request.ContentType,
            AltText = request.AltText,
            IsPublished = request.IsPublished
        };
        var result = await EditRepository(blogId).AddImage(image);
        return result.IsFailure
            ? Conflict(result.ErrorMessage)
            : CreatedAtAction(nameof(GetAdminImage), new { blogId, imageId = image.UniqueId }, ToResponse(image));
    }

    [HttpPut("images/{imageId:guid}")]
    public async Task<IActionResult> UpdateImage(Guid blogId, Guid imageId, [FromBody] ImageUpdateRequest request)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        if (image == null) return NotFound();

        image.Name = request.Name;
        image.AltText = request.AltText;
        image.IsPublished = request.IsPublished;
        var result = await EditRepository(blogId).UpdateImage(image);
        return result.IsFailure ? Conflict(result.ErrorMessage) : Ok(ToResponse(image));
    }

    [HttpDelete("images/{imageId:guid}")]
    public async Task<IActionResult> DeleteImage(Guid blogId, Guid imageId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        if (image == null) return NotFound();
        try
        {
            await EditRepository(blogId).Delete(image);
            return NoContent();
        }
        catch (DbUpdateException)
        {
            return Conflict("Image is still referenced by a post.");
        }
    }

    [HttpGet("admin/export")]
    public async Task<IActionResult> Export(Guid blogId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        if (!_importExportConfiguration.CurrentValue.EnableJsonExport) return NotFound();

        var blog = await ReadRepository(blogId).GetEntireBlog();
        if (blog == null) return NotFound();
        return Ok(ToExport(blog));
    }

    [HttpPost("admin/import")]
    public async Task<IActionResult> Import(Guid blogId, [FromBody] BlogImportRequest request)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        if (!_importExportConfiguration.CurrentValue.EnableJsonStringImport) return NotFound();
        if (_importExportConfiguration.CurrentValue.ValidateCertificates && !SignatureIsValid(request.Document, request.Signature))
            return Unauthorized("Import signature is invalid.");

        BlogExportModel import;
        try
        {
            import = JsonSerializer.Deserialize<BlogExportModel>(request.Document, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                     ?? throw new JsonException("Import document is empty.");
        }
        catch (JsonException exception)
        {
            return BadRequest(exception.Message);
        }

        await ImportRepository(blogId).DoImportBlog(import);
        return NoContent();
    }

    private IActionResult? GuardPublic(Guid blogId)
    {
        if (!_blogConfiguration.CurrentValue.EnableRestEndpoints || blogId == Guid.Empty ||
            !_context.Blogs.Any(x => x.UniqueId == blogId))
            return NotFound();
        return null;
    }

    private IActionResult? GuardAdmin(Guid blogId)
    {
        var publicGuard = GuardPublic(blogId);
        if (publicGuard != null) return publicGuard;
        return _blogConfiguration.CurrentValue.AllowAdministration
            ? null
            : StatusCode(StatusCodes.Status403Forbidden);
    }

    private BlogEngineReadRepository ReadRepository(Guid blogId) => new(_context, new StaticBlogIdProvider(blogId));
    private BlogEngineEditRepository EditRepository(Guid blogId) => new(_context, new StaticBlogIdProvider(blogId));
    private BlogEngineImportExportRepository ImportRepository(Guid blogId) => new(_context, new StaticBlogIdProvider(blogId));

    private async Task<PostImage?> ResolveHeaderImage(Guid blogId, Guid? imageId) =>
        imageId.HasValue ? await ReadRepository(blogId).PostImageAsync(imageId.Value) : null;

    private static bool IsPublicPost(Post post) => post.ShowState is ShowState.Blog or ShowState.BlogAndMenu or ShowState.BlogAndFooter;

    private static PostResponse ToResponse(Post post) => new(
        post.UniqueId, post.Title, post.MdPreview, post.MdContent, post.ShowState,
        post.CreatedAt, post.UpdatedAt, post.PublishedAt, post.Order,
        post.HeaderImage?.UniqueId, post.PostTags);

    private static ImageResponse ToResponse(PostImage image) => new(
        image.UniqueId, image.Name, image.ContentType, image.AltText,
        image.IsPublished, image.CreatedAt, image.UpdatedAt);

    private static BlogExportModel ToExport(Blog blog) => new()
    {
        Title = blog.Title,
        Description = blog.Description,
        CreatedAt = blog.CreatedAt,
        UpdatedAt = blog.UpdatedAt,
        Posts = blog.Posts.Select(x => x.ToPostExportModel()).ToList(),
        PostImages = blog.PostImages.Select(x => x.ToPostImageExportModel()).ToList(),
        IsFullExport = true
    };

    private bool SignatureIsValid(string document, string? signature)
    {
        if (string.IsNullOrWhiteSpace(signature)) return false;
        foreach (var certificatePath in _importExportConfiguration.CurrentValue.JwtPublicCertificates)
        {
            try
            {
                using var certificate = X509CertificateLoader.LoadCertificateFromFile(certificatePath);
                using var publicKey = certificate.GetRSAPublicKey();
                if (publicKey == null) continue;
                if (publicKey.VerifyData(
                        Encoding.UTF8.GetBytes(document),
                        Convert.FromBase64String(signature),
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pkcs1))
                    return true;
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
            {
                // Try the next configured certificate.
            }
        }
        return false;
    }

    public sealed record BlogResponse(Guid UniqueId, string Title, string? Description, string? CSS, DateTime CreatedAt, DateTime UpdatedAt);
    public sealed record PostPageResponse(int Page, int PageSize, IReadOnlyList<PostResponse> Items);
    public sealed record PostResponse(Guid UniqueId, string Title, string MdPreview, string? MdContent, ShowState ShowState,
        DateTime CreatedAt, DateTime UpdatedAt, DateTime PublishedAt, int Order, Guid? HeaderImageId, IReadOnlyList<string> PostTags);
    public sealed record ImageResponse(Guid UniqueId, string Name, string ContentType, string? AltText,
        bool IsPublished, DateTime CreatedAt, DateTime UpdatedAt);

    public sealed class BlogUpdateRequest
    {
        [Required, StringLength(256)] public string Title { get; set; } = string.Empty;
        [StringLength(256)] public string? Description { get; set; }
        [StringLength(10000)] public string? CSS { get; set; }
    }

    public sealed class PostWriteRequest
    {
        [Required, StringLength(256)] public string Title { get; set; } = string.Empty;
        [Required] public string MdPreview { get; set; } = string.Empty;
        public string? MdContent { get; set; }
        public ShowState ShowState { get; set; } = ShowState.None;
        public DateTime PublishedAt { get; set; } = DateTime.Now;
        public int Order { get; set; } = 1000;
        public Guid? HeaderImageId { get; set; }
        public List<string> PostTags { get; set; } = [];
    }

    public sealed class ImageCreateRequest
    {
        [Required] public IFormFile? File { get; set; }
        [Required, StringLength(256)] public string Name { get; set; } = string.Empty;
        [StringLength(256)] public string? ContentType { get; set; }
        [StringLength(512)] public string? AltText { get; set; }
        public bool IsPublished { get; set; }
    }

    public sealed class ImageUpdateRequest
    {
        [Required, StringLength(256)] public string Name { get; set; } = string.Empty;
        [StringLength(512)] public string? AltText { get; set; }
        public bool IsPublished { get; set; }
    }

    public sealed class BlogImportRequest
    {
        [Required] public string Document { get; set; } = string.Empty;
        public string? Signature { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;

namespace OnkelMato.BlogEngine.REST;

[ApiController]
[Route("api/blogs/{blogId:guid}")]
public sealed class BlogRestController : ControllerBase
{
    private readonly IBlogEngineRepositoryFactory _repositories;
    private readonly IOptionsMonitor<BlogConfiguration> _blogConfiguration;
    private readonly IOptionsMonitor<ImportExportConfiguration> _importExportConfiguration;

    public BlogRestController(
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogConfiguration,
        IOptionsMonitor<ImportExportConfiguration> importExportConfiguration)
    {
        _repositories = repositories;
        _blogConfiguration = blogConfiguration;
        _importExportConfiguration = importExportConfiguration;
    }

    /// <summary>Returns metadata for a blog, including its custom CSS.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns the blog metadata.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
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

    /// <summary>Updates a blog's title, description, and custom CSS.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="request">The blog fields to replace.</param>
    /// <response code="200">Returns the updated blog metadata.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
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

    /// <summary>Lists published posts with one-based paging and an optional exact tag filter.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="page">One-based page number. Defaults to 1.</param>
    /// <param name="pageSize">Number of posts to return, from 1 to 100. Defaults to 12.</param>
    /// <param name="tag">Optional tag filter matched by the repository.</param>
    /// <response code="200">Returns a page of published posts in Blog, BlogAndMenu, or BlogAndFooter states.</response>
    /// <response code="400">Paging values are outside the allowed range.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    [HttpGet("posts")]
    public IActionResult GetPosts(Guid blogId, [FromQuery] int page = 1, [FromQuery] int pageSize = 12, [FromQuery] string? tag = null)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;
        if (page < 1 || pageSize < 1 || pageSize > 100) return BadRequest("page must be positive and pageSize must be between 1 and 100.");

        var posts = ReadRepository(blogId).PostsOnBlog(page, pageSize, tag).ToArray();
        return Ok(new PostPageResponse(page, pageSize, posts.Select(ToResponse).ToArray()));
    }

    /// <summary>Returns a published post by ID.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="postId">The unique ID of the post.</param>
    /// <response code="200">Returns the post, including its Markdown fields.</response>
    /// <response code="404">REST is disabled, the blog or post does not exist, or the post is not publicly visible.</response>
    [HttpGet("posts/{postId:guid}")]
    public async Task<IActionResult> GetPost(Guid blogId, Guid postId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;

        var post = await ReadRepository(blogId).PostAsync(postId);
        return post == null || !IsPublicPost(post) ? NotFound() : Ok(ToResponse(post));
    }

    /// <summary>Lists posts assigned to the blog menu.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns menu posts.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    [HttpGet("posts/menu")]
    public IActionResult GetMenuPosts(Guid blogId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;
        return Ok(ReadRepository(blogId).PostsInMenu().Select(ToResponse));
    }

    /// <summary>Lists posts assigned to the blog footer.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns footer posts.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    [HttpGet("posts/footer")]
    public IActionResult GetFooterPosts(Guid blogId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;
        return Ok(ReadRepository(blogId).PostsInFooter().Select(ToResponse));
    }

    /// <summary>Lists distinct tags used by publicly visible posts.</summary>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns tags ordered alphabetically, ignoring case.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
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

    /// <summary>Creates a post.</summary>
    /// <remarks>Requires administration. A supplied header image must belong to this blog.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="request">The post content, visibility, publication date, order, optional header image, and tags.</param>
    /// <response code="201">Returns the created post.</response>
    /// <response code="400">The show state is invalid, or the header image does not belong to this blog.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    /// <response code="409">The post could not be created due to a repository conflict.</response>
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

    /// <summary>Lists all posts, including drafts.</summary>
    /// <remarks>Requires administration.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns all posts.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    [HttpGet("admin/posts")]
    public async Task<IActionResult> GetAllPosts(Guid blogId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        return Ok((await ReadRepository(blogId).GetAllPosts()).Select(ToResponse));
    }

    /// <summary>Returns any post, including drafts.</summary>
    /// <remarks>Requires administration.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="postId">The unique ID of the post.</param>
    /// <response code="200">Returns the post.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or post does not exist.</response>
    [HttpGet("admin/posts/{postId:guid}")]
    public async Task<IActionResult> GetAdminPost(Guid blogId, Guid postId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var post = await ReadRepository(blogId).PostAsync(postId);
        return post == null ? NotFound() : Ok(ToResponse(post));
    }

    /// <summary>Replaces a post's content and metadata.</summary>
    /// <remarks>Requires administration. A supplied header image must belong to this blog.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="postId">The unique ID of the post.</param>
    /// <param name="request">The replacement post fields.</param>
    /// <response code="200">Returns the updated post.</response>
    /// <response code="400">The show state is invalid, or the header image does not belong to this blog.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or post does not exist.</response>
    /// <response code="409">The post could not be updated due to a repository conflict.</response>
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

    /// <summary>Deletes a post.</summary>
    /// <remarks>Requires administration.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="postId">The unique ID of the post.</param>
    /// <response code="204">The post was deleted.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or post does not exist.</response>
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

    /// <summary>Returns the bytes of a published image.</summary>
    /// <remarks>The response content type is the image's configured media type. Unpublished images are not available through this public route.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="imageId">The unique ID of the image.</param>
    /// <response code="200">Returns the image bytes.</response>
    /// <response code="404">REST is disabled, the blog or image does not exist, or the image is unpublished.</response>
    [HttpGet("images/{imageId:guid}")]
    public async Task<IActionResult> GetImage(Guid blogId, Guid imageId)
    {
        var guard = GuardPublic(blogId);
        if (guard != null) return guard;

        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        return image == null || !image.IsPublished ? NotFound() : File(image.Image, image.ContentType);
    }

    /// <summary>Lists image metadata, including unpublished images.</summary>
    /// <remarks>Requires administration. Image bytes are not included.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns image metadata.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    [HttpGet("admin/images")]
    public IActionResult GetImages(Guid blogId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        return Ok(ReadRepository(blogId).GetAllImages().Select(ToResponse));
    }

    /// <summary>Returns metadata for an image, including an unpublished image.</summary>
    /// <remarks>Requires administration. Image bytes are not included.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="imageId">The unique ID of the image.</param>
    /// <response code="200">Returns image metadata.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or image does not exist.</response>
    [HttpGet("admin/images/{imageId:guid}")]
    public async Task<IActionResult> GetAdminImage(Guid blogId, Guid imageId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        return image == null ? NotFound() : Ok(ToResponse(image));
    }

    /// <summary>Returns image bytes, including for an unpublished image.</summary>
    /// <remarks>Requires administration. The response content type is the image's configured media type.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="imageId">The unique ID of the image.</param>
    /// <response code="200">Returns the image bytes.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or image does not exist.</response>
    [HttpGet("admin/images/{imageId:guid}/content")]
    public async Task<IActionResult> GetAdminImageContent(Guid blogId, Guid imageId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        return image == null ? NotFound() : File(image.Image, image.ContentType);
    }

    /// <summary>Uploads an image using multipart form data.</summary>
    /// <remarks>Requires administration. Form fields are File, Name, optional ContentType, optional AltText, and IsPublished.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="request">The image file and its metadata.</param>
    /// <response code="201">Returns the created image metadata.</response>
    /// <response code="400">The image file is missing or empty.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog does not exist.</response>
    /// <response code="409">The image could not be added due to a repository conflict.</response>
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
            IsPublished = request.IsPublished.GetValueOrDefault()
        };
        var result = await EditRepository(blogId).AddImage(image);
        return result.IsFailure
            ? Conflict(result.ErrorMessage)
            : CreatedAtAction(nameof(GetAdminImage), new { blogId, imageId = image.UniqueId }, ToResponse(image));
    }

    /// <summary>Updates image metadata and publication state.</summary>
    /// <remarks>Requires administration. The image bytes and content type are unchanged.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="imageId">The unique ID of the image.</param>
    /// <param name="request">The image name, alternative text, and publication state.</param>
    /// <response code="200">Returns the updated image metadata.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or image does not exist.</response>
    /// <response code="409">The image could not be updated due to a repository conflict.</response>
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

    /// <summary>Deletes an image.</summary>
    /// <remarks>Requires administration. An image referenced by a post cannot be deleted.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <param name="imageId">The unique ID of the image.</param>
    /// <response code="204">The image was deleted.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, or the blog or image does not exist.</response>
    /// <response code="409">The image could not be deleted, for example because a post references it.</response>
    [HttpDelete("images/{imageId:guid}")]
    public async Task<IActionResult> DeleteImage(Guid blogId, Guid imageId)
    {
        var guard = GuardAdmin(blogId);
        if (guard != null) return guard;
        var image = await ReadRepository(blogId).PostImageAsync(imageId);
        if (image == null) return NotFound();
        var result = await EditRepository(blogId).DeleteImage(image);
        return result.IsFailure ? Conflict(result.ErrorMessage) : NoContent();
    }

    /// <summary>Exports the full blog as a JSON document.</summary>
    /// <remarks>Requires administration and ImportExport:EnableJsonExport=true.</remarks>
    /// <param name="blogId">The unique ID of the blog.</param>
    /// <response code="200">Returns the JSON-compatible blog export.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, export is disabled, or the blog does not exist.</response>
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

    /// <summary>Imports a JSON blog export into the specified blog.</summary>
    /// <remarks>Requires administration and ImportExport:EnableJsonStringImport=true. If certificate validation is enabled, Signature must be a Base64 RSA signature over the exact UTF-8 Document string.</remarks>
    /// <param name="blogId">The unique ID of the target blog.</param>
    /// <param name="request">The export JSON document and optional signature.</param>
    /// <response code="204">The import completed.</response>
    /// <response code="400">The JSON document is invalid.</response>
    /// <response code="401">The signature is missing or invalid while certificate validation is enabled.</response>
    /// <response code="403">Administration is disabled.</response>
    /// <response code="404">REST is disabled, import is disabled, or the blog does not exist.</response>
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
            _repositories.Read(blogId).Blog() == null)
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

    private BlogEngineReadRepository ReadRepository(Guid blogId) => _repositories.Read(blogId);
    private BlogEngineEditRepository EditRepository(Guid blogId) => _repositories.Edit(blogId);
    private BlogEngineImportExportRepository ImportRepository(Guid blogId) => _repositories.ImportExport(blogId);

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

    /// <summary>Blog metadata, including custom CSS.</summary>
    public sealed record BlogResponse(Guid UniqueId, string Title, string? Description, string? CSS, DateTime CreatedAt, DateTime UpdatedAt);
    /// <summary>A one-based page of posts.</summary>
    public sealed record PostPageResponse(int Page, int PageSize, IReadOnlyList<PostResponse> Items);
    /// <summary>Post content and metadata. Markdown fields are returned as Markdown, not rendered HTML.</summary>
    public sealed record PostResponse(Guid UniqueId, string Title, string MdPreview, string? MdContent, ShowState ShowState,
        DateTime CreatedAt, DateTime UpdatedAt, DateTime PublishedAt, int Order, Guid? HeaderImageId, IReadOnlyList<string> PostTags);
    /// <summary>Image metadata. Image bytes are returned by the image content routes.</summary>
    public sealed record ImageResponse(Guid UniqueId, string Name, string ContentType, string? AltText,
        bool IsPublished, DateTime CreatedAt, DateTime UpdatedAt);

    /// <summary>Fields used to update blog metadata.</summary>
    public sealed class BlogUpdateRequest
    {
        /// <summary>The blog title, up to 256 characters.</summary>
        [Required, StringLength(256)] public string Title { get; set; } = string.Empty;
        /// <summary>The blog description, or null to clear it.</summary>
        [StringLength(256)] public string? Description { get; set; }
        /// <summary>Custom CSS, or null to clear it.</summary>
        [StringLength(10000)] public string? CSS { get; set; }
    }

    /// <summary>Fields used to create or replace a post.</summary>
    public sealed class PostWriteRequest
    {
        /// <summary>The post title, up to 256 characters.</summary>
        [Required, StringLength(256)] public string Title { get; set; } = string.Empty;
        /// <summary>Markdown preview text.</summary>
        [Required] public string MdPreview { get; set; } = string.Empty;
        /// <summary>Full Markdown body.</summary>
        public string? MdContent { get; set; }
        /// <summary>Visibility state: 0=None, 1=Blog, 2=Menu, 3=BlogAndMenu, 6=LinkAndMenu, 8=Footer, 9=BlogAndFooter, or 12=LinkAndFooter.</summary>
        public ShowState ShowState { get; set; } = ShowState.None;
        /// <summary>Publication timestamp.</summary>
        public DateTime PublishedAt { get; set; } = DateTime.Now;
        /// <summary>Display order; smaller values appear first.</summary>
        public int Order { get; set; } = 1000;
        /// <summary>Optional header image ID. The image must belong to the same blog.</summary>
        public Guid? HeaderImageId { get; set; }
        /// <summary>Post tags.</summary>
        public List<string> PostTags { get; set; } = [];
    }

    /// <summary>Multipart form fields used to upload an image.</summary>
    public sealed class ImageCreateRequest
    {
        /// <summary>Image file contents.</summary>
        [Required] public IFormFile? File { get; set; }
        /// <summary>Image name, unique within the blog.</summary>
        [Required, StringLength(256)] public string Name { get; set; } = string.Empty;
        /// <summary>Image media type. Defaults to the uploaded file's media type.</summary>
        [StringLength(256)] public string? ContentType { get; set; }
        /// <summary>Alternative text.</summary>
        [StringLength(512)] public string? AltText { get; set; }
        /// <summary>Whether the image is publicly available.</summary>
        [BindRequired, Required] public bool? IsPublished { get; set; }
    }

    /// <summary>Fields used to update image metadata.</summary>
    public sealed class ImageUpdateRequest
    {
        /// <summary>Image name, unique within the blog.</summary>
        [Required, StringLength(256)] public string Name { get; set; } = string.Empty;
        /// <summary>Alternative text.</summary>
        [StringLength(512)] public string? AltText { get; set; }
        /// <summary>Whether the image is publicly available.</summary>
        [JsonRequired] public bool IsPublished { get; set; }
    }

    /// <summary>JSON document and optional detached signature for blog import.</summary>
    public sealed class BlogImportRequest
    {
        /// <summary>The blog export JSON document.</summary>
        [Required] public string Document { get; set; } = string.Empty;
        /// <summary>Base64 RSA signature over the exact UTF-8 document string when certificate validation is enabled.</summary>
        public string? Signature { get; set; }
    }
}

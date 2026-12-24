using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;

namespace OnkelMato.BlogEngine.MCP;

[McpServerToolType]
public sealed class BlogEngineMcpTools
{
    [McpServerTool(Name = "list_blogs"), Description("Lists blog IDs and public metadata for all blogs.")]
    public static IReadOnlyList<BlogSummary> ListBlogs(
        BlogEngineMgmtRepository repository,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        if (!blogOptions.CurrentValue.EnableMcpServer)
            throw new McpException("The MCP server is disabled.");

        return repository.GetAllBlogs()
            .Select(blog => new BlogSummary(blog.UniqueId, blog.Title, blog.Description, blog.CreatedAt, blog.UpdatedAt))
            .ToArray();
    }

    [McpServerTool(Name = "get_blog"), Description("Returns metadata for a blog. Always supply its blog ID.")]
    public static BlogSummary GetBlog(
        [Description("The required unique ID of the blog.")] Guid blogId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var repository = ReadRepository(repositories, blogId, blogOptions.CurrentValue);
        var blog = repository.Blog() ?? throw new McpException($"Blog {blogId} was not found.");
        return new BlogSummary(blog.UniqueId, blog.Title, blog.Description, blog.CreatedAt, blog.UpdatedAt);
    }

    [McpServerTool(Name = "list_posts"), Description("Lists published blog posts. Supports paging and an optional tag filter.")]
    public static PostList ListPosts(
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions,
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("One-based page number.")] int page = 1,
        [Description("Number of posts to return, from 1 to 100.")] int pageSize = 20,
        [Description("Optional exact tag filter.")] string? tag = null)
    {
        var repository = ReadRepository(repositories, blogId, blogOptions.CurrentValue);
        if (page < 1 || pageSize is < 1 or > 100)
            throw new McpException("page must be positive and pageSize must be between 1 and 100.");
        var posts = repository.PostsOnBlog(page, pageSize, tag).Select(ToPost).ToArray();
        return new PostList(page, pageSize, posts);
    }

    [McpServerTool(Name = "get_post"), Description("Returns a published post. Draft posts are available only when administration is enabled.")]
    public static async Task<PostSummary> GetPost(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The unique ID of the post.")] Guid postId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = blogOptions.CurrentValue;
        var repository = ReadRepository(repositories, blogId, settings);
        var post = await repository.PostAsync(postId) ?? throw new McpException($"Post {postId} was not found.");
        if (!IsPublic(post) && !settings.AllowAdministration)
            throw new McpException($"Post {postId} was not found.");
        return ToPost(post);
    }

    [McpServerTool(Name = "list_admin_posts"), Description("Lists all posts, including drafts. Requires Blog:AllowAdministration=true.")]
    public static async Task<IReadOnlyList<PostSummary>> ListAdminPosts(
        [Description("The required unique ID of the blog.")] Guid blogId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        return (await ReadRepository(repositories, blogId, settings).GetAllPosts()).Select(ToPost).ToArray();
    }

    [McpServerTool(Name = "list_tags"), Description("Lists tags used by published posts.")]
    public static async Task<IReadOnlyList<string>> ListTags(
        [Description("The required unique ID of the blog.")] Guid blogId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var posts = await ReadRepository(repositories, blogId, blogOptions.CurrentValue).GetAllPosts();
        return posts.Where(IsPublic).SelectMany(x => x.PostTags)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    [McpServerTool(Name = "list_images"), Description("Lists image metadata. Without administration, only published images are returned.")]
    public static IReadOnlyList<ImageSummary> ListImages(
        [Description("The required unique ID of the blog.")] Guid blogId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = blogOptions.CurrentValue;
        var images = ReadRepository(repositories, blogId, settings).GetAllImages();
        if (!settings.AllowAdministration) images = images.Where(x => x.IsPublished).ToList();
        return images.Select(ToImage).ToArray();
    }

    [McpServerTool(Name = "get_image"), Description("Returns image metadata and base64 content. Unpublished images require administration.")]
    public static async Task<ImageContent> GetImage(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The unique ID of the image.")] Guid imageId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = blogOptions.CurrentValue;
        var image = await ReadRepository(repositories, blogId, settings).PostImageAsync(imageId)
                    ?? throw new McpException($"Image {imageId} was not found.");
        if (!image.IsPublished && !settings.AllowAdministration)
            throw new McpException($"Image {imageId} was not found.");
        return new ImageContent(ToImage(image), Convert.ToBase64String(image.Image));
    }

    [McpServerTool(Name = "update_blog"), Description("Updates blog title, description, and CSS. Requires Blog:AllowAdministration=true.")]
    public static async Task<BlogSummary> UpdateBlog(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The blog title.")] string title,
        [Description("The blog description, or null to clear it.")] string? description,
        [Description("The custom CSS, or null to clear it.")] string? css,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var updated = await EditRepository(repositories, blogId, settings).UpdateBlog(title, description, css);
        if (!updated) throw new McpException($"Blog {blogId} was not found.");
        var blog = ReadRepository(repositories, blogId, settings).Blog()!;
        return new BlogSummary(blog.UniqueId, blog.Title, blog.Description, blog.CreatedAt, blog.UpdatedAt);
    }

    [McpServerTool(Name = "create_post"), Description("Creates a post. Requires Blog:AllowAdministration=true.")]
    public static async Task<PostSummary> CreatePost(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("Post title.")] string title,
        [Description("Markdown preview text.")] string mdPreview,
        [Description("Full Markdown content.")] string? mdContent,
        [Description("ShowState numeric value: None=0, Blog=1, Menu=2, BlogAndMenu=3, LinkAndMenu=6, Footer=8, BlogAndFooter=9, LinkAndFooter=12.")] int showState,
        [Description("Publication timestamp.")] DateTime? publishedAt,
        [Description("Display order. Smaller values appear first.")] int order,
        [Description("Optional header image ID from this blog.")] Guid? headerImageId,
        [Description("Post tags.")] string[]? postTags,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var showStateValue = (ShowState)showState;
        if (!Enum.IsDefined(showStateValue)) throw new McpException("Invalid showState value.");
        var headerImage = await ResolveHeaderImage(repositories, blogId, headerImageId, settings);
        if (headerImageId.HasValue && headerImage == null)
            throw new McpException("headerImageId does not belong to this blog.");

        var post = new Post
        {
            Title = title,
            MdPreview = mdPreview,
            MdContent = mdContent,
            ShowState = showStateValue,
            PublishedAt = publishedAt ?? DateTime.Now,
            Order = order,
            HeaderImage = headerImage,
            PostTags = (postTags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        };
        var result = await EditRepository(repositories, blogId, settings).AddPost(post);
        if (result.IsFailure) throw new McpException(result.ErrorMessage ?? "Post could not be created.");
        return ToPost(post);
    }

    [McpServerTool(Name = "update_post"), Description("Replaces post content and metadata. Requires Blog:AllowAdministration=true.")]
    public static async Task<PostSummary> UpdatePost(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The unique ID of the post.")] Guid postId,
        [Description("Post title.")] string title,
        [Description("Markdown preview text.")] string mdPreview,
        [Description("Full Markdown content.")] string? mdContent,
        [Description("ShowState numeric value: None=0, Blog=1, Menu=2, BlogAndMenu=3, LinkAndMenu=6, Footer=8, BlogAndFooter=9, LinkAndFooter=12.")] int showState,
        [Description("Publication timestamp.")] DateTime publishedAt,
        [Description("Display order. Smaller values appear first.")] int order,
        [Description("Optional header image ID from this blog.")] Guid? headerImageId,
        [Description("Post tags.")] string[]? postTags,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var showStateValue = (ShowState)showState;
        if (!Enum.IsDefined(showStateValue)) throw new McpException("Invalid showState value.");
        var repository = ReadRepository(repositories, blogId, settings);
        var post = await repository.PostAsync(postId) ?? throw new McpException($"Post {postId} was not found.");
        var headerImage = await ResolveHeaderImage(repositories, blogId, headerImageId, settings);
        if (headerImageId.HasValue && headerImage == null)
            throw new McpException("headerImageId does not belong to this blog.");

        post.Title = title;
        post.MdPreview = mdPreview;
        post.MdContent = mdContent;
        post.ShowState = showStateValue;
        post.PublishedAt = publishedAt;
        post.Order = order;
        post.HeaderImage = headerImage;
        post.PostTags = (postTags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var result = await EditRepository(repositories, blogId, settings).UpdatePost(post);
        if (result.IsFailure) throw new McpException(result.ErrorMessage ?? "Post could not be updated.");
        return ToPost(post);
    }

    [McpServerTool(Name = "delete_post"), Description("Deletes a post. Requires Blog:AllowAdministration=true.")]
    public static async Task<string> DeletePost(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The unique ID of the post.")] Guid postId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var post = await ReadRepository(repositories, blogId, settings).PostAsync(postId)
                   ?? throw new McpException($"Post {postId} was not found.");
        await EditRepository(repositories, blogId, settings).Delete(post);
        return $"Post {postId} deleted.";
    }

    [McpServerTool(Name = "upload_image"), Description("Uploads an image from base64 content. Requires Blog:AllowAdministration=true.")]
    public static async Task<ImageSummary> UploadImage(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("Image name, unique within this blog.")] string name,
        [Description("Image media type, such as image/png.")] string contentType,
        [Description("Image file bytes encoded as base64.")] string imageBase64,
        [Description("Alternative text.")] string? altText,
        [Description("Whether the image is publicly available.")] bool isPublished,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        byte[] imageBytes;
        try { imageBytes = Convert.FromBase64String(imageBase64); }
        catch (FormatException) { throw new McpException("imageBase64 must contain valid base64 data."); }
        if (imageBytes.Length == 0) throw new McpException("Image data is empty.");
        var image = new PostImage
        {
            Name = name, ContentType = contentType, Image = imageBytes,
            AltText = altText, IsPublished = isPublished
        };
        var result = await EditRepository(repositories, blogId, settings).AddImage(image);
        if (result.IsFailure) throw new McpException(result.ErrorMessage ?? "Image could not be uploaded.");
        return ToImage(image);
    }

    [McpServerTool(Name = "update_image"), Description("Updates image name, alt text, and publication state. Requires Blog:AllowAdministration=true.")]
    public static async Task<ImageSummary> UpdateImage(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The unique ID of the image.")] Guid imageId,
        [Description("Image name, unique within this blog.")] string name,
        [Description("Alternative text.")] string? altText,
        [Description("Whether the image is publicly available.")] bool isPublished,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var image = await ReadRepository(repositories, blogId, settings).PostImageAsync(imageId)
                    ?? throw new McpException($"Image {imageId} was not found.");
        image.Name = name;
        image.AltText = altText;
        image.IsPublished = isPublished;
        var result = await EditRepository(repositories, blogId, settings).UpdateImage(image);
        if (result.IsFailure) throw new McpException(result.ErrorMessage ?? "Image could not be updated.");
        return ToImage(image);
    }

    [McpServerTool(Name = "delete_image"), Description("Deletes an image. Requires Blog:AllowAdministration=true.")]
    public static async Task<string> DeleteImage(
        [Description("The required unique ID of the blog.")] Guid blogId,
        [Description("The unique ID of the image.")] Guid imageId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var image = await ReadRepository(repositories, blogId, settings).PostImageAsync(imageId)
                    ?? throw new McpException($"Image {imageId} was not found.");
        var result = await EditRepository(repositories, blogId, settings).DeleteImage(image);
        if (result.IsFailure) throw new McpException(result.ErrorMessage ?? "Image could not be deleted.");
        return $"Image {imageId} deleted.";
    }

    [McpServerTool(Name = "export_blog"), Description("Exports the full blog as a JSON-compatible object. Requires administration and JSON export to be enabled.")]
    public static async Task<BlogExportModel> ExportBlog(
        [Description("The required unique ID of the blog.")] Guid blogId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions,
        IOptionsMonitor<ImportExportConfiguration> importExportOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        if (!importExportOptions.CurrentValue.EnableJsonExport) throw new McpException("JSON export is disabled.");
        var blog = await ReadRepository(repositories, blogId, settings).GetEntireBlog()
                   ?? throw new McpException($"Blog {blogId} was not found.");
        return new BlogExportModel
        {
            Title = blog.Title, Description = blog.Description, CreatedAt = blog.CreatedAt,
            UpdatedAt = blog.UpdatedAt, Posts = blog.Posts.Select(x => x.ToPostExportModel()).ToList(),
            PostImages = blog.PostImages.Select(x => x.ToPostImageExportModel()).ToList(), IsFullExport = true
        };
    }

    [McpServerTool(Name = "import_blog"), Description("Imports a blog JSON export. Requires administration, JSON string import, and a valid signature when certificate validation is enabled.")]
    public static async Task<string> ImportBlog(
        [Description("The required unique ID of the target blog.")] Guid blogId,
        [Description("The blog export JSON document as a string.")] string document,
        [Description("Base64 RSA signature over the exact UTF-8 document string when certificate validation is enabled.")] string? signature,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions,
        IOptionsMonitor<ImportExportConfiguration> importExportOptions)
    {
        var settings = RequireAdmin(repositories, blogId, blogOptions.CurrentValue);
        var importSettings = importExportOptions.CurrentValue;
        if (!importSettings.EnableJsonStringImport) throw new McpException("JSON string import is disabled.");
        if (importSettings.ValidateCertificates && !SignatureIsValid(document, signature, importSettings.JwtPublicCertificates))
            throw new McpException("Import signature is invalid.");

        BlogExportModel import;
        try { import = JsonSerializer.Deserialize<BlogExportModel>(document, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new JsonException("Empty import document."); }
        catch (JsonException exception) { throw new McpException($"Import JSON is invalid: {exception.Message}"); }
        await repositories.ImportExport(blogId).DoImportBlog(import);
        return "Blog import completed.";
    }

    private static BlogEngineReadRepository ReadRepository(IBlogEngineRepositoryFactory repositories, Guid blogId, BlogConfiguration settings)
    {
        EnsureEnabled(repositories, blogId, settings);
        return repositories.Read(blogId);
    }

    private static BlogConfiguration RequireAdmin(IBlogEngineRepositoryFactory repositories, Guid blogId, BlogConfiguration settings)
    {
        EnsureEnabled(repositories, blogId, settings);
        if (!settings.AllowAdministration) throw new McpException("Administration is disabled.");
        return settings;
    }

    private static void EnsureEnabled(IBlogEngineRepositoryFactory repositories, Guid blogId, BlogConfiguration settings)
    {
        if (!settings.EnableMcpServer) throw new McpException("The MCP server is disabled.");
        if (blogId == Guid.Empty || repositories.Read(blogId).Blog() == null)
            throw new McpException($"Blog {blogId} was not found.");
    }

    private static BlogEngineEditRepository EditRepository(IBlogEngineRepositoryFactory repositories, Guid blogId, BlogConfiguration settings)
    {
        EnsureEnabled(repositories, blogId, settings);
        if (!settings.AllowAdministration) throw new McpException("Administration is disabled.");
        return repositories.Edit(blogId);
    }

    private static async Task<PostImage?> ResolveHeaderImage(IBlogEngineRepositoryFactory repositories, Guid blogId, Guid? imageId, BlogConfiguration settings) =>
        imageId.HasValue ? await ReadRepository(repositories, blogId, settings).PostImageAsync(imageId.Value) : null;

    private static bool IsPublic(Post post) => post.ShowState is ShowState.Blog or ShowState.BlogAndMenu or ShowState.BlogAndFooter;

    private static PostSummary ToPost(Post post) => new(
        post.UniqueId, post.Title, post.MdPreview, post.MdContent, post.ShowState, post.CreatedAt,
        post.UpdatedAt, post.PublishedAt, post.Order, post.HeaderImage?.UniqueId, post.PostTags);

    private static ImageSummary ToImage(PostImage image) => new(
        image.UniqueId, image.Name, image.ContentType, image.AltText, image.IsPublished, image.CreatedAt, image.UpdatedAt);

    private static bool SignatureIsValid(string document, string? signature, IEnumerable<string> certificatePaths)
    {
        if (string.IsNullOrWhiteSpace(signature)) return false;
        foreach (var certificatePath in certificatePaths)
        {
            try
            {
                using var certificate = X509CertificateLoader.LoadCertificateFromFile(certificatePath);
                using var publicKey = certificate.GetRSAPublicKey();
                if (publicKey?.VerifyData(Encoding.UTF8.GetBytes(document), Convert.FromBase64String(signature),
                        HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) == true)
                    return true;
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
            {
                // Continue with the remaining configured certificates.
            }
        }
        return false;
    }

    public sealed record BlogSummary(Guid UniqueId, string Title, string? Description, DateTime CreatedAt, DateTime UpdatedAt);
    public sealed record PostList(int Page, int PageSize, IReadOnlyList<PostSummary> Items);
    public sealed record PostSummary(Guid UniqueId, string Title, string MdPreview, string? MdContent, ShowState ShowState,
        DateTime CreatedAt, DateTime UpdatedAt, DateTime PublishedAt, int Order, Guid? HeaderImageId, IReadOnlyList<string> PostTags);
    public sealed record ImageSummary(Guid UniqueId, string Name, string ContentType, string? AltText, bool IsPublished, DateTime CreatedAt, DateTime UpdatedAt);
    public sealed record ImageContent(ImageSummary Image, string ImageBase64);
}

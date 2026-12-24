using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;

namespace OnkelMato.BlogEngine.MCP;

[McpServerResourceType]
public sealed class BlogEngineMcpResources
{
    [McpServerResource(UriTemplate = "blogengine://help", Name = "Blog Engine MCP Guide", MimeType = "text/markdown")]
    [Description("Explains how to use this Blog Engine MCP server and its blog-scoped resources.")]
    public static string GetHelp() => """
        # Blog Engine MCP resources

        Every blog resource includes the blog ID in its URI. Post and image resource URIs also include their resource ID.
        Use the blog-scoped templates listed by this server to read a blog, post, or image.
        Draft posts and unpublished images are available only when Blog:AllowAdministration is enabled.
        """;

    [McpServerResource(UriTemplate = "blogengine://blogs", Name = "Blogs", MimeType = "application/json")]
    [Description("Returns IDs and public metadata for all blogs as JSON.")]
    public static TextResourceContents GetBlogs(
        BlogEngineMgmtRepository repository,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        if (!blogOptions.CurrentValue.EnableMcpServer)
            throw new McpException("The MCP server is disabled.");

        var blogs = repository.GetAllBlogs()
            .Select(blog => new BlogSummary(blog.UniqueId, blog.Title, blog.Description, blog.CreatedAt, blog.UpdatedAt));
        return Text("blogengine://blogs", JsonSerializer.Serialize(blogs, JsonOptions));
    }

    [McpServerResource(UriTemplate = "blogengine://blogs/{blogId}", Name = "Blog", MimeType = "application/json")]
    [Description("Returns public metadata for the blog identified by blogId as JSON.")]
    public static TextResourceContents GetBlog(
        Guid blogId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = blogOptions.CurrentValue;
        EnsureBlog(repositories, blogId, settings);
        var blog = repositories.Read(blogId).Blog()
                   ?? throw new McpException($"Blog {blogId} was not found.");
        var summary = new BlogSummary(blog.UniqueId, blog.Title, blog.Description, blog.CreatedAt, blog.UpdatedAt);
        return Text($"blogengine://blogs/{blogId}", JsonSerializer.Serialize(summary, JsonOptions));
    }

    [McpServerResource(UriTemplate = "blogengine://blogs/{blogId}/posts/{postId}", Name = "Blog Post", MimeType = "application/json")]
    [Description("Returns a post from the specified blog as JSON. Public access respects the post show state.")]
    public static async Task<TextResourceContents> GetPost(
        Guid blogId,
        Guid postId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = blogOptions.CurrentValue;
        EnsureBlog(repositories, blogId, settings);
        var post = await repositories.Read(blogId).PostAsync(postId)
                   ?? throw new McpException($"Post {postId} was not found in blog {blogId}.");
        if (!IsPublic(post) && !settings.AllowAdministration)
            throw new McpException($"Post {postId} was not found in blog {blogId}.");

        var summary = new PostSummary(post.UniqueId, post.Title, post.MdPreview, post.MdContent, post.ShowState,
            post.CreatedAt, post.UpdatedAt, post.PublishedAt, post.Order, post.HeaderImage?.UniqueId, post.PostTags);
        return Text($"blogengine://blogs/{blogId}/posts/{postId}", JsonSerializer.Serialize(summary, JsonOptions));
    }

    [McpServerResource(UriTemplate = "blogengine://blogs/{blogId}/images/{imageId}", Name = "Blog Image")]
    [Description("Returns image bytes from the specified blog. Unpublished images require administration.")]
    public static async Task<BlobResourceContents> GetImage(
        Guid blogId,
        Guid imageId,
        IBlogEngineRepositoryFactory repositories,
        IOptionsMonitor<BlogConfiguration> blogOptions)
    {
        var settings = blogOptions.CurrentValue;
        EnsureBlog(repositories, blogId, settings);
        var image = await repositories.Read(blogId).PostImageAsync(imageId)
                    ?? throw new McpException($"Image {imageId} was not found in blog {blogId}.");
        if (!image.IsPublished && !settings.AllowAdministration)
            throw new McpException($"Image {imageId} was not found in blog {blogId}.");

        return BlobResourceContents.FromBytes(image.Image, $"blogengine://blogs/{blogId}/images/{imageId}", image.ContentType);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static void EnsureBlog(IBlogEngineRepositoryFactory repositories, Guid blogId, BlogConfiguration settings)
    {
        if (!settings.EnableMcpServer) throw new McpException("The MCP server is disabled.");
        if (blogId == Guid.Empty || repositories.Read(blogId).Blog() == null)
            throw new McpException($"Blog {blogId} was not found.");
    }

    private static bool IsPublic(Post post) => post.ShowState is ShowState.Blog or ShowState.BlogAndMenu or ShowState.BlogAndFooter;

    private static TextResourceContents Text(string uri, string text) => new()
    {
        Uri = uri,
        MimeType = "application/json",
        Text = text
    };

    private sealed record BlogSummary(Guid UniqueId, string Title, string? Description, DateTime CreatedAt, DateTime UpdatedAt);
    private sealed record PostSummary(Guid UniqueId, string Title, string MdPreview, string? MdContent, ShowState ShowState,
        DateTime CreatedAt, DateTime UpdatedAt, DateTime PublishedAt, int Order, Guid? HeaderImageId, IReadOnlyList<string> PostTags);
}

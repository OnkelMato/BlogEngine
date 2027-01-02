using Microsoft.EntityFrameworkCore;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Service;
using System.Text.RegularExpressions;

namespace OnkelMato.BlogEngine.Core.Repository;

/// <summary>
/// Provides read-only access to blog data for the configured blog, including retrieval of posts, post counts, and
/// related images.
/// </summary>
/// <remarks>This repository is intended for querying blog content and does not support modification operations.
/// All methods operate within the context of the blog identified by the supplied blog identifier provider. If the
/// configured blog cannot be found, certain methods will throw an exception. This class is not thread-safe; concurrent
/// access should be managed externally if required.</remarks>
public class BlogEngineReadRepository
{
    private static readonly ShowStateDb[] BlogFeedStates = Enum.GetValues<ShowState>()
        .Where(state => state.AppearsInBlogFeed())
        .Select(state => state.FromModel())
        .ToArray();

    private static readonly Regex ImageReferencePattern = new(
        @"image\?id=([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(100));

    private readonly BlogEngineContext _context;
    private readonly IBlogIdProvider _blogId;
    private readonly Lazy<BlogDb?> _lazyBlog;

    /// <summary>
    /// Initializes a new instance of the BlogEngineReadRepository class using the specified database context and blog
    /// identifier provider.
    /// </summary>
    /// <param name="context">The database context used to access blog data. Cannot be null.</param>
    /// <param name="blogId">The provider that supplies the unique identifier for the current blog.</param>
    /// <exception cref="ArgumentNullException">Thrown if the context parameter is null.</exception>
    public BlogEngineReadRepository(
        BlogEngineContext context,
        IBlogIdProvider blogId)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _blogId = blogId;

        _lazyBlog = new Lazy<BlogDb?>(() =>
        {
            var blog = _context.Blogs.FirstOrDefault(x => x.UniqueId == blogId.Id);

            return blog;
        });
    }

    public Blog? Blog() => _lazyBlog.Value?.ToModel();

    /// <summary>
    /// Returns the total number of posts associated with the configured blog 
    /// </summary>
    /// <exception cref="InvalidOperationException"></exception>
    public int PostsOnBlogCount() => PostsOnBlogCount(null);

    public int PostsOnBlogCount(string? tag) => VisibleBlogPosts(tag).Count();

    /// <summary>
    /// Retrieves a paged collection of posts for the configured blog, ordered by display order and publication date.
    /// </summary>
    /// <param name="currentPage">The one-based index of the page of posts to retrieve. Must be greater than or equal to 1.</param>
    /// <param name="postsPerPage">The maximum number of posts to include in the returned page. Must be greater than zero.</param>
    /// <returns>An enumerable collection of posts for the specified page. The collection may be empty if there are no posts for
    /// the given page.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the configured blog cannot be found.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if postsPerPage is less than or equal to zero.</exception>
    public IEnumerable<Post> PostsOnBlog(int currentPage, int postsPerPage, string? tag = null)
    {
        var posts = VisibleBlogPosts(tag);

        if (postsPerPage <= 0)
            throw new ArgumentOutOfRangeException(nameof(postsPerPage), "PostsPerPage must be greater than zero");

        return posts.Include(x => x.HeaderImage)
            .Include(x => x.PostTags)
            .OrderBy(x => x.Order).ThenByDescending(x => x.PublishedAt)
            .Skip((currentPage - 1) * postsPerPage)
            .Take(postsPerPage)
            .Select(x => x.ToModel());
    }

    public Task<List<PostTagUsage>> GetPostTagUsageAsync(CancellationToken cancellationToken) => VisibleBlogPosts()
        .SelectMany(post => post.PostTags, (post, tag) => new { post.Id, tag.Title })
        .Where(tag => !string.IsNullOrWhiteSpace(tag.Title))
        .Distinct()
        .GroupBy(tag => tag.Title)
        .OrderBy(group => group.Key)
        .Select(group => new PostTagUsage(group.Key, group.Count()))
        .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> GetPublishedTagsAsync(CancellationToken cancellationToken)
    {
        // Preserve the casing from the first post in feed order, using the same comparer across databases.
        var titles = await VisibleBlogPosts()
            .SelectMany(post => post.PostTags, (post, tag) => new
            {
                post.Order,
                post.PublishedAt,
                PostId = post.Id,
                TagId = tag.Id,
                tag.Title
            })
            .OrderBy(item => item.Order)
            .ThenByDescending(item => item.PublishedAt)
            .ThenBy(item => item.PostId)
            .ThenBy(item => item.TagId)
            .Select(item => item.Title)
            .ToListAsync(cancellationToken);

        return titles.Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(title => title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private IQueryable<PostDb> VisibleBlogPosts(string? tag = null)
    {
        var blog = _lazyBlog.Value ?? throw new InvalidOperationException($"Configured blog {_blogId.Id} cannot be found");

        var posts = _context.Posts.Where(post => post.Blog == blog && BlogFeedStates.Contains(post.ShowState));

        return tag == null ? posts : posts.Where(post => post.PostTags.Any(postTag => postTag.Title == tag));
    }

    /// <summary>
    /// Retrieves a post with the specified unique identifier for the current blog, including its header image.
    /// </summary>
    /// <param name="id">The unique identifier of the post to retrieve.</param>
    /// <param name="cancellationToken">The token used to cancel the query.</param>
    /// <returns>A <see cref="Post"/> object representing the post with the specified identifier, or <see langword="null"/> if no
    /// matching post is found.</returns>
    public async Task<Post?> PostAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var blogId = _blogId.Id;
        var result = await _context.Posts
            .Include(x => x.HeaderImage)
            .Include(x => x.PostTags)
            .SingleOrDefaultAsync(x => x.Blog.UniqueId == blogId && x.UniqueId == id, cancellationToken);

        return result?.ToModel();
    }

    /// <summary>
    /// Retrieves all posts in the current blog that are configured to appear in the menu.
    /// </summary>
    /// <returns>An enumerable collection of posts that are marked to be shown in the menu, ordered by their display order and
    /// publication date.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the configured blog cannot be found.</exception>
    public IEnumerable<Post> PostsInMenu()
    {
        if (_lazyBlog.Value == null)
            throw new InvalidOperationException($"Configured blog {_blogId.Id} cannot be found");

        return _context
            .Posts
            .Include(x => x.PostTags)
            .Where(x => x.Blog == _lazyBlog.Value && (x.ShowState == ShowStateDb.Menu || x.ShowState == ShowStateDb.BlogAndMenu || x.ShowState == ShowStateDb.LinkAndMenu))
            .OrderBy(x => x.Order).ThenByDescending(x => x.PublishedAt)
            .Select(x => x.ToModel()).ToArray();
    }

    /// <summary>
    /// Retrieves the collection of posts that are configured to appear in the footer for the current blog.
    /// </summary>
    /// <returns>An enumerable collection of <see cref="Post"/> objects that are displayed in the footer. The collection is
    /// ordered by the post's display order and publication date.</returns>
    /// <exception cref="InvalidOperationException">Thrown if the configured blog cannot be found.</exception>
    public IEnumerable<Post> PostsInFooter()
    {
        if (_lazyBlog.Value == null)
            throw new InvalidOperationException($"Configured blog {_blogId.Id} cannot be found");

        return _context
            .Posts
            .Include(x => x.PostTags)
            .Where(x => x.Blog == _lazyBlog.Value && (x.ShowState == ShowStateDb.Footer || x.ShowState == ShowStateDb.BlogAndFooter || x.ShowState == ShowStateDb.LinkAndFooter))
            .OrderBy(x => x.Order).ThenByDescending(x => x.PublishedAt)
            .Select(x => x.ToModel()).ToArray();
    }

    /// <summary>
    /// Asynchronously retrieves the image associated with the specified unique identifier for the current blog.
    /// </summary>
    /// <param name="imageId"></param>
    /// <returns>A <see cref="PostImage"/> object representing the image if found; otherwise, <see langword="null"/>.</returns>
    public async Task<PostImage?> PostImageAsync(Guid imageId, CancellationToken cancellationToken = default)
    {
        var blogId = _blogId.Id;
        var image = await _context.PostImages.SingleOrDefaultAsync(
            image => image.UniqueId == imageId && image.Blog.UniqueId == blogId, cancellationToken);
        return image?.ToModel();
    }

    public async Task<Blog?> GetEntireBlog(CancellationToken cancellationToken = default)
    {
        var blogId = _blogId.Id;
        var result = await _context.Blogs
            .AsSplitQuery()
            .Include(x => x.Posts)
                .ThenInclude(h => h.HeaderImage)
            .Include(x => x.Posts)
                .ThenInclude(h => h.PostTags)
            .Include(x => x.PostImages)
            .OrderBy(blog => blog.Id)
            .FirstOrDefaultAsync(blog => blog.UniqueId == blogId, cancellationToken);
        return result?.ToModel();
    }

    public IList<PostImage> GetAllImages()
    {
        var result = _context.PostImages
            .Where(x => x.Blog == _lazyBlog.Value)
            .OrderByDescending(x => x.UpdatedAt);

        return result.Select(x => x.ToModel()).ToList();
    }

    public Task<List<PostImageOption>> GetImageOptionsAsync(CancellationToken cancellationToken) => _context.PostImages
        .Where(image => image.Blog == _lazyBlog.Value)
        .OrderBy(image => image.Name)
        .Select(image => new PostImageOption(image.UniqueId, image.Name, image.AltText))
        .ToListAsync(cancellationToken);

    public async Task<IEnumerable<Post>> GetAllPosts(CancellationToken cancellationToken = default)
    {
        var blogId = _blogId.Id;
        return await _context.Posts
            .Include(post => post.HeaderImage)
            .Include(post => post.PostTags)
            .Where(post => post.Blog.UniqueId == blogId)
            .OrderBy(post => post.Order).ThenByDescending(post => post.PublishedAt)
            .Select(post => post.ToModel())
            .ToArrayAsync(cancellationToken);
    }

    public Task<IEnumerable<PostImage>> GetPostImagesUsedInPosts(params Post[] posts) =>
        GetPostImagesUsedInPostsAsync(posts, CancellationToken.None);

    public async Task<IEnumerable<PostImage>> GetPostImagesUsedInPostsAsync(
        IEnumerable<Post> posts, CancellationToken cancellationToken)
    {
        var result = new List<PostImage>();
        var blogId = _blogId.Id;
        foreach (var post in posts)
        {
            var imageIds = ImageReferencePattern.Matches(post.MdContent ?? string.Empty)
                .Concat(ImageReferencePattern.Matches(post.MdPreview))
                .Select(match => Guid.Parse(match.Groups[1].Value))
                .Distinct()
                .ToArray();

            if (imageIds.Length == 0)
                continue;

            var images = await _context.PostImages
                .Where(image => image.Blog.UniqueId == blogId && imageIds.Contains(image.UniqueId))
                .ToListAsync(cancellationToken);
            var imagesById = images.ToLookup(image => image.UniqueId);
            foreach (var id in imageIds)
            {
                if (imagesById[id].FirstOrDefault() is { } image)
                    result.Add(image.ToModel());
            }
        }

        return result;
    }
}

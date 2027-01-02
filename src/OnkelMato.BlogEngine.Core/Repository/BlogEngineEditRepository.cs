using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Service;
using System.Data.Common;

namespace OnkelMato.BlogEngine.Core.Repository;

public class BlogEngineEditRepository
{
    private readonly BlogEngineContext _context;
    private readonly IBlogIdProvider _blogId;
    private readonly Lazy<BlogDb?> _lazyBlog;

    public BlogEngineEditRepository(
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

    public Blog Blog => _lazyBlog.Value?.ToModel() ?? throw new InvalidOperationException("Blog not found");

    public async Task<bool> UpdateBlog(string title, string? description, string? css)
    {
        var blogUid = _blogId.Id;
        var dbBlog = await _context.Blogs.FirstOrDefaultAsync(m => m.UniqueId == blogUid);
        if (dbBlog == null) return false;

        dbBlog.Title = title;
        dbBlog.Description = description;
        dbBlog.UpdatedAt = DateTime.Now;
        dbBlog.CSS = css;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbException)
        {
            if (!_context.Blogs.Any(e => e.UniqueId == blogUid))
            {
                return false;
            }
            else
            {
                throw;
            }
        }

        return true;
    }

    public async Task Delete(Post post)
    {
        var entity = await _context.Posts.SingleAsync(x => x.Blog == _lazyBlog.Value && x.UniqueId == post.UniqueId);
        _context.Posts.Remove(entity);
        await _context.SaveChangesAsync();
    }

    public async Task Delete(PostImage postImage)
    {
        var entity = await _context.PostImages.SingleAsync(x => x.Blog == _lazyBlog.Value && x.UniqueId == postImage.UniqueId);
        _context.PostImages.Remove(entity);
        await _context.SaveChangesAsync();
    }

    public async Task<RepositoryResult<PostImage>> DeleteImage(PostImage postImage)
    {
        try
        {
            await Delete(postImage);
            return RepositoryResult<PostImage>.Success(postImage);
        }
        catch (DbUpdateException)
        {
            return RepositoryResult<PostImage>.Failure("Image is still referenced by a post.");
        }
    }

    public async Task<RepositoryResult<PostImage>> UpdateImage(PostImage postImage)
    {
        var entity = await _context.PostImages.SingleOrDefaultAsync(x => x.UniqueId == postImage.UniqueId && x.Blog == _lazyBlog.Value);
        if (entity == null) return RepositoryResult<PostImage>.Failure($"Cannot find image with id {postImage.UniqueId}");

        entity.AltText = postImage.AltText;
        entity.IsPublished = postImage.IsPublished;
        entity.Name = postImage.Name;
        entity.UpdatedAt = DateTime.Now;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbException e)
        {
            return RepositoryResult<PostImage>.Failure($"Cannot save image with id {postImage.UniqueId}: {e.Message}");
        }

        return RepositoryResult<PostImage>.Success(postImage);
    }

    public async Task<RepositoryResult<PostImage>> AddImage(PostImage model)
    {
        var entity = new PostImageDb()
        {
            Blog = _lazyBlog.Value ?? throw new InvalidOperationException("Blog not found"),
            UniqueId = Guid.NewGuid(),
            Image = model.Image,
            Name = model.Name,
            ContentType = model.ContentType,
            AltText = model.AltText,
            IsPublished = model.IsPublished,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };

        _context.PostImages.Add(entity);
        await _context.SaveChangesAsync();

        model.UniqueId = entity.UniqueId;
        model.CreatedAt = entity.CreatedAt;
        model.UpdatedAt = entity.UpdatedAt;
        return RepositoryResult<PostImage>.Success(model);
    }

    public async Task<RepositoryResult<Post>> UpdatePost(Post post, CancellationToken cancellationToken = default)
    {
        var blogId = _blogId.Id;
        var dbPost = await _context.Posts
            .Include(post => post.Blog)
            .Include(x=> x.HeaderImage)
            .Include(x => x.PostTags)
            .SingleOrDefaultAsync(m => m.UniqueId == post.UniqueId && m.Blog.UniqueId == blogId, cancellationToken);
        if (dbPost is null)
            return RepositoryResult<Post>.Failure($"Post {post.UniqueId} no longer exists.");

        var dbImage = post.HeaderImage != null
            ? await _context.PostImages.SingleOrDefaultAsync(m => m.UniqueId == post.HeaderImage.UniqueId && m.Blog.UniqueId == blogId, cancellationToken)
            : null;
        if (post.HeaderImage is not null && dbImage is null)
            return RepositoryResult<Post>.Failure("The header image no longer exists.");

        dbPost.MdContent = post.MdContent;
        dbPost.Title = post.Title;
        dbPost.Order = post.Order;
        dbPost.PublishedAt = post.PublishedAt;
        dbPost.UpdatedAt = DateTime.Now;
        dbPost.HeaderImage = dbImage;
        dbPost.ShowState = post.ShowState.FromModel();
        dbPost.MdPreview = post.MdPreview;

        // todo not the best solution but works

        // check dbPost.PostTags with post.Tags and add new and remove missing
        dbPost.PostTags.Clear();
        dbPost.PostTags.AddRange(post.PostTags.Distinct().Select(x => new PostTagDb()
        {
            Blog = dbPost.Blog,
            Post = dbPost,
            Title = x
        }));

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateTitle(exception))
        {
            return RepositoryResult<Post>.Failure("A post with this title already exists in this blog.");
        }

        post.UpdatedAt = dbPost.UpdatedAt;
        return RepositoryResult<Post>.Success(post);
    }

    public async Task<RepositoryResult<Post>> AddPost(Post post, CancellationToken cancellationToken = default)
    {
        var blogId = _blogId.Id;
        var blog = await _context.Blogs.FirstOrDefaultAsync(b => b.UniqueId == blogId, cancellationToken)
            ?? throw new InvalidOperationException("Blog not found.");
        var dbImage = post.HeaderImage != null
            ? await _context.PostImages.SingleOrDefaultAsync(m => m.UniqueId == post.HeaderImage.UniqueId && m.Blog == blog, cancellationToken)
            : null;

        if (post.HeaderImage is not null && dbImage is null)
            return RepositoryResult<Post>.Failure("The header image no longer exists.");

        var dbPost = _context.Posts.Add(new PostDb()
        {
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
            UniqueId = Guid.NewGuid(),
            Blog = blog,
            HeaderImage = dbImage,
            MdContent = post.MdContent,
            PublishedAt = post.PublishedAt,
            Title = post.Title,
            Order = post.Order,
            ShowState = post.ShowState.FromModel(),
            MdPreview = post.MdPreview,
        });
        dbPost.Entity.PostTags = post.PostTags
            .Distinct().Select(x => new PostTagDb() { Post = dbPost.Entity, Blog = blog, Title = x }).ToList();

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateTitle(exception))
        {
            return RepositoryResult<Post>.Failure("A post with this title already exists in this blog.");
        }

        post.UniqueId = dbPost.Entity.UniqueId;
        post.CreatedAt = dbPost.Entity.CreatedAt;
        post.UpdatedAt = dbPost.Entity.UpdatedAt;
        return RepositoryResult<Post>.Success(post);
    }

    private static bool IsDuplicateTitle(DbUpdateException exception) => exception.InnerException switch
    {
        SqliteException { SqliteExtendedErrorCode: 2067 } => true, // SQLITE_CONSTRAINT_UNIQUE
        SqlException { Number: 2601 or 2627 } => true,
        _ => false
    };
}

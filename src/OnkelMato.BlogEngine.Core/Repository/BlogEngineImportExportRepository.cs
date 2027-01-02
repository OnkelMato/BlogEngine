using Microsoft.EntityFrameworkCore;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository.Model;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Repository;

public class BlogEngineImportExportRepository
{
    private readonly BlogEngineContext _context;
    private readonly IBlogIdProvider _blogId;

    public BlogEngineImportExportRepository(
        BlogEngineContext context,
        IBlogIdProvider blogId)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _blogId = blogId;
    }

    public Blog Blog => _context.Blogs.First(blog => blog.UniqueId == _blogId.Id).ToModel();

    private async Task<BlogDb> FindBlogAsync() =>
        await _context.Blogs.FirstOrDefaultAsync(blog => blog.UniqueId == _blogId.Id)
        ?? throw new InvalidOperationException("Blog not found.");

    public Task ReplaceBlogAsync(BlogExportModel blogExport) =>
        RunImportTransactionAsync(_context, async () =>
        {
            await ClearBlog();
            // Flush deletions before importing so the export can reuse IDs and unique names.
            await _context.SaveChangesAsync();
            await DoImportBlog(blogExport);
        });

    internal static async Task RunImportTransactionAsync(BlogEngineContext context, Func<Task> import)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            await import();
            await transaction.CommitAsync();
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task DoImportBlog(BlogExportModel blogExport)
    {
        var blog = await FindBlogAsync();
        var blogNameExists = await _context.Blogs.AnyAsync(x => x.Title == blogExport.Title && x.UniqueId != blog.UniqueId);
        var blogAlternateName = $"{blogExport.Title} ({_blogId.Id})";

        // in case only a post or image was exported, the export values will be null.
        if (blogExport.IsFullExport)
        {
            blog.Title = blogNameExists ? blogAlternateName : (blogExport.Title ?? blog.Title);
            blog.Description = blogExport.Description;
            blog.UpdatedAt = DateTime.Now;
            blog.CreatedAt = blogExport.CreatedAt;
        }

        foreach (var postImage in blogExport.PostImages)
            DoImportPostImage(blog, postImage);

        foreach (var post in blogExport.Posts)
            DoImportPost(blog, post);

        await _context.SaveChangesAsync();
    }

    private void DoImportPost(BlogDb blog, BlogExportModel.PostExportModel postExport)
    {
        var postEntity = _context.Posts.Include(x => x.PostTags).SingleOrDefault(x => x.UniqueId == postExport.UniqueId && x.Blog == blog);
        var headerImage = _context.PostImages.Local.SingleOrDefault(x => x.UniqueId == postExport.HeaderImage && x.Blog == blog)
                          ?? _context.PostImages.SingleOrDefault(x => x.UniqueId == postExport.HeaderImage && x.Blog == blog);
        if (postEntity is null)
        {
            postEntity = new PostDb()
            {
                UniqueId = postExport.UniqueId,
                Blog = blog,
                HeaderImage = headerImage,
                MdContent = postExport.MdContent,
                Title = postExport.Title,
                UpdatedAt = DateTime.Now,
                ShowState = (ShowStateDb)postExport.ShowState,
                MdPreview = postExport.MdPreview,
                Order = postExport.Order,
                CreatedAt = postExport.CreatedAt,
                PublishedAt = postExport.PublishedAt
            };
            _context.Posts.Add(postEntity);
        }
        else
        {
            postEntity.Blog = blog;
            postEntity.HeaderImage = headerImage;
            postEntity.MdContent = postExport.MdContent;
            postEntity.Title = postExport.Title;
            postEntity.UpdatedAt = DateTime.Now;
            postEntity.ShowState = (ShowStateDb)postExport.ShowState;
            postEntity.MdPreview = postExport.MdPreview;
            postEntity.CreatedAt = postExport.CreatedAt;
            postEntity.PublishedAt = (postExport.PublishedAt == DateTime.MinValue) ? postExport.CreatedAt : postExport.PublishedAt;
            _context.Posts.Update(postEntity);
        }

        postEntity.PostTags.Clear();
        postEntity.PostTags.AddRange(postExport.PostTags.Distinct(StringComparer.OrdinalIgnoreCase).Select(tag => new PostTagDb
        {
            Blog = blog,
            Post = postEntity,
            Title = tag
        }));
    }

    private void DoImportPostImage(BlogDb blog, BlogExportModel.PostImageExportModel postImageExport)
    {
        var postImageEntity = _context.PostImages.SingleOrDefault(x => x.UniqueId == postImageExport.UniqueId && x.Blog == blog);
        if (postImageEntity is null)
        {
            postImageEntity = new PostImageDb()
            {
                UniqueId = postImageExport.UniqueId,
                Blog = blog,
                AltText = postImageExport.AltText,
                ContentType = postImageExport.ContentType,
                Name = postImageExport.Name,
                Image = postImageExport.Image,
                IsPublished = postImageExport.IsPublished,
                UpdatedAt = postImageExport.UpdatedAt,
                CreatedAt = postImageExport.CreatedAt
            };
            _context.PostImages.Add(postImageEntity);
        }
        else
        {
            postImageEntity.Blog = blog;
            postImageEntity.AltText = postImageExport.AltText;
            postImageEntity.ContentType = postImageExport.ContentType;
            postImageEntity.Name = postImageExport.Name;
            postImageEntity.Image = postImageExport.Image;
            postImageEntity.IsPublished = postImageExport.IsPublished;
            postImageEntity.UpdatedAt = postImageExport.UpdatedAt;
            postImageEntity.CreatedAt = postImageExport.CreatedAt;
            _context.PostImages.Update(postImageEntity);
        }
    }

    public async Task ClearBlog()
    {
        var blog = await FindBlogAsync();
        var tags = await _context.PostTags.Where(tag => tag.Blog == blog).ToListAsync();
        var posts = await _context.Posts.Where(post => post.Blog == blog).ToListAsync();
        var images = await _context.PostImages.Where(image => image.Blog == blog).ToListAsync();
        _context.PostTags.RemoveRange(tags);
        _context.Posts.RemoveRange(posts);
        _context.PostImages.RemoveRange(images);
    }
}

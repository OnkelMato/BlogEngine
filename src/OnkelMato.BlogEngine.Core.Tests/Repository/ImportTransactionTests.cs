using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Repository;

public sealed class ImportTransactionTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task FailedImport_PreservesExistingBlogAndDoesNotLeaveANewBlog(bool importAsNew)
    {
        await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var blog = new BlogDb { UniqueId = Guid.NewGuid(), Title = "Original blog" };
        db.Posts.Add(new PostDb { UniqueId = Guid.NewGuid(), Blog = blog, Title = "Original post", MdPreview = "Before" });
        await db.SaveChangesAsync();

        var provider = new StaticBlogIdProvider(blog.UniqueId);
        var management = new BlogEngineMgmtRepository(db, provider);
        var repository = new BlogEngineImportExportRepository(db, provider);
        var export = new BlogExportModel
        {
            IsFullExport = true,
            Title = "Imported blog",
            Posts =
            [
                new() { UniqueId = Guid.NewGuid(), Title = "Duplicate", MdPreview = "First" },
                new() { UniqueId = Guid.NewGuid(), Title = "Duplicate", MdPreview = "Second" }
            ]
        };

        Func<Task> import = importAsNew
            ? () => management.DoImportAsNewBlog(export)
            : () => repository.ReplaceBlogAsync(export);

        await import.Should().ThrowAsync<DbUpdateException>();
        (await db.Blogs.AsNoTracking().Select(item => item.Title).ToListAsync()).Should().Equal("Original blog");
        (await db.Posts.AsNoTracking().Select(post => post.Title).ToListAsync()).Should().Equal("Original post");

        // Retry in the same scope with corrected data.
        export.Posts.RemoveAt(1);
        await import();
        if (importAsNew)
        {
            (await db.Blogs.Select(item => item.Title).ToListAsync())
                .Should().BeEquivalentTo(["Original blog", "Imported blog"]);
            (await db.Posts.Select(post => post.Title).ToListAsync()).Should().Contain("Original post");
        }
        else
        {
            (await db.Blogs.Select(item => item.Title).ToListAsync()).Should().Equal("Imported blog");
            (await db.Posts.Select(post => post.Title).ToListAsync()).Should().Equal("Duplicate");
        }
    }
}

using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Repository;

public sealed class BlogEngineRepositoryFactory(BlogEngineContext context) : IBlogEngineRepositoryFactory
{
    public BlogEngineReadRepository Read(Guid blogId) =>
        new(context, new StaticBlogIdProvider(blogId));

    public BlogEngineEditRepository Edit(Guid blogId) =>
        new(context, new StaticBlogIdProvider(blogId));

    public BlogEngineImportExportRepository ImportExport(Guid blogId) =>
        new(context, new StaticBlogIdProvider(blogId));
}

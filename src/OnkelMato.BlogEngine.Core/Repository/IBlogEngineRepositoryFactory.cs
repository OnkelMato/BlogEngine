namespace OnkelMato.BlogEngine.Core.Repository;

/// <summary>
/// Creates blog-scoped repositories for requests that identify a blog explicitly.
/// </summary>
public interface IBlogEngineRepositoryFactory
{
    BlogEngineReadRepository Read(Guid blogId);
    BlogEngineEditRepository Edit(Guid blogId);
    BlogEngineImportExportRepository ImportExport(Guid blogId);
}

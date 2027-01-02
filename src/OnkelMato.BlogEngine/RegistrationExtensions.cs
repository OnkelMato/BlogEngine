using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine;

public static class RegistrationExtensions
{
    public static WebApplicationBuilder AddRssFeed(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<IBlogEngineRssProvider, BlogEngineRssProvider>();
        return builder;
    }

    public static WebApplicationBuilder AddBlogEngine(this WebApplicationBuilder builder)
    {
        builder.Services.AddRazorPages().AddApplicationPart(typeof(RegistrationExtensions).Assembly);
        builder.Services.AddControllers().AddApplicationPart(typeof(RegistrationExtensions).Assembly);

        // Add services to the container.
        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ??
                               throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        var databaseProvider = builder.Configuration.GetConnectionString("DefaultProvider") ?? "mssql";
        var useBlogSelectorMiddleware = builder.Configuration.GetValue<bool>("Blog:EnableBlogSelection");

        if (string.Compare(databaseProvider, "mssql", StringComparison.InvariantCultureIgnoreCase) == 0)
        {
            builder.Services
                .AddDbContext<BlogEngineContext>(options =>
                    options.UseSqlServer(connectionString));
            // here we need the concrete context because of automatic DCL script creation and deployment
            EnsureDatabase(new SqlServerBlogEngineContext(connectionString));
        }
        else if (string.Compare(databaseProvider, "sqlite", StringComparison.InvariantCultureIgnoreCase) == 0)
        {
            builder.Services
                .AddDbContext<BlogEngineContext>(options =>
                    options.UseSqlite(connectionString));
            // here we need the concrete context because of automatic DCL script creation and deployment
            EnsureDatabase(new SqliteBlogEngineContext(connectionString));
        }
        else
        {
            throw new InvalidOperationException($"Database provider '{databaseProvider}' is not supported.");
        }

        //builder.Services.AddDatabaseDeveloperPageExceptionFilter();

        builder.Services.Configure<BlogConfiguration>(builder.Configuration.GetSection("Blog"));
        builder.Services.Configure<ImportExportConfiguration>(builder.Configuration.GetSection("ImportExport"));

        builder.Services.AddScoped<BlogEngineReadRepository>(); // scoped because DbContext (dependency) is scoped
        builder.Services.AddScoped<BlogEngineEditRepository>(); // scoped because DbContext (dependency) is scoped
        builder.Services.AddScoped<BlogEngineMgmtRepository>(); // scoped because DbContext (dependency) is scoped
        builder.Services.AddScoped<BlogEngineImportExportRepository>(); // scoped because DbContext (dependency) is scoped
        builder.Services.AddScoped<IBlogEngineRepositoryFactory, BlogEngineRepositoryFactory>();
        builder.Services.AddScoped<PostWriter>();

        // by using a middleware which is only enabled when configured, it cannot be used accidentally
        if (useBlogSelectorMiddleware)
        // use the session based blog id provider that is maintained via middleware
        {
            builder.Services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromDays(10);
                options.Cookie.IsEssential = true;
            });
            builder.Services.AddScoped<IBlogIdProvider, SessionBlogIdProvider>();
        }
        else
            // use the configured blog id provider that reads from configuration
            builder.Services.AddScoped<IBlogIdProvider, ConfiguredBlogIdProvider>();


        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSession(options =>
        {
            options.IdleTimeout = TimeSpan.FromDays(10);
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
        });
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "RequestVerificationToken";
            options.Cookie.Expiration = TimeSpan.FromDays(10);
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });
        return builder;
    }

    /// <summary>
    /// Parameter must be the concrete type depending on database provider
    /// </summary>
    /// <param name="db"></param>
    public static void EnsureDatabase(BlogEngineContext db)
    {
        var missing = db.Database.GetPendingMigrations();
        if (missing.Any())
            db.Database.Migrate();
    }

    public static WebApplication EnsureDatabase(this WebApplication app)
    {
        // create database if not exists
        var s = app.Services.GetRequiredService<IServiceScopeFactory>().CreateScope();

        var db = s.ServiceProvider.GetRequiredService<BlogEngineContext>();
        var missing = db.Database.GetPendingMigrations();
        if (missing.Any())
            db.Database.Migrate();
        s.Dispose();

        app.EnsureBlog();

        return app;
    }

    public static WebApplication EnsureBlog(this WebApplication app)
    {
        app.UseSession();
        app.OverwriteEmptyBlogIdInSettings();

        using var scope = app.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<BlogEngineMgmtRepository>();
        var settings = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<BlogConfiguration>>().CurrentValue;
        var blogId = settings.BlogUniqueId!.Value;

        if (settings.EnableBlogSelection)
            app.UseBlogSelector();

        if (!repository.HasBlog(blogId))
            repository.CreateBlog(blogId).GetAwaiter().GetResult();

        return app;
    }
}

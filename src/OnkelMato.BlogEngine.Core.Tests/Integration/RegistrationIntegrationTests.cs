using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OnkelMato.BlogEngine;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class RegistrationIntegrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task BlogEngine_RegistersServicesAndInitializesSqlite(bool selectBlog)
    {
        var path = Path.Combine(Path.GetTempPath(), $"blogengine-registration-{Guid.NewGuid():N}.db");
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={path}",
                ["ConnectionStrings:DefaultProvider"] = "sqlite",
                ["Blog:EnableBlogSelection"] = selectBlog.ToString()
            });
            builder.AddBlogEngine().AddRssFeed();
            await using var app = builder.Build();
            using var scope = app.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<BlogEngineReadRepository>().Should().NotBeNull();
            scope.ServiceProvider.GetRequiredService<BlogEngineEditRepository>().Should().NotBeNull();
            scope.ServiceProvider.GetRequiredService<IBlogEngineRepositoryFactory>().Should().NotBeNull();
            scope.ServiceProvider.GetRequiredService<IBlogIdProvider>().Should().BeAssignableTo(selectBlog ? typeof(SessionBlogIdProvider) : typeof(ConfiguredBlogIdProvider));
            using var db = new SqliteBlogEngineContext($"Data Source={path}");
            (await db.Database.GetAppliedMigrationsAsync()).Should().ContainSingle();
            RegistrationExtensions.EnsureDatabase(db);
            (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Test]
    public void BlogEngine_RejectsMissingConnectionAndUnsupportedProvider()
    {
        var missing = WebApplication.CreateBuilder();
        missing.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = null });
        Action noConnection = () => missing.AddBlogEngine();
        noConnection.Should().Throw<InvalidOperationException>().WithMessage("Connection string 'DefaultConnection' not found.");
        var invalid = WebApplication.CreateBuilder();
        invalid.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = "unused", ["ConnectionStrings:DefaultProvider"] = "unknown" });
        Action unsupported = () => invalid.AddBlogEngine();
        unsupported.Should().Throw<InvalidOperationException>().WithMessage("Database provider 'unknown' is not supported.");
    }
}

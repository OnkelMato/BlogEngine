using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;

namespace OnkelMato.BlogEngine.Core.Tests.Integration;

[TestFixture]
public sealed class MigrationIntegrationTests
{
    [Test]
    public async Task SqliteMigrations_CreateSchemaAndCanBeAppliedAgain()
    {
        await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        await db.Database.OpenConnectionAsync();
        await db.Database.MigrateAsync();
        (await db.Database.GetAppliedMigrationsAsync()).Should().ContainSingle();
        db.Blogs.Add(new BlogDb { UniqueId = Guid.NewGuid(), Title = "Migrated", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await db.Database.MigrateAsync();
        (await db.Blogs.SingleAsync()).Title.Should().Be("Migrated");
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }

    [Test]
    public void SqlServerMigrations_GenerateIdempotentSchemaScript()
    {
        using var db = new SqlServerBlogEngineContext("Server=localhost;Database=BlogEngineTest;User Id=unused;Password=unused;TrustServerCertificate=True");
        var script = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        script.Should().Contain("__EFMigrationsHistory").And.Contain("CREATE TABLE [Blog]").And.Contain("CREATE TABLE [Post]").And.Contain("CREATE TABLE [PostImage]").And.Contain("CREATE TABLE [PostTag]");
    }

    [Test]
    public void SqliteMigrations_GenerateSchemaScript()
    {
        using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        var script = db.GetService<IMigrator>().GenerateScript();
        script.Should().Contain("__EFMigrationsHistory").And.Contain("CREATE TABLE \"Blog\"").And.Contain("CREATE TABLE \"Post\"").And.Contain("CREATE TABLE \"PostImage\"").And.Contain("CREATE TABLE \"PostTag\"");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MigrationSnapshot_ContainsAllPersistedEntities(bool sqlServer)
    {
        using BlogEngineContext db = sqlServer
            ? new SqlServerBlogEngineContext("Server=localhost;Database=Test;User Id=unused;Password=unused;TrustServerCertificate=True")
            : new SqliteBlogEngineContext("Data Source=:memory:");
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot;
        snapshot.Should().NotBeNull();
        snapshot!.Model.GetEntityTypes().Select(entity => entity.GetTableName()).Should().Contain(new[] { "Blog", "Post", "PostImage", "PostTag" });
    }
}

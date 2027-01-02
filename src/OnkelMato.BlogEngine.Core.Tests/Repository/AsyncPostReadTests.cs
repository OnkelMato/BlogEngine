using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Core.Tests.Repository;

public sealed class AsyncPostReadTests
{
    [Test]
    public async Task PostQueries_HonorCancellation()
    {
        await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var reader = new BlogEngineReadRepository(db, new StaticBlogIdProvider(Guid.NewGuid()));
        var cancellationToken = new CancellationToken(canceled: true);

        await FluentActions.Awaiting(() => reader.GetAllPosts(cancellationToken))
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => reader.PostAsync(Guid.NewGuid(), cancellationToken))
            .Should().ThrowAsync<OperationCanceledException>();
    }
}

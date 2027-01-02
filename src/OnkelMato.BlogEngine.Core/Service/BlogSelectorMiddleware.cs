using Microsoft.Extensions.Options;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Repository;

namespace OnkelMato.BlogEngine.Core.Service;

public static class BlogSelectorMiddleware
{
    public static WebApplication UseBlogSelector(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var settings = context.RequestServices.GetRequiredService<IOptionsMonitor<BlogConfiguration>>().CurrentValue;
            var cancellationToken = context.RequestAborted;
            var session = context.Session;
            await session.LoadAsync(cancellationToken);

            Guid.TryParse(session.GetString("blogid"), out var blogId);
            if (context.Request.Query.TryGetValue("blogid", out var requestedId) &&
                Guid.TryParse(requestedId, out var selectedId) && selectedId != Guid.Empty)
            {
                blogId = selectedId;
            }

            if (blogId == Guid.Empty)
                blogId = settings.BlogUniqueId!.Value;

            session.SetString("blogid", blogId.ToString());

            if (settings.AllowBlogCreation)
            {
                var repository = context.RequestServices.GetRequiredService<BlogEngineMgmtRepository>();
                if (!await repository.HasBlogAsync(blogId, cancellationToken))
                    await repository.CreateBlog(blogId, cancellationToken);
            }

            await next(context);
        });

        return app;
    }
}

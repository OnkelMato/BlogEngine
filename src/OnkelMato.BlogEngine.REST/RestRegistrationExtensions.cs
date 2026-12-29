using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using System.IO;

namespace OnkelMato.BlogEngine.REST;

public static class RestRegistrationExtensions
{
    public static IServiceCollection AddBlogEngineRest(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(BlogRestController).Assembly);
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Blog Engine REST API",
                Version = "v1",
                Description = "REST API for reading and managing blogs, posts, tags, and images. Public reads require REST to be enabled. Administrative operations also require administration to be enabled. JSON import and export are controlled by their respective ImportExport settings."
            });

            var xmlFile = $"{typeof(BlogRestController).Assembly.GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
            if (File.Exists(xmlPath))
                options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
        });
        return services;
    }

    public static IEndpointRouteBuilder MapBlogEngineRest(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapControllers();
        return endpoints;
    }
}

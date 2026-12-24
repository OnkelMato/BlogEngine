using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace OnkelMato.BlogEngine.REST;

public static class RestRegistrationExtensions
{
    public static IServiceCollection AddBlogEngineRest(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(BlogRestController).Assembly);
        return services;
    }

    public static IEndpointRouteBuilder MapBlogEngineRest(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapControllers();
        return endpoints;
    }
}

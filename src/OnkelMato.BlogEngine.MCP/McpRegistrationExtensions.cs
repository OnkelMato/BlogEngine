using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Server;

namespace OnkelMato.BlogEngine.MCP;

public static class McpRegistrationExtensions
{
    public static IServiceCollection AddBlogEngineMcp(this IServiceCollection services)
    {
        services.AddMcpServer()
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<BlogEngineMcpTools>()
            .WithResources<BlogEngineMcpResources>();
        return services;
    }

    public static IEndpointRouteBuilder MapBlogEngineMcp(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMcp("/mcp");
        return endpoints;
    }
}

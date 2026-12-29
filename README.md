# Onkel Mato Blog Engine

ASP.NET Core blog engine with Razor Pages, SQLite or SQL Server storage, an optional REST API, and an optional MCP server.

## Projects

| Project | Purpose |
| --- | --- |
| `OnkelMato.BlogEngine.Core` | Models, database, repositories, and shared services |
| `OnkelMato.BlogEngine` | Administration pages and engine registration |
| `OnkelMato.BlogEngine.REST` | Blog REST endpoints |
| `OnkelMato.BlogEngine.MCP` | MCP tools, resources, and Streamable HTTP registration |
| `OnkelMato.BlogEngine.Web` | Runnable website that composes the projects |
| `OnkelMato.BlogEngine.Signing` | Utility for signing export files |

## Run locally

Requires the .NET 10 SDK. From the repository root:

```sh
dotnet run --project src/OnkelMato.BlogEngine.Web
```

The Web project uses SQLite by default and creates its database through migrations. The Development settings enable administration and import/export features; use this only on a trusted local machine.

When `Blog:EnableRestEndpoints` is enabled, the REST API's interactive Swagger UI is available at `/swagger`, with the OpenAPI document at `/swagger/v1/swagger.json`.

## Configuration and access

REST and MCP are disabled by default. Enable them independently with `Blog:EnableRestEndpoints` and `Blog:EnableMcpServer`. `Blog:AllowAdministration` enables editing through admin pages and write operations through REST/MCP. There is no built-in user authentication. Import/export pages are controlled separately by `ImportExport` settings, so protect any enabled instance at a trusted network boundary.

## Documentation

- [Application configuration](docs/configuration.md)
- [Docker deployment](docs/docker.md)
- [REST API and MCP](docs/rest-and-mcp.md)
- [Markdown and GitHub Gist embeds](docs/markdown.md)
- [Import, export, and signing certificates](docs/import-export.md)

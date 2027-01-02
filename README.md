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

Requires the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0). `global.json` selects a stable .NET 11 SDK (11.0.100 or later in the 11.0 release). From the repository root:

```sh
dotnet run --project src/OnkelMato.BlogEngine.Web
```

Build and test the full solution with:

```sh
dotnet restore src/OnkelMato.BlogEngine.sln
dotnet build src/OnkelMato.BlogEngine.sln --configuration Release --no-restore
dotnet test src/OnkelMato.BlogEngine.sln --configuration Release --no-build --no-restore
```

Entity Framework Core and the local `dotnet-ef` tool use version 11.0.1. To use the migration tool, run `dotnet tool restore` from `src/OnkelMato.BlogEngine.Web`, then invoke `dotnet ef` from that directory.

For example, generate SQL for the existing SQLite migrations without applying them:

```sh
cd src/OnkelMato.BlogEngine.Web
dotnet tool restore
dotnet ef migrations script --project ../OnkelMato.BlogEngine.Core --context SqliteBlogEngineContext
```

The Web project uses SQLite by default and creates its database through migrations. The Development settings enable administration and import/export features; use this only on a trusted local machine.

When `Blog:EnableRestEndpoints` is enabled, the REST API's interactive Swagger UI is available at `/swagger`, with the OpenAPI document at `/swagger/v1/swagger.json`.

## Configuration and access

REST and MCP are disabled by default. Enable them independently with `Blog:EnableRestEndpoints` and `Blog:EnableMcpServer`. `Blog:AllowAdministration` enables editing through admin pages and write operations through REST/MCP. There is no built-in user authentication. Import/export pages are controlled separately by `ImportExport` settings, so protect any enabled instance at a trusted network boundary.

## Documentation

Browse the [Blog Engine Wiki](https://github.com/OnkelMato/BlogEngine/wiki/).

- [Application configuration](https://github.com/OnkelMato/BlogEngine/wiki/Configuration-Settings)
- [Docker deployment](https://github.com/OnkelMato/BlogEngine/wiki/Start-as-Docker-Container)
- [REST API and MCP](https://github.com/OnkelMato/BlogEngine/wiki/REST-API-and-MCP)
- [Markdown and GitHub Gist embeds](https://github.com/OnkelMato/BlogEngine/wiki/Markdown-in-Posts)
- [Import, export, and signing certificates](https://github.com/OnkelMato/BlogEngine/wiki/Import-Export-Concept)
- [Build pipeline proposal](https://github.com/OnkelMato/BlogEngine/wiki/Build-Pipeline-Proposal)

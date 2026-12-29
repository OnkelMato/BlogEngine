# Application configuration

The running application is hosted by `src/OnkelMato.BlogEngine.Web`. Its base settings are in [appsettings.json](../src/OnkelMato.BlogEngine.Web/appsettings.json); local development overrides are in [appsettings.Development.json](../src/OnkelMato.BlogEngine.Web/appsettings.Development.json).

ASP.NET Core loads `appsettings.json`, then `appsettings.{Environment}.json`, then environment variables and other configured providers. Later providers override earlier values. Set `ASPNETCORE_ENVIRONMENT=Development` to load the Development file. Environment variable names replace `:` with `__`, for example `Blog:AllowAdministration` becomes `Blog__AllowAdministration`. Keep passwords, shared secrets, and private-key paths in deployment secrets or user secrets rather than committed settings.

The checked-in Development configuration enables administration and disables certificate validation for imports. Use it only on a trusted development machine; do not deploy it as a production configuration.

## Database and host settings

| Key | Meaning |
| --- | --- |
| `ConnectionStrings:DefaultProvider` | Database provider name. Supported values are `sqlite` and `mssql` (case-insensitive). The application defaults to `mssql` if this key is omitted. |
| `ConnectionStrings:DefaultConnection` | Required connection string for the selected provider. Migrations are applied during startup. |
| `AllowedHosts` | ASP.NET Core host filtering value. Set this to the public host names for a deployed site instead of `*`. |
| `Logging:LogLevel:Default` | Default minimum log level. |
| `Logging:LogLevel:Microsoft.AspNetCore` | Minimum log level for ASP.NET Core categories. |
| `DetailedErrors` | Enables detailed host errors when supported by the active hosting environment. Keep it enabled only for development. |

SQLite example:

```json
{
  "ConnectionStrings": {
    "DefaultProvider": "sqlite",
    "DefaultConnection": "Data Source=/data/blogs.db;"
  }
}
```

SQL Server example:

```json
{
  "ConnectionStrings": {
    "DefaultProvider": "mssql",
    "DefaultConnection": "Server=localhost;Database=BlogEngine;Trusted_Connection=True;TrustServerCertificate=True"
  }
}
```

The connection strings commented out in `appsettings.Development.json` are examples only; JSON comments are ignored and those examples are not active settings.

## System settings

| Key | Meaning |
| --- | --- |
| `SystemConfig:DataProtectionKeysPath` | Optional writable directory for persistent ASP.NET Core Data Protection keys. Persist this directory across restarts and share it between instances that need to read the same protected data. When unset or unusable, the application falls back to the framework's default key storage. |
| `SystemConfig:SearchServerUrl` | Reserved setting. The current application code does not use this value. |

## Markdown and GitHub Gist defaults

| Key | Meaning |
| --- | --- |
| `Markdown:GitHubGist:User` | Optional default GitHub username placed in the Gist insertion dialog. |
| `Markdown:GitHubGist:GistId` | Optional default Gist ID placed in the dialog. |

These values only prefill the dialog in the post Markdown editor; they do not insert an embed automatically. The editor still requires a Gist ID and filename before inserting the directive. The username may be left blank. A filename must identify a file in the public Gist.

```json
{
  "Markdown": {
    "GitHubGist": {
      "User": "octocat",
      "GistId": "0123456789abcdef0123456789abcdef"
    }
  }
}
```

## Blog settings

These settings bind to the `Blog` section and apply to the selected blog.

| Key | Shipped default | Meaning |
| --- | --- | --- |
| `Blog:BlogUniqueId` | `null` | GUID identifying the blog. Set it to pin the instance to a blog. If unset, startup uses the first existing blog ID or generates one and creates a blog when the database is empty. |
| `Blog:EnableBlogSelection` | `false` | Enables session-based blog selection. When enabled, the visitor's selected blog is stored in the session. |
| `Blog:Language` | `de-DE` | Locale value used for SEO locale metadata. |
| `Blog:AllowAdministration` | `false` | Enables post, image, and related administration routes, including REST/MCP editing operations. This is a feature switch, not authentication: the application has no built-in user login. Protect enabled administration with a trusted network or an authenticated reverse proxy. |
| `Blog:AllowBlogCreation` | `false` | Allows creating a blog through the blog selector/administration flow. |
| `Blog:AllowBlogDeletion` | `false` | Allows deleting a blog through blog administration. |
| `Blog:PostsPerPage` | `15` | Number of posts shown per index page. Must be greater than zero. |
| `Blog:EnableRssFeed` | `true` | Enables the RSS feed endpoint. |
| `Blog:EnableRestEndpoints` | `false` | Enables the REST endpoints and their Swagger UI/documentation endpoint. |
| `Blog:EnableMcpServer` | `false` | Registers and maps the MCP server endpoint. |

For a multi-blog database, set the ID to choose a default blog or enable blog selection so visitors can select one. Keep the chosen ID in configuration when the instance must consistently target one blog.

## Import and export settings

These settings bind to the `ImportExport` section. The admin import/export pages are controlled by these settings independently of `Blog:AllowAdministration`. The app has no built-in authentication, so expose enabled operations only behind trusted access controls.

| Key | Shipped default | Meaning |
| --- | --- | --- |
| `ImportExport:ValidateCertificates` | `true` | Requires a valid signature for signed JSON import and controls TLS certificate validation in the JWT push client. |
| `ImportExport:JwtPublicCertificates` | `[]` | Paths to trusted public certificates used to verify signed JSON and JWT imports. |
| `ImportExport:JwtPrivateCertificates` | `[]` | Paths to private signing keys used for JWT export. Keep these files private. For push signing, public and private certificate/key entries must be paired at the same index. |
| `ImportExport:EnableJwtImport` | `true` | Shows the JWT import workflow. JWT signature verification still requires a configured public certificate. |
| `ImportExport:EnableJwtExport` | `false` | Enables JWT export. |
| `ImportExport:EnableJsonFileImport` | `false` | Enables JSON file import in the UI. |
| `ImportExport:EnableJsonStringImport` | `false` | Enables JSON text import in the UI and JSON import through REST/MCP. |
| `ImportExport:EnableJsonExport` | `false` | Enables JSON export in the UI and REST/MCP. |
| `ImportExport:EnableSyncToRemote` | `false` | Enables the UI workflow that signs and pushes a JWT export to another instance. |
| `ImportExport:RemoteBlogUrl` | unset | Optional default target URL shown on the export page for remote push. |
| `ImportExport:EnableBlogExportSync` | `false` | Allows a remote instance to fetch a JSON export from this instance using the shared secret. |
| `ImportExport:EnableBlogImportSync` | `false` | Enables the UI workflow that pulls a JSON export from a remote instance. |
| `ImportExport:BlogSyncSecret` | unset | Shared secret used by pull sync. Configure the same value on the importing instance and the source instance. |

The current Development settings also contain `EnableRemoteExport` and `RemoteSyncUrl`. These names do not map to `ImportExportConfiguration` and have no effect; use `RemoteBlogUrl` for the supported remote-push default. Import/export behavior and certificate setup are described in [Import, export, and signing certificates](import-export.md).

## Legacy configuration file

`src/OnkelMato.BlogEngine/appsettings.json` belongs to the Razor Pages library project, not the Web startup project. Its old `Posts` section (`UseSingleBlog`, `CreateBlogIfNotExist`, `PageSize`, and `AllowNewPosts`) is not bound by the current Web host. Configure the running app with the `Blog` section in the Web project's settings instead.

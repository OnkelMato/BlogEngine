# Onkel Mato Blog Engine

This is a lightweight and flexible blogging engine built with ASP.NET Core using Razor Pages for a clean, server-side rendered architecture. The application leverages Entity Framework Core as its data access layer, providing seamless integration with multiple database backends. It supports both Microsoft SQL Server and SQLite databases, allowing you to choose the right storage solution for your deployment scenario. The project includes automatic database migrations and can be easily containerized using Docker for simplified deployment. With its straightforward design and database flexibility, this blog engine is ideal for personal blogs, small team websites, or as a foundation for custom content management solutions.

![Code Quality Coach Homepage](.assets/CodeQualityCoach-BlogInProd.png)

## Layers

The project is organized into three distinct layers, each with specific responsibilities and concerns. The **Core** layer serves as the foundation of the application, housing all essential business logic, database contexts, and cross-functional services that can be reused throughout the system. This layer contains Entity Framework Core implementations, repositories, and domain models that provide database abstraction and data access functionality. The **BlogEngine** layer builds upon the Core, providing the administrative interface with pages and components necessary for content management and configuration. Finally, the **Web** layer represents the public-facing application, delivering a complete and ready-to-use blog experience with an index page for listing posts, detail pages for individual articles, and responsive header and footer components. This layered architecture promotes separation of concerns, making the codebase maintainable, testable, and extensible for future enhancements.

Each layer can be used independently as a foundation to build a custom blog website on top, allowing developers to choose the appropriate starting point based on their specific requirements and desired level of customization.

## Authentication & Authorization

The application does not provide built-in user login. `Blog:AllowAdministration` controls access to the admin pages and REST API write routes, so enable it only in a trusted environment. With administration disabled, imports can be restricted to signed content using `ImportExport:ValidateCertificates` and trusted public certificates.

## Import & Export

The blog engine features a secure import and export functionality that leverages digital certificates for data integrity and authenticity verification. When exporting blog content, the system creates a signed JSON Web Token (JWT) that contains all the necessary data while ensuring its authenticity through cryptographic signatures. This signed token can then be imported into another instance of the blog engine, where the certificate is validated before any data is written to the database. For JSON-based exports, the system generates two files: the actual data file and a separate signature file that contains the cryptographic proof of authenticity. The certificate management and signing process can be explored in detail by examining the [certs/SignExport.ps1](certs/SignExport.ps1) script, which demonstrates how to create and manage certificates for the export functionality. This certificate-based approach ensures that only trusted and verified content can be imported, protecting against data tampering and maintaining the integrity of your blog content across different deployments. The signing mechanism provides a robust solution for migrating blog content between environments while maintaining security and trust.

```mermaid
sequenceDiagram
    participant Staging as Staging Blog
    participant Prod as Production Blog
    
    Staging->>Staging: Create Signed JWT Export
    Note over Staging: Signed with Private Certificate
    
    Staging->>Prod: Transfer JWT
    
    Note over Prod: Verify with Public Certificate
    
    alt Valid
        Prod->>Prod: Import Content
    else Invalid
        Prod->>Prod: Reject
    end
```

## REST API

The REST API is disabled by default. Enable it with `Blog:EnableRestEndpoints` (or the `Blog__EnableRestEndpoints` environment variable):

```json
{
  "Blog": {
    "EnableRestEndpoints": true
  }
}
```

Every route is scoped to an explicit blog ID: `/api/blogs/{blogId}`. This lets one application serve multiple blogs without relying on the currently selected blog. Unknown blog IDs return `404`.

Public reads are available when the REST API is enabled. Post listing supports one-based paging and an optional tag, for example `GET /api/blogs/{blogId}/posts?page=1&pageSize=12&tag=travel`. `pageSize` is limited to 100. Public post reads include posts in the `Blog`, `BlogAndMenu`, or `BlogAndFooter` show states; drafts return `404`. Image content is public only when the image is published.

| Method | Route | Description |
| --- | --- | --- |
| `GET` | `/api/blogs/{blogId}` | Blog metadata |
| `GET` | `/api/blogs/{blogId}/posts` | Paged public posts; optional `tag` query parameter |
| `GET` | `/api/blogs/{blogId}/posts/{postId}` | One public post |
| `GET` | `/api/blogs/{blogId}/posts/menu` | Posts assigned to the menu |
| `GET` | `/api/blogs/{blogId}/posts/footer` | Posts assigned to the footer |
| `GET` | `/api/blogs/{blogId}/tags` | Tags used by public posts |
| `GET` | `/api/blogs/{blogId}/images/{imageId}` | Published image content |

Editing and admin routes also require `Blog:AllowAdministration=true` (or `Blog__AllowAdministration=true`). There is no separate API authentication; enabling administration permits callers of the REST API to make changes. Keep it enabled only in environments where that access is intended. When administration is disabled, these routes return `403`.

| Method | Route | Description |
| --- | --- | --- |
| `PUT` | `/api/blogs/{blogId}` | Update blog title, description, and CSS |
| `GET` | `/api/blogs/{blogId}/admin/posts` | List all posts, including drafts |
| `GET` | `/api/blogs/{blogId}/admin/posts/{postId}` | Get any post, including drafts |
| `POST` | `/api/blogs/{blogId}/posts` | Create a post |
| `PUT` | `/api/blogs/{blogId}/posts/{postId}` | Update a post |
| `DELETE` | `/api/blogs/{blogId}/posts/{postId}` | Delete a post |
| `GET` | `/api/blogs/{blogId}/admin/images` | List image metadata |
| `GET` | `/api/blogs/{blogId}/admin/images/{imageId}` | Get image metadata |
| `GET` | `/api/blogs/{blogId}/admin/images/{imageId}/content` | Get image content, including unpublished images |
| `POST` | `/api/blogs/{blogId}/images` | Upload an image as `multipart/form-data` |
| `PUT` | `/api/blogs/{blogId}/images/{imageId}` | Update image metadata and publication state |
| `DELETE` | `/api/blogs/{blogId}/images/{imageId}` | Delete an image |
| `GET` | `/api/blogs/{blogId}/admin/export` | Export the blog as JSON |
| `POST` | `/api/blogs/{blogId}/admin/import` | Import a JSON export |

Post create and update requests use JSON. For example:

```json
{
  "title": "A post title",
  "mdPreview": "A short Markdown preview",
  "mdContent": "Full Markdown content",
  "showState": 1,
  "publishedAt": "2026-12-24T10:00:00Z",
  "order": 1000,
  "headerImageId": null,
  "postTags": ["travel", "notes"]
}
```

`showState` uses the `ShowState` numeric values: `0` None, `1` Blog, `2` Menu, `3` BlogAndMenu, `6` LinkAndMenu, `8` Footer, `9` BlogAndFooter, and `12` LinkAndFooter. A `headerImageId`, when supplied, must belong to the same blog. Post and image JSON responses contain metadata and image IDs, not image bytes.

Image uploads use form fields `File` (the file), `Name`, optional `ContentType`, optional `AltText`, and `IsPublished`. Image metadata updates use JSON, for example `{"name":"cover.jpg","altText":"Mountain view","isPublished":true}`.

Import accepts a JSON body containing the exported document as a string and, when certificate validation is enabled, its base64 RSA signature:

```json
{
  "document": "{\"Title\":\"Example\",\"Posts\":[],\"PostImages\":[],\"IsFullExport\":true}",
  "signature": "base64-signature"
}
```

The signature is checked against `ImportExport:JwtPublicCertificates`, using SHA-256 with RSA PKCS#1 v1.5 over the exact UTF-8 document string. Import and export also respect `EnableJsonStringImport` and `EnableJsonExport`; certificate validation follows `ValidateCertificates`.

## MCP Server

The MCP server is disabled by default. Enable it with `Blog:EnableMcpServer` (or `Blog__EnableMcpServer`) and restart the application:

```json
{
  "Blog": {
    "EnableMcpServer": true
  }
}
```

MCP clients connect to the Streamable HTTP endpoint at `/mcp` (for example, `http://localhost:8080/mcp`). Each tool call requires a `blogId` argument so operations remain scoped to a specific blog. The server provides these tools:

- Reads: `get_blog`, `list_posts`, `get_post`, `list_tags`, `list_images`, and `get_image`.
- Administration: `list_admin_posts`, `update_blog`, `create_post`, `update_post`, `delete_post`, `upload_image`, `update_image`, `delete_image`, `export_blog`, and `import_blog`.

Administration tools require `Blog:AllowAdministration=true`. The application has no separate MCP authentication, so any client that can reach the endpoint can invoke these tools when administration is enabled. Calls are scoped to the supplied blog ID. `list_posts` and `list_tags` return published content; `get_post` and `get_image` can also return drafts or unpublished images when administration is enabled. Import and export honor the corresponding `ImportExport` settings and signature validation.

## Docker Support

The blog engine is fully containerized and ready for deployment using Docker, providing a streamlined path from development to production. The application uses environment variables to configure behavior across different deployment stages, with all configuration settings managed through the [appsettings.json](src/OnkelMato.BlogEngine.Web/appsettings.json) file. For staging or development environments where you need administrative access to create, edit, and export blog content, enable administration mode and configure both private and public certificates for signing operations:

    docker run -p 8080:8080 \
      -e "Blog__AllowAdministration=true" \
      -e "ImportExport__JwtPrivateCertificates__0=/data/demo.key" \
      -e "ImportExport__JwtPublicCertificates__0=/data/demo.crt" \
      -v ".\\ombe.data\\:/data" \
      thomasley/onkelmatoblogengineweb

The administration flag enables full editing capabilities and the export functionality, while the certificate paths point to your signing keys stored in the mapped data directory. For production deployments, security best practices recommend running in read-only mode with only the public certificate configured for import validation, ensuring that content can only be published through the secure signed import process:

    docker run -p 8080:8080 \
      -v ".\\ombe.data\\:/data" \
      -e "ImportExport__JwtPublicCertificates__0=/data/demo.crt" \
      thomasley/onkelmatoblogengineweb

Production mode disables the administration interface by default, preventing direct editing and ensuring that all content must be properly signed and verified before publication. The database is automatically created and managed within the `/data` directory, which should be mapped to persistent storage for data retention across container restarts. Sample certificate files and the signing utility can be found in the [certs](certs/) directory, including the [SignExport.ps1](certs/SignExport.ps1) PowerShell script for certificate management.

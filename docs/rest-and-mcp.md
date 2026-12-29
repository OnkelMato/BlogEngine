# REST API and MCP

The REST API and MCP server are optional interfaces hosted by `OnkelMato.BlogEngine.Web`. They use the existing repositories and address blogs explicitly, so they do not depend on the website's currently selected blog.

## Configuration and access

Both interfaces are disabled in the shipped `src/OnkelMato.BlogEngine.Web/appsettings.json`:

```json
{
  "Blog": {
    "EnableRestEndpoints": false,
    "EnableMcpServer": false,
    "AllowAdministration": false
  }
}
```

Set `Blog:EnableRestEndpoints` to enable REST and `Blog:EnableMcpServer` to enable MCP. Environment variable forms are `Blog__EnableRestEndpoints=true` and `Blog__EnableMcpServer=true`. Restart the app after enabling MCP because its endpoint is mapped at startup.

The app has no user login or API authentication. Public reads need only the corresponding interface enabled. All REST writes and admin routes, and all MCP editing/import/export tools, also require `Blog:AllowAdministration=true`. Anyone who can reach the app can use those operations when that setting is enabled. Keep administration disabled on public instances or enforce access at a trusted network boundary.

### Swagger and OpenAPI

When `Blog:EnableRestEndpoints=true`, the REST API documentation is available at `/swagger` and the OpenAPI JSON document is available at `/swagger/v1/swagger.json`, in any environment. Both endpoints are disabled when REST is disabled. The documentation describes the routes, request and response models, visibility rules, administration requirements, paging constraints, and import/export settings.

## REST

REST requests use `/api/blogs`. The collection request has no blog ID; every blog-specific post, image, and blog operation includes the ID in its route. Unknown IDs and disabled REST routes return `404`. Administration routes return `403` when REST is enabled but `AllowAdministration` is false.

### Public reads

| Method | Route | Response |
| --- | --- | --- |
| `GET` | `/api/blogs` | Blog IDs, titles, descriptions, creation and update timestamps |
| `GET` | `/api/blogs/{blogId}` | Blog metadata, including CSS |
| `GET` | `/api/blogs/{blogId}/posts?page=1&pageSize=12&tag=...` | Paged published posts |
| `GET` | `/api/blogs/{blogId}/posts/{postId}` | One published post |
| `GET` | `/api/blogs/{blogId}/posts/menu` | Posts assigned to the menu |
| `GET` | `/api/blogs/{blogId}/posts/footer` | Posts assigned to the footer |
| `GET` | `/api/blogs/{blogId}/tags` | Tags from published posts |
| `GET` | `/api/blogs/{blogId}/images/{imageId}` | Published image bytes |

Paging is one-based. `pageSize` must be between 1 and 100. The optional `tag` filter is matched by the repository. Public post listing and detail include posts in `Blog`, `BlogAndMenu`, and `BlogAndFooter` show states. Draft detail requests return `404`. The public image route returns `404` for unpublished images. Post bodies contain Markdown fields; the API does not render them to HTML. Image bytes are served as the image's configured content type.

### Administration routes

All routes in this table require `AllowAdministration=true`:

| Method | Route | Description |
| --- | --- | --- |
| `PUT` | `/api/blogs/{blogId}` | Update title, description, and CSS |
| `GET` | `/api/blogs/{blogId}/admin/posts` | List all posts, including drafts |
| `GET` | `/api/blogs/{blogId}/admin/posts/{postId}` | Read any post |
| `POST` | `/api/blogs/{blogId}/posts` | Create a post |
| `PUT` | `/api/blogs/{blogId}/posts/{postId}` | Replace post content and metadata |
| `DELETE` | `/api/blogs/{blogId}/posts/{postId}` | Delete a post |
| `GET` | `/api/blogs/{blogId}/admin/images` | List image metadata |
| `GET` | `/api/blogs/{blogId}/admin/images/{imageId}` | Read image metadata |
| `GET` | `/api/blogs/{blogId}/admin/images/{imageId}/content` | Read image bytes, including unpublished images |
| `POST` | `/api/blogs/{blogId}/images` | Upload an image using `multipart/form-data` |
| `PUT` | `/api/blogs/{blogId}/images/{imageId}` | Update image metadata and publication state |
| `DELETE` | `/api/blogs/{blogId}/images/{imageId}` | Delete an image |
| `GET` | `/api/blogs/{blogId}/admin/export` | Export a blog as JSON |
| `POST` | `/api/blogs/{blogId}/admin/import` | Import a JSON export |

Example create or update post body:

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

`showState` uses the numeric values `0` None, `1` Blog, `2` Menu, `3` BlogAndMenu, `6` LinkAndMenu, `8` Footer, `9` BlogAndFooter, and `12` LinkAndFooter. A supplied `headerImageId` must refer to an image belonging to the same blog.

Upload an image with form fields `File`, `Name`, optional `ContentType`, optional `AltText`, and required `IsPublished`. Image metadata updates require an explicit `isPublished` boolean in JSON, for example:

```json
{"name":"cover.jpg","altText":"Mountain view","isPublished":true}
```

Example request:

```sh
curl 'http://localhost:8080/api/blogs' \
  -H 'Accept: application/json'
```

To list posts, substitute a real ID returned by `/api/blogs`:

```sh
curl 'http://localhost:8080/api/blogs/00000000-0000-0000-0000-000000000001/posts?page=1&pageSize=12'
```

The REST import body and signature rules are documented in [Import and export](import-export.md).

## MCP

The MCP Streamable HTTP endpoint is `/mcp`, for example `http://localhost:8080/mcp`. The server runs statelessly. MCP clients first discover tools and resources through the standard MCP methods.

### Tools

`list_blogs` returns all blog IDs and public metadata; it does not take a blog ID. All blog-specific tools require a `blogId` argument.

| Tool | Purpose | Access |
| --- | --- | --- |
| `list_blogs` | List blog IDs and metadata | MCP enabled |
| `get_blog` | Read one blog's metadata | MCP enabled |
| `list_posts` | List published posts, with paging and optional tag | MCP enabled |
| `get_post` | Read a post; drafts are hidden unless administration is enabled | MCP enabled |
| `list_tags` | List tags on published posts | MCP enabled |
| `list_images` | List image metadata; unpublished images are hidden unless administration is enabled | MCP enabled |
| `get_image` | Read image metadata and base64 content | MCP enabled; unpublished image requires administration |
| `list_admin_posts` | List all posts, including drafts | Administration |
| `update_blog` | Update blog title, description, and CSS | Administration |
| `create_post`, `update_post`, `delete_post` | Manage posts | Administration |
| `upload_image`, `update_image`, `delete_image` | Manage images | Administration |
| `export_blog`, `import_blog` | Export or import a blog | Administration and corresponding ImportExport setting |

Administration tools require `Blog:AllowAdministration=true`. Imports also require `EnableJsonStringImport`; exports require `EnableJsonExport`. Certificate verification follows `ValidateCertificates`. Details are in [Import and export](import-export.md).

### Resources

The server exposes two direct resources:

| URI | Contents |
| --- | --- |
| `blogengine://help` | MCP usage notes |
| `blogengine://blogs` | All blog IDs and public metadata as JSON |

It also exposes these blog-scoped resource templates:

| URI template | Contents |
| --- | --- |
| `blogengine://blogs/{blogId}` | Blog metadata as JSON |
| `blogengine://blogs/{blogId}/posts/{postId}` | Post data as JSON |
| `blogengine://blogs/{blogId}/images/{imageId}` | Image bytes |

Every post and image URI includes both the blog ID and resource ID. Draft posts and unpublished images are available only when administration is enabled.

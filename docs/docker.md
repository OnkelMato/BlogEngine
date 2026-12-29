# Docker deployment

The Web project is published as `thomasley/onkelmatoblogengineweb`. The GitHub workflow builds Linux `amd64` and `arm64` images, publishes `latest` from `main`, and publishes versioned images for tags.

## Run the published image

This example keeps the SQLite database and Data Protection keys in a named volume. It leaves administration disabled and keeps import certificate validation enabled:

```sh
docker volume create blogengine-data

docker run -d \
  --name onkelmato-blog \
  --restart unless-stopped \
  -p 8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e ConnectionStrings__DefaultProvider=sqlite \
  -e 'ConnectionStrings__DefaultConnection=Data Source=/data/blog.db' \
  -e Blog__AllowAdministration=false \
  -e ImportExport__ValidateCertificates=true \
  -v blogengine-data:/data \
  thomasley/onkelmatoblogengineweb:latest
```

Open `http://localhost:8080`. The app applies pending database migrations at startup. If no blog ID is configured and the database is empty, the app creates a blog and stores its generated ID in runtime configuration. To pin a particular blog, set `Blog__BlogUniqueId` to its GUID.

The image listens on port `8080`. `/data` should be persistent: the default container configuration stores the SQLite database there and stores Data Protection keys in `/data/keys`.

## Enable optional APIs

REST and MCP are off by default. To expose REST, add:

```sh
-e Blog__EnableRestEndpoints=true
```

To expose MCP, add:

```sh
-e Blog__EnableMcpServer=true
```

The REST API is rooted at `/api/blogs`; MCP clients connect to `/mcp`. Editing operations in both interfaces also require `Blog__AllowAdministration=true`. The application has no built-in user authentication. Import/export pages are governed separately by `ImportExport__*` settings and are not protected by `Blog__AllowAdministration`; protect any enabled import/export path at a trusted proxy or network boundary too. See [REST and MCP](rest-and-mcp.md) and [Import/export](import-export.md).

## Run the checked-in Compose file

From the repository root:

```sh
docker compose -f docker/docker-compose.yaml up -d
```

The Compose file maps port `8080` and persists data in `docker/.data`. Its current environment explicitly sets `Blog__AllowAdministration=true` and `ImportExport__ValidateCertificates=false`; use it only on a trusted development network. These settings allow unauthenticated editing and disable signed JSON import verification. Change them before using this Compose configuration outside a private environment.

The Compose file also sets `Blog__CreateBlogIfNotExist`, which is not a current `BlogConfiguration` option and has no effect. Blog creation is handled during application startup.

## Build from source

The build stage uses the .NET 11 SDK and the Web image runs on ASP.NET Core 11. Both base images are pinned to multi-platform manifest digests, including Linux `amd64` and `arm64`. A local .NET SDK is not required for Docker builds.

The Dockerfile expects `src` as its build context:

```sh
docker build \
  -f src/OnkelMato.BlogEngine.Web/Dockerfile \
  -t onkelmatoblogengineweb:local \
  src
```

Run the local image with the same configuration and volume options shown above, replacing `thomasley/onkelmatoblogengineweb:latest` with `onkelmatoblogengineweb:local`.

## Database configuration

The provider is selected with `ConnectionStrings:DefaultProvider`:

```sh
# SQLite
-e ConnectionStrings__DefaultProvider=sqlite \
-e 'ConnectionStrings__DefaultConnection=Data Source=/data/blog.db'
```

For SQL Server, set the provider to `mssql` and provide a SQL Server connection string as `ConnectionStrings__DefaultConnection`. Use the connection string format supported by your SQL Server deployment, and keep credentials in deployment secrets rather than in source control.

ASP.NET Core maps configuration sections to environment variables by replacing `:` with `__`, for example `Blog:EnableMcpServer` becomes `Blog__EnableMcpServer`.

## Host and proxy settings

The sample appsettings uses `AllowedHosts: "*"`. For a public deployment, set `AllowedHosts` to the host names served by the application and configure the reverse proxy to preserve and validate the expected host. Terminate TLS at a trusted proxy or configure HTTPS for the container. REST and MCP do not add their own authentication layer.

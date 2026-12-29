# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 80
EXPOSE 443
EXPOSE 8080
EXPOSE 8081

# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG BUILD_CONFIGURATION=Release
ARG VERSION=0.0.0
WORKDIR /src
COPY ["OnkelMato.BlogEngine.Web/OnkelMato.BlogEngine.Web.csproj", "OnkelMato.BlogEngine.Web/"]
COPY ["OnkelMato.BlogEngine/OnkelMato.BlogEngine.csproj", "OnkelMato.BlogEngine/"]
COPY ["OnkelMato.BlogEngine.Core/OnkelMato.BlogEngine.Core.csproj", "OnkelMato.BlogEngine.Core/"]
COPY ["OnkelMato.BlogEngine.MCP/OnkelMato.BlogEngine.MCP.csproj", "OnkelMato.BlogEngine.MCP/"]
COPY ["OnkelMato.BlogEngine.REST/OnkelMato.BlogEngine.REST.csproj", "OnkelMato.BlogEngine.REST/"]
RUN dotnet restore "./OnkelMato.BlogEngine.Web/OnkelMato.BlogEngine.Web.csproj" -p:NuGetAudit=true -p:NuGetAuditMode=all -p:WarningsAsErrors=NU1900%3BNU1903%3BNU1904%3BNU1905
COPY . .
WORKDIR "/src/OnkelMato.BlogEngine.Web"
ENV GITVERSION_DISABLED=true
RUN dotnet build "./OnkelMato.BlogEngine.Web.csproj" -c $BUILD_CONFIGURATION -o /app/build /p:Version=$VERSION

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
ARG VERSION=0.0.0
RUN dotnet publish "./OnkelMato.BlogEngine.Web.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false /p:Version=$VERSION

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
USER 0
RUN mkdir -p /data/keys && chown -R $APP_UID:$APP_UID /data

USER $APP_UID
WORKDIR /app
COPY --from=publish /app/publish .
ARG CI_COMMIT_SHA=unknown
ARG VERSION=0.0.0
LABEL org.opencontainers.image.revision=$CI_COMMIT_SHA
LABEL org.opencontainers.image.version=$VERSION
ENTRYPOINT ["dotnet", "OnkelMato.BlogEngine.Web.dll"]

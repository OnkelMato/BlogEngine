# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/runtime:11.0@sha256:1799541dc189be2b0f17890bfa9900572769342657518de4d0fc2ceba36e76c1 AS base
USER $APP_UID
WORKDIR /app


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Softwarekueche.Signing/Softwarekueche.Signing.csproj", "Softwarekueche.Signing/"]
RUN dotnet restore "./Softwarekueche.Signing/Softwarekueche.Signing.csproj"
COPY . .
WORKDIR "/src/Softwarekueche.Signing"
RUN dotnet build "./Softwarekueche.Signing.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Softwarekueche.Signing.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Softwarekueche.Signing.dll"]

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ModForge.slnx ./
COPY src/ src/

RUN dotnet restore src/ModForge.Host.Api/ModForge.Host.Api.csproj
RUN dotnet publish src/ModForge.Host.Api/ModForge.Host.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/App_Data/storage \
    && chown -R 1654:1654 /app

COPY --from=build --chown=1654:1654 /app/publish .
USER 1654

EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -f http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "ModForge.Host.Api.dll"]

# Production image (Phase 11): one container that runs the API and serves the built SPA (architecture.md §8).
# Build: docker build -t troublecouple-hub .   Used by docker-compose.prod.yml; development keeps docker-compose.override.yml.

# 1. The SPA
FROM node:22-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# 2. The API, and the migrations bundle the one-off "migrate" service runs before the API starts (database.md §1)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src/server
COPY server/dotnet-tools.json server/Directory.Build.props server/Directory.Packages.props server/TroubleCouple.sln ./
COPY server/src/ ./src/
RUN dotnet tool restore
RUN dotnet publish src/TroubleCouple.Api -c Release -o /app --no-self-contained
# Building the bundle starts the host to find the DbContext; it never connects, so placeholders (an all-zero key)
# are enough here.
RUN ConnectionStrings__Default="Host=build;Database=build;Username=build;Password=build" \
    DataProtection__KeyEncryptionKey="$(head -c 32 /dev/zero | base64)" \
    dotnet ef migrations bundle --project src/TroubleCouple.Infrastructure --startup-project src/TroubleCouple.Api \
    --configuration Release --output /app/efbundle --force

# 3. Runtime: no SDK, no Node, not root
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /src/web/dist ./wwwroot
RUN mkdir -p /data/media && chown -R app:app /data/media
USER app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
EXPOSE 8080
# The aspnet image has no curl; the health check uses bash's /dev/tcp and a plain HTTP request.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health/live HTTP/1.0\r\nHost: localhost\r\n\r\n" >&3 && grep -q "200 OK" <&3'
ENTRYPOINT ["dotnet", "TroubleCouple.Api.dll"]

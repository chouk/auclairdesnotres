# Chouk Studio — production image (multi-stage). Build context: src/
#   docker build -t chouk-studio .
# or through docker compose (see docker-compose.yml and .env.example).
#
# Base images can be swapped (registry mirror, pinned digest) with --build-arg.
ARG SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0-noble
# "chiseled-extra": Ubuntu 24.04 without shell nor package manager, non-root user "app"
# (UID 1654), with ICU and tzdata (fr-CA / en-CA formatting, America/Montreal).
# libvips (NetVips.Native, linux-x64) only needs glibc, libstdc++ and libgcc, all present.
ARG RUNTIME_IMAGE=mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra

# ---------------------------------------------------------------- build
FROM ${SDK_IMAGE} AS build
WORKDIR /src

# Restore first (cached while only the code changes).
COPY global.json Directory.Build.props ./
COPY ChoukStudio.Domain/ChoukStudio.Domain.fsproj ChoukStudio.Domain/
COPY ChoukStudio.Data/ChoukStudio.Data.fsproj ChoukStudio.Data/
COPY ChoukStudio.Web/ChoukStudio.Web.fsproj ChoukStudio.Web/
RUN dotnet restore ChoukStudio.Web/ChoukStudio.Web.fsproj -r linux-x64

COPY ChoukStudio.Domain/ ChoukStudio.Domain/
COPY ChoukStudio.Data/ ChoukStudio.Data/
COPY ChoukStudio.Web/ ChoukStudio.Web/

# Release, framework-dependent, linux-x64 only: the other NetVips/SQLite native runtimes
# (Windows, macOS, ARM…) are left out (publish: 36 MB instead of 223 MB).
RUN dotnet publish ChoukStudio.Web/ChoukStudio.Web.fsproj \
        -c Release -r linux-x64 --self-contained false --no-restore \
        -p:UseAppHost=false -o /app \
 && rm -f /app/appsettings.Development.json /app/web.config \
 && rm -rf /app/wwwroot/uploads \
 && mkdir -p /app/wwwroot/uploads /app/App_Data/originals /app/App_Data/keys /app/App_Data/mail \
 && chown -R root:root /app \
 && chown -R 1654:1654 /app/wwwroot/uploads /app/App_Data

# ---------------------------------------------------------------- runtime
FROM ${RUNTIME_IMAGE} AS runtime
# The base image already runs as "app": WORKDIR would create /app owned by it. Create it as
# root (USER needs no shell, unlike RUN), then drop back to UID 1654 below.
USER 0
WORKDIR /app

# Ownership comes from the build stage: application files (and /app itself) belong to
# root, so the app user can read them but neither change nor delete them. The only
# writable places, mounted as volumes by docker-compose.yml, belong to UID 1654:
#   wwwroot/uploads  public image variants (AVIF/WebP/JPEG), served as static files
#   App_Data         private originals, Data Protection keys, e-mail drop folder
# (A "COPY --chown" of these folders here would also give /app to the app user.)
COPY --from=build /app ./

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_NOLOGO=1 \
    Database__Provider=postgres

USER 1654
EXPOSE 8080

# No curl in the image: the app checks its own /healthz (database included).
HEALTHCHECK --interval=30s --timeout=10s --start-period=40s --retries=3 \
    CMD ["dotnet", "/app/ChoukStudio.Web.dll", "healthcheck"]

# Logs go to stdout (console); set Logging__Console__FormatterName=json for JSON lines.
# CLI commands use the same entry point, e.g.:
#   docker compose run --rm -e CHOUK_ADMIN_PASSWORD=… app create-admin vous@domaine.ca
ENTRYPOINT ["dotnet", "ChoukStudio.Web.dll"]

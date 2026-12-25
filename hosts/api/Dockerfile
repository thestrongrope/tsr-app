# The one API image, in two builds of the same project (issue 108). Build context is the repo root (see docker-compose.dev.yml), because the
# host compiles shared/ and every domains/*/api module it loads. .dockerignore keeps the Flutter packages and build output out of the context.
#   target native (the last stage, so the default): the API, --workers and --load-content as one NativeAOT binary; no .NET runtime in the image.
#   target migrate: the JIT build (PublishAot=false), only for the one-off --migrate job, which needs Entity Framework. The native binary refuses --migrate.

#
# A publish writes about 2 GB of packages and build output. None of it may stay in a layer, or every source change adds that much to the build cache:
#   packages: a cache mount, shared by the two publishes. NuGet's locks are in its scratch folder, so that folder is in the mount too (NuGet's rule for parallel restores).
#   build output (obj, bin): a tmpfs. Only /out is kept.

FROM mcr.microsoft.com/dotnet/sdk:11.0.101 AS sdk
ENV NUGET_PACKAGES=/nuget/packages NUGET_HTTP_CACHE_PATH=/nuget/http NUGET_SCRATCH=/nuget/scratch
WORKDIR /src

# The native compiler links with clang. Installed before any source is copied, so a source change does not install it again.
FROM sdk AS sdk-native
RUN apt-get update && apt-get install -y --no-install-recommends clang zlib1g-dev && rm -rf /var/lib/apt/lists/*

FROM sdk AS src
COPY .editorconfig Directory.Build.props Directory.Packages.props ./
COPY shared/api/ shared/api/
COPY domains/ domains/
COPY hosts/api/ hosts/api/

FROM src AS build-migrate
RUN --mount=type=cache,id=tsr-nuget,target=/nuget --mount=type=tmpfs,target=/artifacts \
    dotnet publish hosts/api/Tsr.Host.Api.csproj -c Release --artifacts-path /artifacts -o /out -p:PublishAot=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1 AS migrate
WORKDIR /app
COPY --from=build-migrate /out .
USER app
ENTRYPOINT ["dotnet", "Tsr.Host.Api.dll"]

# TrimmerSingleWarn=false prints every trim or AOT warning at its call site, not one line per assembly.
FROM sdk-native AS build-native
COPY --from=src /src .
RUN --mount=type=cache,id=tsr-nuget,target=/nuget --mount=type=tmpfs,target=/artifacts \
    dotnet publish hosts/api/Tsr.Host.Api.csproj -c Release --artifacts-path /artifacts -o /out -p:TrimmerSingleWarn=false

# Chiseled: no shell and no package manager. The -extra variant carries the time zone data the class schedules need.
FROM mcr.microsoft.com/dotnet/runtime-deps:11.0.1-resolute-chiseled-extra AS native
WORKDIR /app
COPY --from=build-native /out/Tsr.Host.Api .
# The published content the Library reads (TSR_CONTENT_DIR in docker-compose.yml). The publication files (content/downloads/) are not copied: the API does not read them, the site image carries them. Copied files keep the repository's modes (644 and 755), so the user "app" can read them.
COPY content/articles/ /var/tsr/content/articles/
COPY content/categories/ /var/tsr/content/categories/
COPY content/pages/ /var/tsr/content/pages/
# The full lecture file the search feed reads (TSR_LECTURES_FILE of the workers service in docker-compose.yml): transcripts and vectors, owner decision a of issue 22. Not under /var/tsr/content: the content load does not read it.
COPY content/lectures/lectures.ndjson /var/tsr/lectures/lectures.ndjson
# The app-version catalog (TSR_APP_VERSIONS_FILE in docker-compose.yml): the minimum and recommended builds and the release notes. Changing it needs a deploy.
COPY domains/platform/app_versions.json /etc/tsr/app_versions.json
ENV ASPNETCORE_HTTP_PORTS=8080
USER app
ENTRYPOINT ["/app/Tsr.Host.Api"]

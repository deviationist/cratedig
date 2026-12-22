# The Windows app's build environment, for a Linux build host (docs/plans/windows-app.md, *Working from a Linux build
# host*): the .NET 10 SDK, Node.js 22, and what bin/build-ffmpeg-windows needs, as windows.yml installs them on its
# Ubuntu runner. The SDK image is the one the server's Dockerfile builds with (Ubuntu 24.04, as the runner), so the
# cross compiler is the runner's too. Nothing here runs the app: the build only cross-compiles for win-x64.
#
# Used through bin/container-windows, which builds this image and runs a command in it with the checkout mounted.

FROM node:22-bookworm-slim@sha256:c88745c2d38bc82ba20d2bdfdb18423b1d2b8968dbcfc6dbae140044ed14b31e AS node

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e

# ffmpeg's cross compiler and its build tools (windows.yml's list), a host C compiler for the tools ffmpeg's build runs
# on the build machine itself (the runner has one already), zip for bin/build-windows's zip, and zstd, which vpk runs
# on Linux to make the delta packages (bin/publish-windows)
RUN apt-get update \
  && apt-get install -y --no-install-recommends mingw-w64 make pkg-config xz-utils curl gcc libc6-dev zip zstd \
  && rm -rf /var/lib/apt/lists/*

# Node.js and npm from the official image: one Node for the web UI, the version ci.yml uses
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules /usr/local/lib/node_modules
RUN ln -s ../lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm \
  && ln -s ../lib/node_modules/npm/bin/npx-cli.js /usr/local/bin/npx \
  && node --version && npm --version

# the caches live in one volume (bin/container-windows), writable by whichever user runs the build
RUN mkdir -m 1777 /cache
ENV HOME=/cache/home \
    NUGET_PACKAGES=/cache/nuget \
    npm_config_cache=/cache/npm \
    DOTNET_CLI_HOME=/cache/home \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

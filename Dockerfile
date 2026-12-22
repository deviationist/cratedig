# syntax=docker/dockerfile:1
# ^ enable heredoc for BuildKit

# build static web content
# note: pin this to amd64 to speed it up, it is prohibitively slow under QEMU
FROM --platform=$BUILDPLATFORM node:22-alpine@sha256:83d923b3c7447fd998cbada9d918d67f64efc7375a104f4ce681f0e8cd496400 AS web

WORKDIR /slskd/src/web

# the packages first, on their own: a change to the app's code then reuses this layer rather than installing every
# package again. node_modules is in .dockerignore, so the copy of the source below does not overwrite it
COPY src/web/package.json src/web/package-lock.json ./
RUN npm ci

COPY src/web .

# the filter vectors, which the web tests read. they are shared with the server's own suite and so live outside both
# implementations; this stage runs those tests, and without them the suite fails to run at all
COPY tests/fixtures /slskd/tests/fixtures/.

# what bin/build --web-only does after its own npm ci
RUN npm run test-unattended && npm run build

# build, test, and publish application binaries
# note: this needs to be pinned to an amd64 image in order to publish armv7 binaries
# https://github.com/dotnet/dotnet-docker/issues/1537#issuecomment-615269150
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS publish
ARG TARGETPLATFORM
ARG VERSION=0.0.1.65534-local

WORKDIR /slskd

COPY LICENSE .
COPY bin bin/.
COPY config config/.
COPY src/slskd src/slskd/.
COPY tests tests/.

# the one web file the server's tests read (the share link page); the rest of the web build comes in after them, so a
# change to the web app alone reuses the server's build and tests from the cache and only publishes again
COPY src/web/public/share-link.html src/web/public/

RUN bash ./bin/build --dotnet-only --version $VERSION

COPY --from=web /slskd/src/web/build /slskd/src/slskd/wwwroot/.

RUN bash ./bin/publish --no-prebuild --platform $TARGETPLATFORM --version $VERSION --output ../../dist/${TARGETPLATFORM}

# the tempo helper's source: an rbx-sdk checkout at the tag rbx-sdk.env pins. rbx-sdk is not public, so the build is
# handed it as a context of its own (docker build --build-context rbx-sdk=<checkout> ...), which replaces this empty
# stage. without it the image carries no helper and measures no tempo. see docs/tempo-helper.md, In the Docker image
FROM scratch AS rbx-sdk

# build the tempo helper, rbx-analyze, with bin/build-rbx-analyze, for the platform the image runs on: the script runs
# the binary to check it, so this stage is not pinned to the build platform. rust is the official image; rbx-sdk's
# rust-toolchain.toml names the version, and bookworm's C library is older than noble's, so the binary runs below
FROM rust:1.99.0-bookworm@sha256:114c7a4425406451c2866b6aafe69fe29b1b298832db1277d411ac73c82d04d6 AS rbx-analyze
ARG TARGETARCH

WORKDIR /cratedig

COPY rbx-sdk.env .
COPY bin/build-rbx-analyze bin/
COPY licenses/GPL-3.0.txt licenses/

RUN --mount=type=bind,from=rbx-sdk,target=/rbx-sdk,rw <<'SCRIPT'
set -eu
mkdir -p /out/rbx
if [ ! -f /rbx-sdk/Cargo.toml ]; then
  echo "no rbx-sdk build context: the image carries no tempo helper and measures no tempo"
  exit 0
fi
case "$TARGETARCH" in
  amd64) target=x86_64-unknown-linux-gnu ;;
  arm64) target=aarch64-unknown-linux-gnu ;;
  *) echo "no tempo helper is built for $TARGETARCH: the image measures no tempo"; exit 0 ;;
esac
command -v python3 > /dev/null || { apt-get update && apt-get install --no-install-recommends -y python3 && rm -rf /var/lib/apt/lists/*; }
git config --global --add safe.directory /rbx-sdk
(cd /rbx-sdk && rustup toolchain install)
CARGO_TARGET_DIR=/tmp/target bin/build-rbx-analyze --target "$target" --source /rbx-sdk --output /out/rbx
rm -f /out/rbx.built-by
# a broken helper fails the build: the checksum, the architecture and the version line against the pin
bin/build-rbx-analyze --verify /out/rbx --target "$target"
SCRIPT

# application
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble@sha256:77715ec065db6f182bcccc57fe46b35d526b81d31c0bb0ff951ade2d2adcd414 AS slskd
ARG TARGETPLATFORM

# ffmpeg is the player's: it transcodes finished downloads (mostly AIFF, which most browsers do not play) and draws
# their waveforms. see src/slskd/Player
RUN apt-get update && apt-get install --no-install-recommends -y \
  ffmpeg \
  jq \
  wget \
  tini \
  gosu \
  && \
  rm -rf \
  /tmp/* \
  /var/lib/apt/lists/* \
  /var/cache/apt/* \
  /var/tmp/*

RUN groupadd -o -g 1000 slskd && \
  useradd -o  -u 1000 -g slskd slskd

RUN bash -c 'mkdir -p /.net \
  && chmod 777 /.net'

HEALTHCHECK --interval=60s --timeout=3s --start-period=60m --retries=3 CMD wget -q -O - http://localhost:${SLSKD_HTTP_PORT}/health

ARG TAG=0.0.1
ARG VERSION=0.0.1.65534-local
ARG REVISION=0
ARG BUILD_DATE

# SLSKD_COMPARE_SOURCE: Compare is on in the image, judged by slskd's own comparer, which needs only the ffmpeg
# installed above. an environment variable given to the container replaces it (SLSKD_COMPARE_SOURCE=off), and the
# YAML's transfers.compare.source and --compare-source come after both. see docs/config.md, Compare
# SLSKD_PLAYER_ANALYSIS_SOURCE, SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL: track analysis is on in the image, by slskd's own
# analyser with the same ffmpeg, and measures tempo with the helper copied in below, where the build had rbx-sdk.
# replaced the same way. see docs/config.md, Audio Analysis
# SLSKD_SEARCH_DEFAULT_FILTER: search results open with images hidden (the desktop preset's Profiles.ImageFilter, the
# same list). a starting value only, replaced the same way; empty opens them unfiltered. see docs/config.md, Search Results
ENV SHELL=/usr/bin/bash \
  DOTNET_EnableDiagnostics=0 \
  DOTNET_BUNDLE_EXTRACT_BASE_DIR=/.net \
  DOTNET_gcServer=0 \
  DOTNET_gcConcurrent=1 \
  DOTNET_GCHeapHardLimit=0x80000000 \
  DOTNET_GCConserveMemory=9 \
  SLSKD_UMASK=0022 \
  SLSKD_HTTP_PORT=5030 \
  SLSKD_HTTPS_PORT=5031 \
  SLSKD_SLSK_LISTEN_PORT=50300 \
  SLSKD_APP_DIR=/app \
  SLSKD_COMPARE_SOURCE=builtin \
  SLSKD_PLAYER_ANALYSIS_SOURCE=builtin \
  SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL=/slskd/rbx/rbx-analyze \
  SLSKD_SEARCH_DEFAULT_FILTER="-.jpg -.jpeg -.png -.gif -.webp -.bmp -.tif -.tiff -.heic -.jfif" \
  SLSKD_DOCKER_TAG=$TAG \
  SLSKD_DOCKER_VERSION=$VERSION \
  SLSKD_DOCKER_REVISION=$REVISION \
  SLSKD_DOCKER_BUILD_DATE=$BUILD_DATE

# a modified version of slskd: the labels name this fork, where its source is, and what it is based on,
# so an image never presents itself as upstream's (LICENSE, Additional Terms 2f and 3)
LABEL org.opencontainers.image.title="cratedig" \
  org.opencontainers.image.description="A modified version of slskd. It is not maintained by, endorsed by, or affiliated with the slskd project or its author(s)." \
  org.opencontainers.image.authors="deviationist" \
  org.opencontainers.image.vendor="deviationist" \
  org.opencontainers.image.licenses=AGPL-3.0-only \
  org.opencontainers.image.url=https://github.com/deviationist/cratedig \
  org.opencontainers.image.source=https://github.com/deviationist/cratedig \
  org.opencontainers.image.documentation=https://github.com/deviationist/cratedig/blob/main/FORK.md \
  org.opencontainers.image.version=$VERSION \
  org.opencontainers.image.revision=$REVISION \
  org.opencontainers.image.created=$BUILD_DATE

WORKDIR /slskd
COPY --from=publish /slskd/dist/${TARGETPLATFORM} .

# the tempo helper with rbx-sdk's licence notices and its source pointer (SOURCE.txt), as the desktop apps carry them;
# an empty folder when the build had no rbx-sdk. the helper is GPL-3.0-or-later: see docs/tempo-helper.md, Licence
COPY --from=rbx-analyze /out/rbx rbx/

# supports three modes:
#   1. --user / user: (modern Docker) — container starts as non-root, skips all usermod/chown, execs the app directly.
#   2. PUID/PGID (legacy linuxserver style) — container starts as root, mutates user, chowns /app if needed, drops privileges via gosu.
#   3. neither --user nor at least one of PUID/PGID supplied - container and app run as root
COPY <<'SCRIPT' /entrypoint.sh
#!/bin/bash
set -e

# --user mode; user has provided a user via the command line or docker compose file
#---------------------------------------------------------------------------------------
if [ "$(id -u)" -ne 0 ]; then
    # if the user has also supplied PUID or PGID, let them know they need to use one or the other
    if [ -n "${PUID}" ] || [ -n "${PGID}" ]; then
        echo "ERROR: PUID/PGID are set but the container is running as a non-root user (using --user or user:)."
        echo "Use one or the other, not both. Either remove --user and set PUID/PGID, or remove PUID/PGID and use --user."
        exit 1
    fi

    # attempt to create the app dir; swallow the error if it fails, we'll give the user an informative message below
    if [ ! -d "${SLSKD_APP_DIR}" ]; then
        mkdir -p "${SLSKD_APP_DIR}" 2>/dev/null || true
    fi

    # exit if app dir is not writable; we can't fix this because we lack permissions
    if [ ! -r "${SLSKD_APP_DIR}" ] || [ ! -w "${SLSKD_APP_DIR}" ]; then
        echo "ERROR: ${SLSKD_APP_DIR} is not readable and/or writable by the current user ($(id -u):$(id -g)); currently owned by $(stat -c '%U:%G (%u:%g)' ${SLSKD_APP_DIR})."
        echo "To fix: chown -R $(id -u):$(id -g) /path/to/your/mounted/app/directory"
        exit 1
    fi

    if ! mountpoint -q "${SLSKD_APP_DIR}"; then
        echo "WARNING: ${SLSKD_APP_DIR} is not a bind mount or volume. Configuration and data will be lost if the container is removed."
    fi

    umask "$SLSKD_UMASK"
    exec "$@"
fi

# no --user supplied, neither PUID nor PGID supplied, run as root (same behavior as < 0.25.0)
#---------------------------------------------------------------------------------------
if [ -z "${PUID}" ] && [ -z "${PGID}" ]; then
    # create app dir as root, if it doesn't exist
    # no need to change the owner of anything; we can write
    mkdir -p "${SLSKD_APP_DIR}"

    if ! mountpoint -q "${SLSKD_APP_DIR}"; then
        echo "WARNING: ${SLSKD_APP_DIR} is not a bind mount or volume. Configuration and data will be lost if the container is removed."
    fi

    umask "$SLSKD_UMASK"
    exec "$@"
fi

# PUID/PGID mode; user has provided explicit user and/or group IDs to use
#---------------------------------------------------------------------------------------
PUID="${PUID:-1000}"
PGID="${PGID:-1000}"

if ! [[ "${PUID}" =~ ^[0-9]+$ ]]; then
    echo "ERROR: PUID must be a non-negative integer, got '${PUID}'."
    exit 1
fi

if ! [[ "${PGID}" =~ ^[0-9]+$ ]]; then
    echo "ERROR: PGID must be a non-negative integer, got '${PGID}'."
    exit 1
fi

# update group if needed
if [ "$(getent group slskd | cut -d: -f3)" != "$PGID" ]; then
    groupmod -o -g "$PGID" slskd
fi

# update user if needed
if [ "$(id -u slskd)" != "$PUID" ] || [ "$(id -g slskd)" != "$PGID" ]; then
    usermod -o -u "$PUID" -g "$PGID" slskd
fi

# create app dir as root, if it doesn't exist
mkdir -p "${SLSKD_APP_DIR}"

if ! mountpoint -q "${SLSKD_APP_DIR}"; then
    echo "WARNING: ${SLSKD_APP_DIR} is not a bind mount or volume. Configuration and data will be lost if the container is removed."
fi

# change owner of the the app directory if it isn't correct
# we're not checking anything other than the root, and we're not recursively
# applying the changes, which might be dangerous/unwanted and/or take forever
if [ "$(stat -c '%u:%g' "${SLSKD_APP_DIR}")" != "${PUID}:${PGID}" ]; then
    chown "${PUID}:${PGID}" "${SLSKD_APP_DIR}"
fi

umask "$SLSKD_UMASK"
exec gosu "${PUID}:${PGID}" "$@"

SCRIPT
# EOF

RUN chmod +x /entrypoint.sh

ENTRYPOINT ["/usr/bin/tini", "--", "/entrypoint.sh"]
CMD ["./slskd"]

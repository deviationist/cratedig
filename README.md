# cratedig

> **This is a modified version of slskd.  It is not maintained by, endorsed by, or affiliated with the slskd project or its author(s).**
>
> It is based on [slskd/slskd](https://github.com/slskd/slskd). What this fork changes is listed in [FORK.md](FORK.md).

cratedig is a client-server application for the [Soulseek](https://www.slsknet.org/news/) file-sharing network, built on slskd and extended for running it as the front of a music collection: search watches, table views of results and downloads, a built-in player with track analysis, comparison of downloaded copies, audio conversion, sending downloads on to a folder, share links, notifications and a phone layout.

Please do not report problems with cratedig to the slskd project. They are this fork's, not upstream's.

## Running it

There are three ways to run cratedig: as a server in Docker, as a Mac app, and as a Windows app.

### As a server

No Docker image of cratedig is published. Build the image from this repository:

```shell
docker build --build-arg VERSION="$(bin/version)" -t cratedig:local .
```

The image turns on Compare and track analysis by itself; what it sets, and how to turn each off, is in [`docs/config.md`](docs/config.md) under [Compare](docs/config.md#compare) and [Audio Analysis](docs/config.md#audio-analysis). To measure tempo
too, the build needs an rbx-sdk checkout as a build context: see
[`docs/tempo-helper.md`](docs/tempo-helper.md#in-the-docker-image). Without one the image builds and runs the same,
and measures no tempo.

Run it the way slskd is run, with the image name changed:

```shell
docker run -d \
  -p 5030:5030 \
  -p 5031:5031 \
  -p 50300:50300 \
  -e SLSKD_REMOTE_CONFIGURATION=true \
  -v <path/to/application/data>:/app \
  --name cratedig \
  --user 1000:1000 \
  cratedig:local
```

Once it is running, log in to the web UI with the default username `slskd` and password `slskd` (these are slskd's defaults, kept so an existing setup carries over) and complete the configuration.

Configuration keys, environment variables (`SLSKD_*`) and the configuration file (`slskd.yml`) keep slskd's names for the same reason.

To build from source without Docker, see [`docs/build.md`](docs/build.md).

### As a Mac app

cratedig also runs as an app on a Mac, Apple silicon or Intel (macOS 14 or later), for people who want no terminal and no configuration file. It starts the server as a child process under `--profile desktop`, shows the web UI in its own window, and updates itself. It measures each download's BPM with the tempo helper, which releases carry from 0.1.0 ([`docs/tempo-helper.md`](docs/tempo-helper.md)). Each version is a signed `.dmg` and an update feed, published as a release of this repository on a tag named `desktop-v<version>`; the latest is at [Releases](https://github.com/deviationist/cratedig/releases/latest). It is not notarized by Apple, so the first launch needs *Open Anyway* in System Settings. What it is and how it is built: [FORK.md](FORK.md#the-mac-app) and [`docs/desktop-app-plan.md`](docs/desktop-app-plan.md).

To install it, step by step: [`docs/install-mac.md`](docs/install-mac.md).

### As a Windows app

The same app for Windows 10 and 11 (x64), released together with the Mac's since 0.1.4: download `cratedig-win-Setup.exe` from [Releases](https://github.com/deviationist/cratedig/releases/latest) and open it. It installs for you alone, with no administrator prompt, and updates itself. It is not signed, so the first launch needs *More info*, then *Run anyway*. How it is built: [`windows/README.md`](windows/README.md).

## Configuration

[`docs/README.md`](docs/README.md) lists all the documentation. [`docs/config.md`](docs/config.md) is the reference: slskd's own options, plus the ones this fork adds. [`config/slskd.example.yml`](config/slskd.example.yml) is an example configuration file, and [`docs/reverse_proxy.md`](docs/reverse_proxy.md) covers running behind a reverse proxy.

## License

cratedig is licensed under the [GNU Affero General Public License v3.0](LICENSE), with the Additional Terms that slskd is distributed under. See [LICENSE](LICENSE) for the complete terms.

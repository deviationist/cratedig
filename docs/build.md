# Building slskd from Source

## Prerequisites

1. [Node.js](https://nodejs.org/en/download/current) v18 or greater (with npm 9.6 or greater)
1. [.NET SDK](https://dotnet.microsoft.com/en-us/download) 10.0

## Easy Way

The easiest way to build everything, and the method used in automated builds, is to execute the `publish` script located in the `/bin` directory.  This is a [bash](https://www.gnu.org/software/bash/) script, so you'll need to run it with a console that can execute bash scripts; any Linux terminal, Windows Subsystem for Linux, or Git Bash (installs with Git on Windows).

Review the options for this script by executing:

```
./bin/publish --help
```

You should see something similar to the following:

```
options:
-h, --help          show help
--no-prebuild       skip build and test
--runtime           a valid RID (https://docs.microsoft.com/en-us/dotnet/core/rid-catalog)
--platform          one of: linux/amd64, linux/arm64, linux/arm/v7.  overrides runtime.
--version           version for the binary. defaults to current git tag+SHA
--output            the output directory.  defaults to ../../dist/<runtime>
```

The `runtime` parameter is required, and must be a valid .NET [RID](https://docs.microsoft.com/en-us/dotnet/core/rid-catalog).  For most users this will be either `linux-x64` or `win-x64`, which will produce a 64 bit executable for Linux or Windows, respectively.

The `platform` parameter is designed to support multi-architecture Docker builds; if you'd like to author your own Dockerfile, refer to the one in the root of this repo for usage.

Output files will go to the `/dist` directory unless you specify a different location.

### Copy/Pasteable Shortcuts

Windows:

```
./bin/publish --runtime win-x64
```

macOS (Intel):

```
./bin/publish --runtime osx-x64
```

macOS (Apple/ARM):

```
./bin/publish --runtime osx-arm64
```

Linux (Typical):

```
./bin/publish --runtime linux-x64
```

Linux ([musl libc](https://wiki.musl-libc.org/projects-using-musl) distros like Alpine):

```
./bin/publish --runtime linux-musl-x64
```

If your platform is missing, review the automated build configuration in the `.github` directory for more info.

## The Mac app

The Mac app (`macos/`) is built from the same server and web UI, by scripts in `bin/` that only run on a Mac (Apple silicon). The app is universal: it runs on Apple silicon and on Intel Macs. `--arch arm64` (or `x86_64`) on each script below builds for one of them only, which is quicker:

| Script | What it does |
| ------ | ------------ |
| `bin/build-ffmpeg-macos` | Builds the LGPL-only `ffmpeg` and `ffprobe` the app carries, for each architecture, and joins them into one universal file each |
| `bin/publish-macos` | Builds the server for `osx-arm64` and `osx-x64` with the web UI, with the desktop's runtime settings (`-p:CratedigDesktop=true`), into `dist/macos/server/<arch>`. A single-file .NET server cannot be made universal, so the app carries both and starts the one for the Mac it runs on |
| `bin/build-rbx-analyze` | Builds the tempo helper, `rbx-analyze`, from rbx-sdk at the tag `rbx-sdk.env` pins, for Apple silicon and Intel Macs, with its licence notices and `SOURCE.txt`; `bin/publish-macos` runs it, or takes helpers given with `--rbx-analyze`. See [tempo-helper.md](tempo-helper.md) |
| `bin/build-macos` | Puts `dist/macos/cratedig.app` together from the shell, the server, ffmpeg and the tempo helper (`--no-tempo` leaves it out), and signs it |
| `bin/check-macos` | Runs the app's own checks (`macos/Checks`) |
| `bin/dmg-macos` | Packs the app into a `.dmg` |
| `bin/release-macos` | Makes a release: the signed app with the tempo helper, its `.dmg`, the update feed and the release notes (how to install, the `.dmg`'s SHA-256, and the link to the helper's source). It runs on the owner's Mac ([below](#releasing-the-mac-app)); the `Mac app` workflow, started by hand, runs it on a GitHub runner instead, after building the helper from rbx-sdk at the pinned tag. A published release with the helper needs rbx-sdk's repository public, as that is where its GPL source is offered; `bin/release-macos` checks this and refuses otherwise, while a draft (`desktop-v<version>-test`) goes ahead |
| `bin/make-release-keys-macos`, `bin/sparkle-tools-macos` | One-off signing and update keys; the update tools, pinned |

What the app is and how it is put together is in [desktop-app-plan.md](desktop-app-plan.md). Each script's header says what it needs and what it makes.

### Releasing the Mac app

Releases are built and published from the owner's Mac, which holds the release certificate and the update key in its login keychain. GitHub only hosts the result: the `.dmg`, the update feed the installed apps read, and the notes.

1. On `main`, clean and pulled, tag the commit and push the tag: `git tag -a desktop-v<version> -m "cratedig <version>"`, then `git push origin desktop-v<version>`. Pushing it starts nothing.
2. Have the tempo helper for both kinds of Mac at the tag `rbx-sdk.env` pins: with Rust installed, `bin/build-rbx-analyze --target <target> --output <folder>` for `aarch64-apple-darwin` and `x86_64-apple-darwin`; or the two binaries rbx-sdk's `helper` workflow built for that tag, checked against their `.sha256` files.
3. `bin/release-macos <version> --publish --rbx-analyze <arm64 helper> --rbx-analyze <x86_64 helper>`. It refuses a checkout that is not clean or not on the tag, a certificate or update key other than the app's, and, with the helper, a tag of rbx-sdk whose source cannot be downloaded without credentials. With `--draft` the release is seen only by the repo's owners.
4. Check the release from its public addresses: the `.dmg`'s SHA-256 against the notes, the app in it with `codesign --verify --deep --strict`, and `releases/latest/download/appcast.xml` naming the new version.

Where the owner's Mac is not available, the `Mac app` workflow does steps 2 and 3 on a GitHub runner: `gh workflow run macos.yml --ref desktop-v<version>`, after step 1.

## Hard Way

Your best bet will be to review the scripts in the `/bin` directory, but if your goal is to do this the hard way you've probably seen those and don't trust them for some reason.

slskd is composed of two separate parts; a front-end React project in the `/web` directory that was bootstrapped with `create-react-app`, and a .NET project in the `/slskd` directory that's a fairly basic .NET Web API project.  The front-end project is built into a set of static html, css and JavaScript files and the .NET application serves them to clients (and services API requests).

By default, the .NET project expects the static content to reside in the `wwwroot` directory beside the executable, but this can be changed in the configuration.  Assuming `wwwroot` is acceptable, you'll need to:

1. Build the React application within the `/web` directory using some variation of `npm build`
1. Publish the .NET application using some variation of `dotnet publish`
1. Move the static content from the React application into a `wwwroot` beside the built slskd executable

Running the executable should create any necessary directories or files.  The example configuration won't be copied to the default location unless it is placed in a `config` directory beside the executable before the first execution.
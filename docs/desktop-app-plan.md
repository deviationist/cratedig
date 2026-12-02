# Plan: cratedig as a Mac app

Status, on `feature/desktop-app`: Phase 0 is measured. The bundled ffmpeg and the
Mac server folder are built (`bin/build-ffmpeg-macos`, `bin/publish-macos`). The
desktop preset, the gate and the app itself are not started yet.

## Goal

The same project runs two ways:

- **On a server** (today): the Docker image, always on, behind nginx, an Argo
  tunnel or anything else. Nothing about this changes.
- **On a Mac, only while it is open**: one app for friends who use SoulseekQt or
  Nicotine+ today and are not technical. No terminal, no config file, no login
  page, no ffmpeg to install. Downloads land in their own Downloads folder.

Accepted up front: the Mac app works only while the Mac is awake and the app is
running, just as SoulseekQt and Nicotine+ do. It is not released through Apple:
no Developer ID and no notarization. On first launch, whoever installs it clicks
*Open Anyway* in System Settings → Privacy & Security, once.

## Rules that keep it agnostic

1. **Every change is an option, and its default is today's behaviour.** Nothing
   the Mac app needs is a code path only the Mac takes. Each change (which files
   the player sends untouched, how duplicate names are numbered, which file-name
   rules apply, whether runtime statistics are collected, ...) is an option the
   Docker deployment never sets. Its default keeps that deployment exactly as it
   is.
2. **`desktop` is a preset, chosen at startup.** `--profile desktop` applies a
   set of option values (the tables below) beneath anything the user configures,
   and locks the server-only features off. `server`, the default, applies
   nothing. Running the Docker image is unchanged, and a test proves that
   `server` resolves to exactly today's defaults.
3. **One server binary, one web build.** There is no `#if MACOS` and no separate
   build: the same `slskd` and the same web UI run in both, and only the
   configuration differs.
4. **The gate is enforced on the server.** In `desktop`, a gated feature cannot
   be switched on from the UI, the config file or the API. Hiding it in the UI
   comes on top of that, not instead of it.
5. **Mac-specific code lives in a few places only:** `macos/` (the app shell),
   the `bin/*-macos` scripts (building ffmpeg, publishing, assembling the app) and
   `.github/workflows/macos.yml` (releases).
6. **Upstream merges stay cheap.** The gate is an extra layer (an attribute on
   controllers, one list of features, one step that adjusts the options).
   Upstream's files are edited as little as possible.

## How the app is put together

```
cratedig.app/Contents/
  MacOS/cratedig              Swift shell: window, menu bar, Dock, notifications
  Resources/server/slskd      the same server as the Docker image, built for osx-arm64
  Resources/server/libe_sqlite3.dylib   beside it, not unpacked into ~/.net at first run
  Resources/server/wwwroot    the web UI
  Resources/ffmpeg/ffmpeg     LGPL, no external libraries, audio only: 4 MB each
  Resources/ffmpeg/ffprobe
  Resources/LICENSE, NOTICE, ffmpeg licence and source pointer
  Frameworks/Sparkle.framework  updates
```

At launch the shell:

1. Starts `server/slskd` **as its own child process**, with `--profile desktop`,
   its folders (see *Filesystem*), the bundled ffmpeg's path, and the same
   memory settings the Docker image uses (`DOTNET_gcServer=0`,
   `DOTNET_GCConserveMemory=9`). Running it as a child matters: macOS asks for
   folder permission in cratedig's name, and the permission belongs to the app.
2. Has the server listen on `127.0.0.1` only, on a **fixed port chosen at first
   run and stored** (with a fallback if that port is taken). The port has to
   stay the same: the UI keeps its settings (sort order, columns, views) per
   address, and a new port at every launch would reset them.
3. Waits for `/health`, then logs the window in with credentials generated at
   first run and kept in a file only the user can read. The friend never sees a
   login page, and the web interface is not open to anyone else on the network.
   (Today it listens on every network the Mac is on, with login `slskd`/`slskd`:
   `Core/Options.cs:2741`.)
4. Shows the web UI in a `WKWebView`. That is Safari's engine, which the phone
   version was already tested against.
5. When the window closes, **destroys the web view**, so no UI polls, draws or
   holds memory. The server keeps running in the menu bar. On Quit it stops the
   server (SIGTERM, then waits). If the server crashes, the shell restarts it a
   few times with increasing pauses, then shows what went wrong.

## Phase 1: the profile and the gate

### Mechanism

- **`profile` startup option:** `--profile` / `SLSKD_PROFILE`. It needs a
  restart to change, and it cannot be set from the UI or the YAML file. The
  application state includes the profile and the list of features that are
  available.
- **One list of features** saying which profile each one exists in. In
  `desktop`, the options step forces those features off and logs that once. It
  never fails startup, because a friend cannot repair a config file.
- **Controllers carry `[Profile(...)]`.** In a profile that doesn't have them,
  their endpoints answer 404 and their background services don't start.
- **`ProfileGateTests`**, in the style of `EndpointRoleTests`: every controller
  must be classified. A new controller fails the test until someone decides
  which profile it belongs to, so no new feature can quietly assume an
  always-on server.
- **The UI** asks the server what is available through one `can(feature)`
  helper, instead of reading options here and there.

### Which feature goes where

| `server` only (needs to be reachable, or always running) | Why |
|---|---|
| Share links | Strangers open them; a closed laptop serves nothing. They also need a public address. |
| Mail, and the "ignore this file" link in it | The link points back at the server. Mail also needs SMTP set up. |
| ntfy, Pushbullet, webhooks | Pushing to a phone from a server. The Mac gets its own notifications. |
| "Soulseek connection lost" alerts | Closing a laptop lid would set them off constantly. |
| Downloading a finished file through the browser, and zips of a selection | The files are already on the Mac. Replaced by *Show in Finder*. |
| The installable web app: home-screen install, offline page, service worker, "new build" prompt, pull-to-refresh | The Mac app updates itself. |
| Relay, FTP, VPN (Gluetun), OneTagger, Prometheus/Loki, Swagger | Server integrations. |
| The YAML editor, users and API keys | Replaced by a desktop settings page and the automatic login. |

| In both, but works differently on the desktop | How |
|---|---|
| Search watches | They already cope with downtime: a run missed while the app was closed happens **once** at the next start (`Search/Watches/WatchService.cs:756`). Results go to a Mac notification instead of mail. The UI says "runs while cratedig is open". `download_limit` still caps automatic downloads. |
| Private message and room mention alerts | The same delay rules, sent to a new `desktop` channel instead of mail or ntfy. |
| Player: original files | Today the player sends a file untouched only if it is FLAC, MP3, Ogg, Opus or WAV and the browser says it plays that format (`Player/API/PlayerController.cs:168`, `web/src/lib/player/formats.js`). Everything else, AIFF included, is converted. A new option `player.originals` holds that list, with today's list as the default. The desktop preset adds AIFF and M4A, because the Mac's web view plays them (measured: AIFF, WAV, FLAC, MP3, M4A with AAC or ALAC, Ogg Vorbis and Opus all play; WMA, APE and WavPack do not). On the desktop nearly nothing is converted; the rest becomes AAC, which is what WebKit asks for anyway (`audioGraph.js:95`). The browser still has the final word, and the existing fallback converts a file that fails to load. *To check:* whether the player's level meter reads an AIFF original inside the web view (it reads silence from Opus on an iPhone). |
| Update check | Today it compares against **slskd's** releases (`Common/GitHub.cs:45`; FORK.md lists this as still open). It should point at cratedig's releases in both profiles. On the desktop Sparkle shows it. |

Everything else is unchanged: search, downloads, uploads, browse, chat, rooms,
table views, player, comparison, and removing a download together with its file.

### The desktop preset

Each row is an option. *Exists* means the option is already there and only the
preset sets it; *new* means it has to be added, with today's behaviour as its
default.

| Option | Today (and in Docker) | Desktop preset | Why |
|---|---|---|---|
| `soulseek.distributed_network.disable_children` (exists) | relays to up to 25 (`Options.cs:2697-2706`) | doesn't relay | Fewer wakeups and less traffic. Other users can still search the friend's files. |
| `web.ip_address` (exists) | every interface | `127.0.0.1` | Nobody else on the network reaches the web UI. |
| `shares.cache.workers` (exists) | one per CPU core | 2 | A first scan shouldn't spin the fans. |
| `player.ffmpeg`, `player.ffprobe` (exist) | found on the `PATH` | the bundled binaries' full paths | Friends don't have ffmpeg. |
| `player.originals` (new) | flac, mp3, ogg, opus, wav | adds aiff, aif, m4a | See *Player: original files*. |
| `metrics.runtime_stats` (new) | on (`Program.cs:1535` starts them whatever `metrics.enabled` says) | off | Listening to runtime events costs CPU and nobody reads them on a Mac. **Check first** whether the dashboard uses them. |
| Garbage collector (runtime settings, not options) | the Web SDK turns on server GC; the Docker image switches it off with environment variables | the app sets the same environment variables | Measured: a native build left on server GC grows to 677 MB after one search and stays there. See *Phase 0*. |

Exit criteria: `--profile desktop` in a browser shows only what's in the
tables; the gated endpoints answer 404; the Docker image and the existing tests
behave as before; `ProfileGateTests` passes.

## Phase 2: Filesystem

| Location | What | Visible to the friend |
|---|---|---|
| `~/Downloads/cratedig/<album folder>/` | Finished downloads, in a folder named after the other user's folder. This is today's `${SOURCE_DIRECTORY}` pattern (`Options.cs:1598`). | Yes: Finder, the Downloads stack in the Dock |
| `~/Library/Application Support/cratedig/` | Settings, database, logs, partial downloads, player cache | No |
| Folders they share, e.g. `~/Music` | Only read | Their own files |

- **The shell passes every folder explicitly.** The internal name is `slskd`
  (`Program.cs:116`), so left to its defaults everything, downloads included,
  would land in a hidden `~/Library/Application Support/slskd/`.
- **Permissions (macOS privacy):** Downloads, Documents, Desktop and external or
  network drives need the user's consent. Setup triggers the prompt on a screen
  that explains why. If access is refused, the server's startup check fails
  (`Program.cs:1924`). The shell catches that and shows "cratedig needs access to
  your Downloads folder", with a button that opens the right System Settings
  page.
- **Stable signing identity:** the app is signed with a self-made certificate,
  not left unsigned, so the permission survives updates (it is tied to the app's
  identity).
- **Names that look wrong in Finder:**
  - Names are cleaned with Linux rules on a Mac, so a `:` gets through and
    Finder shows it as `/`. A leading `.` hides a folder in Finder. On macOS,
    replace both.
  - A second file with the same name becomes `Track_638712345678901234.flac`
    (`Files/FileService.cs:660`). Offer Finder's style, `Track (2).flac`. Nothing
    is overwritten today, including `Track.flac` against `track.flac` on a
    case-insensitive Mac disk. Keep it that way, with a test.
  - Both are options (for example `transfers.download.duplicate_names:
    timestamp | numbered` and a file-name rule set), with today's behaviour as the
    default. The desktop preset picks the Finder-friendly ones. The Docker
    deployment can opt in later, or not at all.
- **Shares on an external drive that isn't plugged in** should show as "not
  connected" rather than break the scan of the other shares. *To check:* what the
  scan does today in that case.
- **Show in Finder:** the page asks the shell through a WebKit message handler.
  The shell finds the file through the API and only reveals files inside the
  downloads folder.

## Phase 3: the Mac shell (`macos/`)

- A Swift package, AppKit with SwiftUI where it fits. It builds with the Command
  Line Tools, so full Xcode isn't required.
- **Menu bar:** open the window, number of active downloads, pause/resume, Quit.
  Open decision: does closing the window keep cratedig running here, or quit it?
  (Recommended: keep running, with Quit in this menu.)
- **Dock badge:** unread chats and room mentions.
- **Notifications:** the server's new `desktop` channel is a local event stream
  the shell subscribes to, and the shell posts them as macOS notifications.
  *Risk to test early:* whether notifications work for an app signed with a
  self-made certificate.
- **Keeping the Mac awake:** App Nap is turned off and sleep is held off only
  **while transfers are running**. Both are released as soon as nothing is
  moving.
- **Mac behaviour:** standard keyboard shortcuts (⌘F search, ⌘, settings, ⌘W
  close window, ⌘Q quit), links to other sites open in the browser, and
  dragging a finished file out to Finder.

## Phase 4: First run and settings

1. Welcome: what cratedig is, and "quit Nicotine+/SoulseekQt first". The same
   account logged in twice keeps logging itself out.
2. Soulseek account: an existing username and password (a new name registers
   itself on first login, as in other clients).
3. Downloads folder: `~/Downloads/cratedig` unless they choose another, with the
   permission prompt explained.
4. Shared folders, picked with Finder's folder picker. *Share my downloads* is
   ticked by default, because people who share nothing get blocked on Soulseek.
5. Optional: import these settings from Nicotine+ if it is installed.

The **desktop settings page** replaces the YAML editor: account, folders,
shares, speed limits, upload slots, notifications. It writes through the same
options the YAML holds.

## Phase 5: Connectivity

- **NAT-PMP/UPnP port mapping in the server**, for both profiles. slskd has none
  today, and Nicotine+ does it automatically. Without it, friends get fewer
  results and fewer people can download from them than they're used to. Show
  whether the port is open in the menu bar and on the dashboard. This would also
  be useful upstream, as a `pr/feat-port-mapping` branch.
- **Listen port:** 50300, falling back to another port if it's taken.

## Phase 6: Distribution and updates

- **ffmpeg (done: `bin/build-ffmpeg-macos`):** ffmpeg 9.1 from source with a
  pinned checksum, LGPL, no external libraries. It has the decoders and the
  demuxers that `MediaTool`'s whitelist allows, PCM output, the hash output and
  the built-in AAC encoder. Each binary is 4 MB, builds in under a minute, and
  links only to libraries every Mac has. Its licence and source pointer go
  beside it. Checked against all 14 formats the player accepts (APE can't be
  produced to test with) using the server's own argument lists: probing,
  waveform, analysis and comparison decoding, hashing, and conversion to AAC.
- **Server folder (done: `bin/publish-macos`):** the same server, for
  `osx-arm64`, with SQLite's library beside the executable instead of unpacked
  into `~/.net` at first run. Checked: it runs with a bare environment (no
  Homebrew), takes the bundled ffmpeg through configuration, and creates nothing
  in the home folder.
- **Signing:** a self-made code-signing certificate, created once and stored as
  a CI secret.
- **Updates:** Sparkle 2, with its own free EdDSA key. The appcast is a GitHub
  Release asset. *Verify:* that updates installed through Sparkle don't trigger
  *Open Anyway* again.
- **Release:** a `macos.yml` workflow on a macOS runner, run on a tag. It builds
  the web UI, publishes the server for `osx-arm64`, builds the shell, puts the
  app together, signs it, and makes a `.dmg` whose window shows how to get past
  *Open Anyway* in pictures.
- **Docs:** README ("no binaries are published" stops being true), a FORK.md
  section, and an About window that links to the source (the AGPL requires it)
  and says "a modified version of slskd" (FORK.md → *Name and identity*).
- **Apple Silicon only.** macOS 26 was the last version for Intel Macs. An Intel
  build is possible later as a separate `.dmg`.

## Phase 0: measured (2026-12-02)

The native `osx-arm64` server on an M3 Pro (18 GB), logged in to a test account,
**no shares**, no downloads. Memory is macOS's footprint (`top`'s `MEM`, which
Activity Monitor shows); CPU is the share of one core.

**Server alone (window closed):**

| | Native default (server GC) | Docker's settings (workstation GC, conserve memory) |
|---|---|---|
| Web UI answering / logged in | 4 s / 5 s | 2 s / 2 s |
| Memory, idle 4 min | 234 MB, still climbing to 276 | **155 MB, flat** |
| Memory after one search (≈3,000 files) | **677 MB, and it stays** | 323 MB at peak, back to 233 |
| CPU while idle | ~2% | ~2.5% |
| CPU during the search | ~20% | ~18% |

**Window open** (a `WKWebView` host stepping through dashboard, searches, a
search with results, downloads, chat; workstation GC):

| Process | Memory | CPU |
|---|---|---|
| Server | ~230 MB | 2.6-3.7% |
| Web content (the page) | 150-240 MB (peak 260) | 2.4-5.2% (search results highest) |
| WebKit GPU + networking | ~30 MB | under 1% |
| App shell | ~26 MB | ~0% |
| **Total** | **~450-500 MB** | **~5-9%** |

What this means:

- **Memory is fine**, provided the GC settings come with the app. The preset sets
  them.
- **Battery:** about 2.5% of one core while idle and connected, and 5-9% with the
  window open. That's acceptable but not negligible. Closing the window should
  destroy the web view (already planned). Where the idle 2.5% goes still needs
  a profile before Phase 1 ends.
- **Not yet measured:** a real share (the share cache is held in memory), other
  users relaying searches through it (none connected in 4 minutes), downloads,
  and a Downloads page with a long list. These are for Phase 7. Nicotine+ hasn't
  been measured for comparison (it isn't installed here).
- **Self-contained:** the server links only to system frameworks. SQLite now
  sits beside the binary instead of being unpacked into the home folder. ffmpeg
  is bundled (Phase 6, done early).

Go: nothing measured argues against the app.

## Order, and size of each step

| # | Phase | Size | Where it is used |
|---|---|---|---|
| 0 | Measure (done) | S | the go/no-go decision |
| 1 | Profile and gate | M | both profiles, browser-testable |
| 2 | Filesystem fixes | S | both profiles (naming), desktop (paths, permissions) |
| 3 | Mac shell | M | Mac |
| 4 | First run and settings | M | Mac (settings page in the web UI) |
| 5 | Port mapping | M | both profiles |
| 6 | Distribution and updates | M | Mac |
| 7 | Daily use: on this Mac for a week next to Nicotine+, then one friend | — | the decision to hand it out |

Branches: everything goes on `feature/desktop-app` until Phase 7 says it holds.
Pieces that stand on their own (the naming fixes, port mapping) are split into
their own `fix/` or `pr/` branches when they're done.

## Risks and unknowns

- Whether notifications work for an app signed with a self-made certificate
  (check in Phase 3, early).
- Whether Sparkle updates avoid *Open Anyway* without notarization (check in
  Phase 6, before relying on it).
- Whether the dashboard depends on the runtime statistics the desktop switches
  off.
- The web UI inside `WKWebView`: audio meters via Web Audio, file drag-out,
  keyboard focus. It is tested on iPhone Safari, not inside an app's web view.
- Upstream merges touching the gated controllers: the attribute layer keeps the
  conflicts small, but every merge has to keep `ProfileGateTests` green.
- Maintaining ffmpeg: a pinned version, rebuilt when security fixes come out.

## Open decisions

1. Closing the window: keep running in the menu bar (recommended) or quit?
2. Oldest macOS version to support: this decides which Macs your friends can use.
3. Is a Nicotine+ settings import worth it, or is a four-step setup enough?

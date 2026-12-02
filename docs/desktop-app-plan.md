# Plan: cratedig as a Mac app

Status, on `feature/desktop-app`: Phase 0 is measured. The bundled ffmpeg and the
Mac server folder are built (`bin/build-ffmpeg-macos`, `bin/publish-macos`).
Phase 1's profile, preset, locks and `player.originals` are built and tested.
The app itself is not started yet.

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

### Mechanism (built)

- **`--profile` / `SLSKD_PROFILE`** is read by `Program` before any
  configuration, so it never comes from the YAML file. An unknown name stops
  startup with a message. The options API reports it as `profile`, for the UI.
- **`Profiles`** (`src/slskd/Core/Profiles.cs`) holds it all in one place:
  - the **preset**, an in-memory source added directly after the defaults,
    beneath everything the user configures;
  - the **locks**, an in-memory source added after the run-time overlay, above
    everything;
  - **`ServerOnlyControllers`**, left out of MVC by an application feature
    provider, so their routes are never mapped and answer 404.
- **No feature's own code changes.** Share links and relay already refuse when
  their option is off; the locks set those options.
- **`ProfilesTests`**: every controller has been decided on (a new one fails
  until it is); `server` adds no configuration at all; every desktop key names a
  real option (a typo would otherwise change nothing, silently); the preset
  yields to the user's configuration; the locks hold against it, environment and
  command line included; the controller filter; and `player.originals`' default
  and validation.
- **The UI** keeps reading options as it did; a locked feature simply shows as
  off. A `can(feature)` helper is not needed yet. Revisit in Phase 3, for the
  parts the UI decides on its own (the installable-web-app bits).

Checked against the published server: with no profile, share links and metrics
switched on through the environment are on, and the UI listens on every
interface, as today. With `--profile desktop`, the same environment leaves them
off, `/api/v0/links` answers 404, the UI listens on `127.0.0.1` only, and the
preset's values are in place.

### Which feature goes where

The rule: **lock only what cannot work** on a machine that is on some of the
time and that nobody else can reach. A feature that works but needs setting up
stays as it is, off unless configured, so the user can still turn it on.

| Locked off under `desktop` | Why |
|---|---|
| Share links (`transfers.share_links.enabled`) | Strangers open them, whenever they choose; a closed laptop serves nothing. |
| Relay (`relay.enabled`) | A controller and its agents reach each other across machines. |
| Metrics endpoint (`metrics.enabled`) | Prometheus pulls from an address it can always reach. |
| VPN (`integrations.vpn.enabled`) | The Gluetun integration is a container beside a container. |
| "Soulseek connection lost" alerts | A laptop closing its lid or changing network is not news. |

| Not locked: off unless configured | Note |
|---|---|
| Mail, ntfy, Pushbullet, webhooks, scripts, FTP, OneTagger, Loki, Swagger | They all work while the app is open. Friends will never configure them, and the desktop UI won't offer them. The "ignore this file" link in a watch mail points at the web UI's address, which on the desktop is `127.0.0.1`, so it only works on that Mac. |

| For the app's own UI (Phases 3 and 4) | |
|---|---|
| Downloading a finished file through the browser (`remote_file_retrieval`, off by default) | Replaced by *Show in Finder*. |
| The installable web app: home-screen install, offline page, service worker, "new build" prompt, pull-to-refresh | Mostly inert in a web view (no standalone mode, no service worker). *To check:* the "new build" prompt's five-minute poll. |
| The YAML editor (`remote_configuration`, off by default), users, API keys | Replaced by the desktop settings page and the automatic login. |

| In both, but works differently on the desktop | How |
|---|---|
| Search watches | They already cope with downtime: a run missed while the app was closed happens **once** at the next start (`Search/Watches/WatchService.cs:756`). Results go to a Mac notification instead of mail. The UI says "runs while cratedig is open". `download_limit` still caps automatic downloads. |
| Private message and room mention alerts | The same delay rules, sent to a new `desktop` channel instead of mail or ntfy. |
| Player: original files (built) | Before this, the player sent a file untouched only if it is FLAC, MP3, Ogg, Opus or WAV and the browser says it plays that format (`Player/API/PlayerController.cs:168`, `web/src/lib/player/formats.js`). Everything else, AIFF included, was converted. The new option `player.originals` holds that list, with today's list as the default. The desktop preset adds AIFF and M4A, because the Mac's web view plays them (measured: AIFF, WAV, FLAC, MP3, M4A with AAC or ALAC, Ogg Vorbis and Opus all play; WMA, APE and WavPack do not). On the desktop nearly nothing is converted; the rest becomes AAC, which is what WebKit asks for anyway (`audioGraph.js:95`). The browser still has the final word, and the existing fallback converts a file that fails to load. *To check:* whether the player's level meter reads an AIFF original inside the web view (it reads silence from Opus on an iPhone). |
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
| `web.https.disabled`, `web.https.ip_address` (exist) | on, every interface | off, and `127.0.0.1` if turned back on | HTTPS has its own listener and address (`Program.cs:653`); left alone it would put the UI on the network over HTTPS whatever `web.ip_address` says. |
| `shares.cache.workers` (exists) | one per CPU core | 2 | A first scan shouldn't spin the fans. |
| `player.ffmpeg`, `player.ffprobe` (exist) | found on the `PATH` | the bundled binaries' full paths | Friends don't have ffmpeg. |
| `player.originals` (new) | flac, mp3, ogg, opus, wav | adds aiff, aif, m4a | See *Player: original files*. |
| `metrics.runtime_stats` (new) | on (`Program.cs:1535` starts them whatever `metrics.enabled` says) | off | Listening to runtime events costs CPU and nobody reads them on a Mac. Checked: the dashboard does not use them; it reads `process_*` and `dotnet_total_memory_bytes`, which come from the default collectors. |
| Thread pool spinning (runtime setting, not an option): `DOTNET_ThreadPool_UnfairSemaphoreSpinLimit=0` | workers spin before they sleep | the app sets it | Measured: idle CPU 3.2% → 1.9% (see *Where the idle CPU goes*). |
| Garbage collector (runtime settings, not options) | the Web SDK turns on server GC; the Docker image switches it off with environment variables | the app sets the same environment variables | Measured: a native build left on server GC grows to 677 MB after one search and stays there. See *Phase 0*. |

Exit criteria, met: under `--profile desktop` the locked endpoints answer 404
and the preset is in place; with no profile everything is as before; the full
web suite (767 tests) passes, and the server suite passes except two
`PlayableFileTests` that fail on macOS only (see *Risks*). Where the idle CPU
goes is found and mostly fixed (see *Phase 0* → *Where the idle CPU goes*).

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

### Where the idle CPU goes (measured in Phase 1)

Each run is the desktop profile, idle, sampled for 2 minutes after a minute's
warm-up:

| Run | CPU (one core) |
|---|---|
| Not logged in to Soulseek | 0.58% |
| Logged in, distributed network off (nobody's searches reach us) | 0.66% |
| Logged in, as the desktop runs (searches reach us from our parent; we relay none) | 2.75% |

So ~2.1 points are other users' searches arriving, which is what makes the
user's files findable. macOS's `sample` shows what that costs: about 740 ms in
40 s spent by thread pool workers **spinning** (`swtch_pri`, `SpinWait`,
`SwitchToThread`) between items of work, and about 20 ms actually searching
the share index in SQLite. A search arrives every few milliseconds; each wakes
a worker that finishes in microseconds and then spins in case more follows.

`DOTNET_ThreadPool_UnfairSemaphoreSpinLimit=0` tells workers to sleep at once.
Four alternating runs: 3.09%, **2.09%**, 3.31%, **1.73%**, so 3.2% → 1.9% on
average. It is an environment variable, like the GC settings, so the app sets
it and Docker is untouched. *To check in Phase 7:* throughput while
downloading at full speed, where spinning can help.

Memory: of ~155 MB, the managed heap is ~20 MB (6 MB gen0, 11 MB gen2, 1 MB
large objects). The rest is the runtime and the code of the 184 assemblies it
loads.

Seen along the way: the runtime counts about one `SqliteException` a second
while idle, which nothing logs. It costs nothing measurable, but something is
failing quietly. *To find:* collect exception events with stacks.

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
- Two `PlayableFileTests` fail on macOS, on this branch and before it: the
  temporary folder is `/var/...`, which resolves to `/private/var/...`, and the
  tests expect the unresolved path. Linux CI never sees it. A macOS CI job
  (Phase 6) needs them fixed first.

## Open decisions

1. Closing the window: keep running in the menu bar (recommended) or quit?
2. Oldest macOS version to support: this decides which Macs your friends can use.
3. Is a Nicotine+ settings import worth it, or is a four-step setup enough?

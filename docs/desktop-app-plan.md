# Plan: cratedig as a Mac app

Status (2026-12-04): Phases 0 to 5 are built.

- **The app:** `bin/build-macos` makes `dist/macos/cratedig.app`: its server
  as a child under `--profile desktop`, the UI logged in under the page's own
  menu as the title bar, the first-run setup, Settings in tabs (General,
  Account, Sharing, Downloads, Conversion, Network), Now Playing and the media
  keys with native playback, notifications, a Dock badge, Find, Show in
  Finder, dragging a download out to Finder, the Mac kept awake while files
  transfer, and the router port opened for Soulseek.
- **Phase 3 and 4's lists** are done, the listening port in Settings included.
- **Phase 5** waits for a router that opens the port, a friend's.
- **Phase 6:** 0.1.0, the first release, is published (2026-12-11), with the
  tempo helper. Releases are built on the owner's Mac; the workflow is a
  fallback started by hand ([build.md](build.md#releasing-the-mac-app)).
- **BPM** from the `rbx-analyze` helper is in `main`, and releases carry it
  from 0.1.0; its source is offered through rbx-sdk's public repository at the
  pinned tag, so a published release waits for that repository to be public
  (see Phase 6).
- **Windows:** the app has its own plan, `docs/plans/windows-app.md`; its
  slices W0 to W7 are built and in `main`. The rest, releases included, is
  planned from a Linux build host and a Windows VM (that plan's *Working from
  a Linux build host*).
- **Intel Macs** (2026-12-06): the app is universal. The shell, ffmpeg and the
  tempo helper are each one file holding both architectures; the server is
  built twice (`server/arm64`, `server/x86_64`) and the shell starts its own.
  Tried under Rosetta 2 on Apple Silicon (the shell and the Intel server ran
  translated, and the server served the UI), not yet on an Intel Mac. Under
  Rosetta the server's ffmpeg and helper still start their Apple Silicon half,
  so their Intel halves were run on their own: ffmpeg converted to FLAC, MP3
  and AAC, and the helper gave its version line.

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
   set of option values ([config.md, *Profiles*](config.md#profiles)) beneath
   anything the user configures,
   and locks the server-only features off. `server`, the default, applies
   nothing. Running the Docker image is unchanged, and a test proves that
   `server` resolves to exactly today's defaults.
3. **One server, one web build, and the desktop is opt-in at build time.** There
   is no `#if MACOS`: the same code and the same web UI run in both. The Mac
   build (`bin/publish-macos`) opts in with `-p:CratedigDesktop=true`, which
   builds the desktop's runtime settings (GC, thread pool) into its server, and
   its app starts the server with `--profile desktop`. No other build sets
   either, so the Docker image, `bin/build` and `bin/publish` produce exactly
   what they did. `ProfilesTests` pins every new option's default to how it was
   before.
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
  Resources/server/arm64/slskd    the same server as the Docker image, built for osx-arm64
  Resources/server/x86_64/slskd   and for osx-x64 (Intel); the shell starts the one it was compiled for
  Resources/server/<arch>/libe_sqlite3.dylib   beside it, not unpacked into ~/.net at first run
  Resources/server/<arch>/wwwroot the web UI
  Resources/ffmpeg/ffmpeg     LGPL, audio only, LAME for MP3; universal (arm64 and x86_64 in one file)
  Resources/ffmpeg/ffprobe
  Resources/rbx/rbx-analyze   the BPM helper (docs/tempo-helper.md), universal, with VERSION, TARGET, its licences and
                              source pointer; laid out by bin/build-rbx-analyze (`bin/build-macos --rbx-analyze <file>`
                              once per architecture), left out with `--no-tempo`; releases carry it from 0.1.0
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
   first run and kept in a file only the user can read. Each start gives the
   server a new key (`CRATEDIG_HEALTH_KEY`), and before every login the server
   must prove on `/health` that it holds it (`HealthProof.swift`): another
   program on the port is never sent the password. The friend never sees a
   login page, and the web interface is not open to anyone else on the network.
   (Without the profile it listens on every network the Mac is on, with login
   `slskd`/`slskd`: the defaults of `web.ip_address` and
   `web.authentication.username` and `password` in `Core/Options.cs`.)
4. Shows the web UI in a `WKWebView`. That is Safari's engine, which the phone
   version was already tested against.
5. When the window closes, **destroys the web view**, so no UI polls, draws or
   holds memory. The server keeps running in the menu bar (unless Settings says
   closing the window quits: see *Settings* below). On Quit it stops the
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
time and that nobody else can reach, and what the app does another way. A
feature that works but needs setting up stays as it is, off unless configured,
so the user can still turn it on.

| Locked off under `desktop` | Why |
|---|---|
| Share links (`transfers.share_links.enabled`) | Strangers open them, whenever they choose; a closed laptop serves nothing. |
| Relay (`relay.enabled`) | A controller and its agents reach each other across machines. |
| Metrics endpoint (`metrics.enabled`) | Prometheus pulls from an address it can always reach. |
| VPN (`integrations.vpn.enabled`) | The Gluetun integration is a container beside a container. |
| "Soulseek connection lost" alerts | A laptop closing its lid or changing network is not news. |
| Downloading a finished file through the browser (`remote_file_retrieval`) | It copies the file from the Mac to the same Mac; *Show in Finder* goes to it where it is. Locked by the owner's decision (2026-12-03), so it cannot be turned on in Advanced either. Docker keeps it, off by default: there the browser is usually on another machine. |

| Not locked: off unless configured | Note |
|---|---|
| Mail, ntfy, Pushbullet, webhooks, scripts, FTP, OneTagger, Loki, Swagger | They all work while the app is open. Friends will never configure them, and the desktop UI won't offer them. OneTagger inside the app is a later plan: [`plans/onetagger-desktop.md`](plans/onetagger-desktop.md). The "ignore this file" link in a watch mail points at the web UI's address, which on the desktop is `127.0.0.1`, so it only works on that Mac. |

| For the app's own UI (Phases 3 and 4) | |
|---|---|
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

The preset's options, their desktop values and why each is set have one home:
[config.md, *Profiles*](config.md#profiles). Each option it sets keeps its own
default for a server, and `ProfilesTests` pins those defaults. What this plan
adds to that page:

- **Set by the app, not the preset:** the bundled ffmpeg and ffprobe
  (`player.ffmpeg`, `player.ffprobe`; friends don't have ffmpeg), the folders,
  and the choices in Settings, as `SLSKD_*` variables (*Phase 4*). Settings
  can turn off two things the preset turns on: Convert ("Offer to convert
  finished downloads") and the BPM written into files ("Write the measured
  BPM into downloads that have none", shown where the app carries the tempo
  helper).
- **`web.https.*`:** HTTPS has its own listener and address (`Program.cs`);
  left alone it would put the UI on the network over HTTPS whatever
  `web.ip_address` says.
- **`metrics.runtime_stats` off:** the server listens to runtime events
  whatever `metrics.enabled` says, which costs CPU. Checked: the dashboard does
  not use them; it reads `process_*` and `dotnet_total_memory_bytes`, which
  come from the default collectors.
- **`web.default_table_view`** is a default, not an instruction: a browser
  where the toggle has been used keeps its own choice, as with transfers'
  default sort.
- **Runtime settings, not options,** built into the Mac server with
  `-p:CratedigDesktop=true` (the Docker image sets the GC ones with
  environment variables):
  - thread pool spinning off
    (`System.Threading.ThreadPool.UnfairSemaphoreSpinLimit=0`). Measured: idle
    CPU 3.2% → 1.9% (see *Where the idle CPU goes*);
  - workstation GC with `ConserveMemory=9`, where the Web SDK turns on server
    GC. Measured: a native build left on server GC grows to 677 MB after one
    search and stays there (see *Phase 0*).

Exit criteria, met: under `--profile desktop` the locked endpoints answer 404
and the preset is in place; with no profile everything is as before; the full
web suite (767 tests) passes, and the server suite passes except two
`PlayableFileTests` that fail on macOS only (see *Risks*). Where the idle CPU
goes is found and mostly fixed (see *Phase 0* → *Where the idle CPU goes*).

## Phase 2: Filesystem

| Location | What | Visible to the friend |
|---|---|---|
| `~/Downloads/cratedig/<album folder>/` | Finished downloads, in a folder named after the other user's folder. This is today's `${SOURCE_DIRECTORY}` pattern (`transfers.download.destination.subdirectory`'s default, in `Options.cs`). | Yes: Finder, the Downloads stack in the Dock |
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
- **Names that look wrong in Finder (built):**
  - Names are cleaned with Linux rules on a Mac, so a `:` gets through and
    Finder shows it as `/`. A leading `.` hides a folder in Finder. On macOS,
    replace both.
  - A second file with the same name becomes `Track_638712345678901234.flac`
    (`Files/FileService.cs:660`). Offer Finder's style, `Track (2).flac`. Nothing
    is overwritten today, including `Track.flac` against `track.flac` on a
    case-insensitive Mac disk. Keep it that way, with a test.
  - Both are options, with today's behaviour as the default:
    `transfers.download.destination.exists` gained a third value, `number`, beside
    `rename` (still the default) and `overwrite`; and
    `transfers.download.destination.finder_names` (off by default) replaces a
    colon and a leading dot in the names of downloaded files and folders
    (`Transfers/Downloads/FinderNames.cs`). The desktop preset turns both on. The
    Docker deployment can opt in too, or not at all.
- **Shares on an external drive that isn't plugged in** (checked): the scan logs
  `Failed to scan share /Volumes/NotPluggedIn/Music: Could not find a part of the
  path`, scans the others and the server stays healthy. Nothing to change on the
  server; showing "not connected" is for the settings page (Phase 4).
- **Show in Finder:** the page asks the shell through a WebKit message handler.
  The shell finds the file through the API and only reveals files inside the
  downloads folder.

## Phase 3: the Mac shell (`macos/`)

### Built

- **`macos/`**, a Swift package (AppKit, no SwiftUI needed), built with the
  Command Line Tools. **`bin/build-macos`** puts `dist/macos/cratedig.app`
  together: the shell, the server and ffmpeg from `bin/publish-macos`, an icon
  made from the web UI's launcher icon with a Mac icon's margin
  (`macos/Tools/AppIcon.swift`), `Info.plist` (with the texts macOS shows when it
  asks for folder access), the licence, and an ad-hoc signature on every binary
  (`CRATEDIG_SIGN_IDENTITY` for a real identity, Phase 6). 154 MB.
- **The server as the app's child**, with `--profile desktop`, the app's folders,
  the bundled ffmpeg, a generated web login and JWT key, and the update check off
  (it compares against slskd's releases). Its output is read continuously, as a
  pipe nobody reads stops the process writing to it; the last 200 lines are kept
  for when it fails.
- **Settings** in `~/Library/Application Support/cratedig/desktop.json`, readable
  only by the user: the port (5030 when free, kept across launches so the UI's own
  settings survive), the web login and the JWT key.
- **The window** shows the UI logged in: the shell logs in and puts the token
  where the page keeps it before any of the page's script runs. No login page:
  when the server stops accepting the token (after seven days, or when the
  Mac's clock is set forward), the page asks the app for a new one and
  carries on (`login`, in `docs/plans/windows-app.md`, "The page's
  contract").
  Links to other sites open in the browser. Closing the window destroys the web
  view; reopening it (Dock, menu bar, Window menu, ⌘0) makes a new one.
- **The page's menu is the window's title bar** (`WindowHeader.swift`): over
  the page the window draws no title bar, and its red, yellow and green buttons
  sit centred at the menu's left, which leaves them room. The menu's icons are
  smaller there (1.3em, not 1.714em), in items of the same size, so the bar
  keeps its height and its click targets. A press on the menu's
  empty space moves the window and a double click does what the Mac's
  title-bar setting says, passed on by the page (a web view takes every
  click). A press on a menu item is a click, unless the mouse moves a few
  pixels while held: then it moves the window too, and the item is not
  clicked. The menu's links are not draggable in the app, so WebKit's drag of
  a link (a picture of its text and address) never starts there. The first-run screens, the starting message and a page under the
  app's banner keep the ordinary title bar; in full screen macOS shows its
  own. `GET /window` on the debug bridge says where the buttons are.
- **Menus:** the app menu (About with the modified-version notice, the licence
  and the source link), Edit (without it, copy and paste do nothing in a web
  view), View (Reload, and Back, greyed out where there is nowhere to go back
  to), Window; and a menu bar item (Open, Quit). Closing the window leaves the
  app in the menu bar, unless "Keep running in the menu bar when the window is
  closed" is turned off in Settings' General (`keepRunning` in `desktop.json`,
  on when missing): then closing the window quits, the way Quit does. The menu
  bar item and the Dock icon stay while the app runs either way. No Forward: where to go next is chosen from the page's
  own menu.
- **Failures:** a server that stops after it was running is started again, three
  times in five minutes at most; one that fails while starting shows its last
  lines, or, when macOS refused a folder, a button to the right page of System
  Settings. A server left running by a session that was killed is stopped at the
  next launch, before the port is checked.
- **Quitting** (menu, ⌘Q, or a `SIGTERM`) stops the server and waits for it.
- **Desktop UI options**, both off by default and on in the preset:
  `web.always_wide` (full width, no Wide toggle) and `web.hide_log_out`.
- **What the page can ask of the app:** a message channel
  (`window.webkit.messageHandlers.cratedig`, `PageMessages` in
  `MainWindow.swift`), listened to only from the window's own page: the main
  frame, at the server's scheme, host and port. A browser has no such channel.
  The app also says, at document start, what it is and which of these requests
  it takes (`window.cratedigShell = { platform: 'mac', offers: [...] }`, the
  list in `PageMessages.offers`), and the page asks per request
  (`offers('showInFinder')`, `src/web/src/lib/desktopApp.js`). A page in a Mac
  app from before that declaration takes the channel alone as the Mac with
  every request. What follows is offered there only, with no server setting.
  The Windows app keeps the same messages and callbacks
  (`docs/plans/windows-app.md`, *The page's contract*).
  - **Show in Finder** on each finished download whose file the server recorded
    (`localFilename`), in both downloads views: the file selected in its folder,
    or, should it have gone, the folder it was in (`ShowInFinder.swift`, checked
    in `macos/Checks`). Only ever shown, never opened, so a path from the page
    cannot start an app or a script.
  - **A way back** from a sub-page to the page it belongs to
    (`Shared/BackLink.jsx`): a chevron in front of a search's phrase, in its
    header, named in its tooltip ("Back to Searches"). A link to that page, not
    the previous one, so it goes to the same place however the search was
    reached. First tried as a button in the title bar, then as "‹ Searches" in
    the header's row, where its text pushed the phrase aside, then on a line of
    its own above the header, which cost a line for one link.
  - **Go**, in the menu bar: the page's own sections, the first nine on ⌘1 to
    ⌘9. The page lists them for the app (`sections()` in `desktopApp.js`, kept
    in step with the menu in `App.jsx`; `MacAppBridge.jsx` sends them, again when
    Shared comes or goes), and opens the one asked for without loading the page
    again; with the window closed, the page loads straight into it. Only titles
    and paths of the page's own are taken (`PageSection.swift`, checked).
  - **One Settings.** The menu's System is Settings in the app and opens the
    app's own window, which gains Appearance, Log Out and Advanced; the System
    page is reached from there, as Advanced (and is Advanced in Go).
  - **Appearance** (Same as Mac, Light, Dark), applied as chosen to the whole
    app (`NSApp.appearance`); the page follows it as the system's, ignoring a
    theme saved before, and has no Theme toggle in the app.
  - **Log Out** in place of Shut Down and Restart on the Advanced page's Info, and
    in Settings' Account: confirmed, then the account forgotten, the server
    restarted without one (signed out of Soulseek), and the first screen. In the
    app, Shut Down stopped a server the app then restarted, and the server's own
    Restart starts a server the app does not know of beside it: a Restart for an
    option that needs one is offered only then, and done by the app.
  - **Toasts as notifications** while the window is not in focus: `notify`
    and `notifications` from the page, `cratedigNotified` and
    `cratedigNotifications` back (Phase 3, "The page's toasts as
    notifications").

### Checked

Launched with a scratch home (`CRATEDIG_HOME`), the test account, and
`CRATEDIG_SNAPSHOT`, which writes a picture of the page once it has loaded:

- The server is the app's child, under `--profile desktop`; the UI listens on
  `127.0.0.1:5030` only and Soulseek on 50300; the page is logged in and
  connected, wide, with no Wide toggle and no Log Out.
- Server killed with `kill -9`: the app starts it again.
- App killed with `kill -9`, then launched again: the leftover server is
  stopped, a new one starts, and the port stays 5030. (The first version checked
  the port before stopping the leftover, and moved the UI to another port.)
- Opened from Finder (by hand): the server refused to start, because a
  downloads folder it is *given* must already exist (it only makes its default
  ones). The app now makes `~/Downloads/cratedig` and the incomplete folder
  before it starts the server, which is also when macOS asks for Downloads, in
  cratedig's name; a refusal shows the button to System Settings. Checked with a
  downloads folder that did not exist yet.
- `SIGTERM` to the app: the server stops, the app exits, `server.pid` goes.
  (The first version deadlocked: it quit from inside a block on the main queue,
  then waited for word that the server had stopped, which arrives on that same
  queue.)

### Still to do in this phase

- ~~**Soulseek login.**~~ Done in Phase 4: the setup's first screen, and
  Settings.
- ~~**Closing the window frees the page.**~~ Checked: the page's web process
  (111 MB in use) ended within 20 seconds of the window closing (WebKit keeps
  it a few seconds first), and reopening the window started a fresh one. The
  debug bridge's `GET /window` reports the web process, and `POST /window`
  closes or opens the window, to check it again.
- ~~**Launch from Finder.**~~ Checked otherwise (2026-12-04): macOS names
  cratedig itself as responsible for what it and its server ask, whether it was
  started from Finder or a terminal, so no prompt would name Terminal. And no
  Downloads prompt arises at all: over three days the privacy log shows no
  Downloads check for it (only microphone, camera and audio-capture lookups
  from WebKit and the player, answered without a prompt), and Files and
  Folders does not list it. Why writing into `~/Downloads/cratedig` needs no
  check is not known; a friend's Mac that does ask will name cratedig.
- ~~**The server creates `downloads/` in its application directory**~~ Fixed:
  the default `downloads/` and `incomplete/` are made only where the
  configuration uses them (`Program.DefaultDirectoriesInUse`), after it is
  read; made before, they were left empty in Application Support.
- ~~**Dock badge**~~ Done (`DockBadge.swift`): the number of private messages
  not yet read, from the application state the shell already asks for every 5
  seconds. Room messages are left out, as one busy room would keep a number on
  the icon all day; the server counts no mentions to badge instead.
- ~~**Notifications**~~ Done (`Notifications.swift`), and they work for the
  self-signed app: macOS asks once, the first time there is something to say,
  and delivers them as any app's. Downloads that finished, private messages,
  and being signed out of Soulseek, sent only while nobody is looking at the
  window; clicking one opens Downloads, Chat or Settings' Account. No new
  channel was needed: they are worked out from what the shell already asks
  every 5 seconds (the application state's `conversations.byUser`, the
  transfer metrics' finished downloads), compared with the round before; the
  first round brings nothing. Settings' General tab opens the Mac's own
  notification settings for the app. The debug bridge's `POST /notify` sends
  one, for testing.
- ~~**The page's toasts as notifications**~~ Done: while the window is not in
  focus and the Mac allows the app's notifications, a toast goes to
  Notification Center in its place; in focus, with notifications turned off or
  never asked, and in a browser, it stays a toast. Every toast goes through
  `src/web/src/lib/toast.js` (ESLint refuses `toast` from `react-toastify`
  anywhere else).
  - **Who decides.** The page knows whether it is in focus
    (`document.hasFocus()`); the app knows whether the Mac allows its
    notifications, and tells the page each time it asks the Mac: when the page
    loads (`{ action: "notifications" }`), when the app comes to the front or
    goes to the back, and when the answer changes
    (`window.cratedigNotifications(allowed)`). So the page chooses at once,
    with no wait before a toast. Allowed means allowed (or allowed quietly) and
    shown somewhere, as a banner or in Notification Center
    (`Notifier.allows`); a toast never asks the Mac for permission.
  - **Nothing lost, nothing twice.** In place of the toast the page posts
    `{ action: "notify", id, kind, text }`. The app asks the Mac afresh and
    answers `window.cratedigNotified(id, sent)`. When it was not sent (the
    window came into focus meanwhile, the app's Settings window is in front,
    notifications were turned off, too many at once), or no answer comes in 5
    seconds, the page shows the toast after all; one raised while the window
    is not in focus waits, paused, until the user comes back.
  - **Which.** Toasts of words only, of the kinds error, warning, success and
    info: the notification's title is the kind ("Error", "Warning", "Done",
    "Note") and its body the toast's words, cut at 300 characters. Clicking one
    brings the window to the front as it was. Stay toasts: anything more than
    words (the update prompt with its button, "Search started" with its link),
    and two marked `notify: false`, the downloads list's error, asked again
    every second while the server is gone, and the search hub's "Failed to
    connect", which the page shows itself. In practice most toasts answer a
    click, so they show while the window is in focus anyway; what reaches
    Notification Center is what ends in the background (a conversion, an
    enqueue, a failed retry).
  - **Bursts** (`Notifier.PageLimit`, checked): the same words again within a
    minute are not sent twice; past three in a minute, one "More messages in
    cratedig" says there is more, and the rest stay toasts in the window.
  - **Conversions.** The batch's toast ("Converted 4 files") carries the app's
    own notification (`conversionsEndedNote`) and sends that in its place, so a
    batch that ends in the background is one notification ("4 files
    converted", opening Convert), and not a toast as well. In focus, or with
    notifications not allowed, the toast shows and the app is told as before.
- ~~**Keeping the Mac awake**~~ Done (`KeepAwake.swift`): idle sleep and App
  Nap held off while a download or upload is in progress, from
  `GET /api/v0/telemetry/metrics/transfers` (what the metrics hub pushes),
  asked with the status every 5 seconds, and released as soon as nothing
  moves. A queue alone does not hold it; the display still sleeps, and closing
  the lid still sleeps the Mac.
- ~~**Show in Finder** for finished downloads.~~ Done: first among a row's
  icons.
- ~~**Dragging a file out to Finder.**~~ Done (`FileDrag.swift`): a finished
  download's name, in either view of Downloads, drags out as its file, copied
  where it is dropped (Finder, or any app that takes files). A drag has to
  begin on a real mouse event, so the page says which file a press is on
  (`data-drag-file`, `lib/desktopApp.js`) and the web view starts the drag if
  the mouse moves while held. Only a press on the name's text counts (in a
  narrow window the name's box stretches across its row), and the file is
  forgotten at the next press, so it never comes with a drag from elsewhere.
  Only an existing file inside the downloads
  folder is carried: never a folder, a path elsewhere, or a link leading out.
- ~~**More shortcuts:** ⌘F to search, ⌘, for settings.~~ Done: ⌘, opens
  Settings (Phase 4), and Edit > Find (⌘F) opens the list of searches with the
  caret in its field, from any page and with the window closed.

## Phase 4: First run and settings

### Built

The setup and Settings are the app's own (SwiftUI, `macos/Sources/cratedig`),
not pages of the web UI: they come before the server can sign in, and choosing
folders needs Finder's picker and macOS's folder permissions.

- **Welcome** (first screen): "I have a Soulseek account" or "I'm new to
  Soulseek", and Not Now. Soulseek has no sign-up: it makes an account the first
  time a name it does not know signs in. So signing in and making an account
  are one act to Soulseek, and the app asks which the user means, rather than
  leaving them to find out that the login screen is also the register screen.
- **Sign in** or **Create your account** (second screen), from that choice, with
  Back (`Account.swift`). Signing in warns that a misspelled name silently makes
  an empty new account. Creating one asks for the password twice and says to
  write it down, since there is no email to reset it with. Both restart the
  server with the account and read the server's state: the new
  `server.refusalReason` carries Soulseek's own word, and each is worded for the
  path taken:
  - `INVALIDPASS`: the name exists. "Choose another" when creating; "not its
    password" when signing in.
  - `INVALIDUSERNAME`: the name is not allowed.
  - `SVRFULL`/`SVRPRIVATE`: Soulseek is not taking sign-ins.
  - `kicked`: signed in elsewhere.
  - No answer: offline.

  Checked live: a wrong password gives `refusal: login`, `refusalReason:
  INVALIDPASS`; the right one, logged in with neither.

  **Fixed after a real install:** a right password could still say "could not
  reach Soulseek" while the server's log showed it signed in. Restarting set the
  state to `starting` only once the old server had gone, so the wait for the new
  one took the old one, on its way out, for it, and the first question to it
  failed; that one failure was reported as Soulseek unreachable. Now the state
  is `starting` from the moment of the restart, and the wait keeps asking its
  own server until its 30 seconds are up: only Soulseek not answering in that
  time is "unreachable".
- **Share your music** (second screen): folders through Finder's picker, checked
  before they are accepted (`SharedFolders.swift`, below); *Share your downloads
  with others on Soulseek* on by default (first worded "Share what you download
  with cratedig", which read as sharing with the app); what leaves the Mac said
  in so many words; Skip for Now.
- **Settings** (⌘,, also in the menu bar): the account (signed in as, or sign in
  or create one here, the same choice as a toggle, keeping the old account if the
  new one is refused), the shared folders
  with the same checks, and where downloads go. Applying restarts the server for
  a moment. Opening Settings from the setup leaves the setup, as Not Now does.
  In tabs along the toolbar, as a Mac's settings have them (`SettingsTab`),
  each as wide as the widest (every item given all the labels to size for):
  General (appearance, whether closing the window leaves the app running in
  the menu bar, how long lists keep their entries, the filter search results
  open with, Open Advanced), Account, Sharing, Downloads, Conversion
  (whether Convert is offered, converting each download as it finishes, what
  for: a DJ player or the user's rules, one section per rule with the file
  types it converts, the format and its ceilings, a type in one rule only;
  where copies go, the original, tags and cover; that nothing is raised is said
  once, at the top; `docs/audio-conversion.md`) and Network (the router
  port, slots and speed limits). One set of changes across the tabs, applied
  together (the appearance and keeping the app running are kept as they are
  chosen instead: neither is the server's); the window reopens on the tab last open, and the account's banners
  open Account. The debug bridge's `POST /settings` opens a tab and returns a
  picture of it (not Account, which shows the account).
- **Server change, additive:** `server.refusal` and `server.refusalReason` in the
  application state, set when Soulseek refuses the login (with its reason, out of
  the client library's message: `Core/LoginRefusal.cs`, tested) or another client
  signs in with the account, and cleared on the next login. (`kicked` is not checked: a Mac runs one
  server at a time, so the same account cannot sign in twice from here.)

### Sharing safety

Three layers, each enough on its own for the common mistakes:

1. **The app refuses** a folder that is plainly not a music folder before
   anything in it is looked at: the whole disk, `/Users`, macOS's own folders,
   the home folder, anything in `Library` (except iCloud Drive's folders),
   anything hidden, cratedig's own folders, the downloads folder (it has its own
   switch), and a folder inside or around one already shared. It asks first for
   a folder likely to hold more than music: Documents, Desktop, Downloads,
   Pictures, Movies, iCloud Drive, a whole drive.
2. **The server shares only music** under the desktop profile:
   `shares.music_only` (off by default; `Shares/SharedMusic.cs`). A file is
   shared if it is audio, or a picture in a folder that also holds audio (cover
   art). Playlists and rip logs, which can name paths on the Mac, are not. A
   folder left with nothing shared is not listed, so its name is not seen either.
3. **What the server never shared anyway**, now checked: hidden files and
   folders (dot-files, `.DS_Store`, `._` metadata, Finder's hidden flag), and
   links leading out of a share, to folders or to files. Peers see the share's
   alias (the folder's own name), never its path on the Mac; two shares with the
   same name are numbered, since the server refuses shares that collide.

Checked with a share built of traps (a photo folder, a PDF, a playlist, a rip
log, a hidden folder, links out): the default shares the photo, the PDF, the
playlist and the log; the desktop shares the album's audio and its cover, and
nothing else, not even the other folders' names.

### Also built

- **Why it is not connected, while it runs.** Every five seconds (one request to
  the server on the same Mac) the app reads where the server stands with
  Soulseek. A banner above the page says what is wrong and offers the fix:
  not signed in (Sign In, which opens Settings), the account signed in elsewhere
  (Sign In Again, once the other app is quit: the server waits for this rather
  than taking the account back), or the password refused (Open Settings). The
  menu bar's first line says the same, and its icon changes. A refusal while
  the window is closed or the app is in the background bounces the Dock icon
  once, with no notification permission needed. Checked: the not-signed-in and
  refused-password banners.
- **Downloads folder** in Settings: change it (Finder's picker, able to make a
  new folder), or go back to `Downloads/cratedig`. Checked like a share
  (`SharedFolders.checkDownloads`): not macOS's, an app's, a hidden folder or the
  home folder, and apart from the shared folders, since the server refuses
  shares that overlap. Finished downloads stay where they are.
- **Speed** in Settings: how many people can download at once (the server's 10
  by default), and upload and download limits in KB/s, with what that is in
  Mbit/s. Applying restarts the server for a moment.
- **Nicotine+:** when it is set up on this Mac (`~/.config/nicotine/config`, or
  `XDG_CONFIG_HOME`, or the old `~/.nicotine`), the welcome screen offers its
  account first. Using it fills in the sign-in form, and Sign In stays the
  user's, once Nicotine+ is quit. The sharing screen offers its shared folders,
  each through the same checks. Read, never written.
- **The window opens only the UI:** other sites go to the browser, and
  `data:`, `blob:` and `file:` addresses are not opened at all, so nothing but
  the UI ever runs beside its login. The page calls the app only through the
  messages the app offers it (`docs/plans/windows-app.md`, "The page's
  contract").
- **`bin/check-macos`** (run by `bin/build-macos`): the folder rules, the
  downloads rules, the share aliases and the Nicotine+ reader, compiled with the
  app's sources, since the Command Line Tools have no XCTest. It found `/tmp`
  missing from the system folders: Foundation reports `/private/tmp` as `/tmp`.

### Still to do

- ~~**Notifications**~~ Done (see Phase 3): a refusal notifies, and the Dock
  bounce is left for a Mac that does not allow the app's notifications.
- ~~**More of Settings**~~ Done (2026-12-11): the listening port (Network:
  typed in, or Choose Another for a free one of 50301-50399; Apply refuses a
  port below 1024, the window's own, or one another app holds, and says why
  beside the Apply button), and automatic update checks (General). The
  description and picture others see were done before: Settings, Account.
- ~~**Settings to bring over from Advanced.**~~ Done (`DesktopSettings.environment`),
  each a plain choice handed to the server as an environment variable:
  helping other users search (Network; off, as the preset has it), downloads
  at once (Network), deleting the file when a download is removed (Downloads),
  retries for a failed download (Downloads; the server gained
  `SLSKD_DOWNLOAD_RETRY_ATTEMPTS`), the profile's description and picture
  (Account; the picture copied into the app's folder), rooms joined at
  start (Account), and the filter search results open with (General, *Default
  search filter*: the preset's, images hidden, until changed; empty is no
  filter, sent as an empty `SLSKD_SEARCH_DEFAULT_FILTER`, which replaces the
  preset's). The Mac's time zone goes with them, unasked, so search
  watches are not scheduled in UTC. Where `slskd.yml` overrides one of these
  (it sits above the environment), Settings says so under it, with the
  value the server has, from `GET /api/v0/options`. Not brought over, and
  why: the review's list of locked, preset or too technical options. Whether
  Advanced (the System page) should stay in the app is open.
- ~~**Settings stays open when the main window is closed.**~~ Decided: kept.
  Settings is a window of its own, which a Mac leaves open when another
  window closes, and the app keeps its Dock icon with its window closed, so
  Settings is never left behind by an app that cannot be got back to.
  Closing it with the window would also lose a change not yet applied.
- ~~**Later from Advanced:** removing old transfers and searches after a number
  of days.~~ Done: Settings, General, Lists keeps finished downloads, finished
  uploads and searches until removed, or 1 day, a week or a month, and only
  the lists (no file is deleted). The server gained `SLSKD_RETENTION_*` names
  for them, uploads and downloads each with their own (they shared one class,
  which would have set both from one name). The player cache's size is left
  out: the app plays originals, so the cache holds little.
- ~~**Number fields in Settings sit by their stepper.**~~ Done: "People who can
  download from you at once" shows its number at the right, beside the
  stepper, as System Settings does.

## Phase 5: Connectivity

The app is for friends, not for the person who built it: they run cratedig on a
server. Friends cannot be asked to set up port forwarding on their routers, so
this is what makes the app as reachable as Nicotine+ is for them.

### Built (in the app, not the server)

- **macOS does the protocol work.** `DNSServiceNATPortMappingCreate`
  (mDNSResponder, `dns_sd.h`) speaks PCP, NAT-PMP and UPnP IGD to the router,
  renews the mapping while it is held, follows the router and the network as
  they change, and removes it when it is let go or the app ends
  (`macos/Sources/cratedig/PortMapper.swift`). Nothing is taken from Nicotine+:
  its approach (which protocols, renewal, removal on quit) is what macOS's API
  does anyway, and its code is GPL-3.0-or-later, which would not sit simply
  beside slskd's AGPL-3.0-only and Additional Terms.
- **The listening port** is kept in the app's settings, chosen once at random
  from the free ones of 50301-50399 (checked as a server's own socket would bind
  them), and never 50300, slskd's own. Passed as `SLSKD_SLSK_LISTEN_PORT`.
  Settings' Network tab can change it; 50300 is allowed there, with a note on
  why the app avoids it.
  - **Why not 50300:** everyone behind one router shares its address, and a port
    forwarded there reaches one computer. A household that also runs a cratedig
    or slskd server has most likely forwarded 50300 to it. An app listening on
    50300 too had others' connections delivered to that server: they connected
    fine, so nobody fell back to the other way round, and the server dropped what
    it had not asked for. One search found 28 files on the app and over 1,000 on
    the server. A port nobody forwards fails instead, and others then reach the
    app through Soulseek's server (the app connecting out), so its results
    arrive. Random, so two Macs in one house do not pick the same one either.
- **When the router gives a different outside port** (the API warns it may),
  the app listens on that one instead and maps it, since Soulseek tells others
  the port the client listens on. Twice at most.
- **What came of it,** in Settings (Connection: the switch, and in plain words
  what the router said) and on the menu bar's second line: open (with the
  outside address and port), the router does not support it, it is switched off
  in the router, the router is behind another (double NAT, such as an internet
  provider's: nothing on the user's side can open that), or an error. Each says
  that searching and downloading still work.
- **Quitting** lets the mapping go first, so the router hears the port is free.
- **The switch** (`openPort`, on by default) is the app's own setting. The
  server is unchanged, so the Docker image is too.

- **Silence is an answer.** A router with UPnP and NAT-PMP switched off says
  nothing at all, and macOS goes on asking without ever reporting a failure. So
  after 20 seconds without an answer the app says so: the router did not answer,
  or, when the Mac's main route is a VPN (`utun`, `ipsec`, `ppp`; read from the
  system's network state, `State:/Network/Global/IPv4`, with no traffic), that
  others reach the user at the VPN's address and no router at home can help. It
  rechecks with the status watch, so turning the VPN off or on changes the
  message, and an answer that comes later replaces it.
- **The app's console output** carries every change of the router status, for
  diagnosing a friend's setup.

### Checked

- **A VPN as the Mac's main route:** macOS asks on the VPN's interface, where
  nothing answers. The first version showed "asking the router…" for minutes;
  now the app says "not possible through a VPN" after 20 seconds.
- **A router with UPnP and NAT-PMP off,** probed directly and read only (a
  NAT-PMP external-address question, a UPnP discovery): it answers neither, so
  the app says the router did not answer.

### Still to check

- **A router that does open the port** (UPnP or NAT-PMP on): a friend's, most
  likely. What to look for: the menu bar's second line reading "Router port
  <port>: open", the outside port the router gave (the app listens on one of
  50301-50399, never 50300).
- **That "open" means reachable.** The router saying yes is not proof that others
  get through (some ISPs filter inbound). A check from outside would settle it;
  Soulseek's own port test (`tools.slsknet.org`) is one, at the cost of telling
  it the address.

## Phase 6: Distribution and updates

Decided: no Apple Developer ID and no notarization (nothing paid), nothing hosted
but on GitHub, releases built by GitHub Actions, and updates that ask before they
install.

### Built so far

- **Sparkle 2.10.1** (MIT) in the app, through SwiftPM (it builds with the
  Command Line Tools), embedded in `Contents/Frameworks` and signed piece by
  piece by `bin/sign-macos`. `Updater.swift` starts it only when the build
  carries the public update key (`macos/sparkle-public-key.txt`, filled into
  `SUPublicEDKey`); a build without it has no updater rather than a failing one.
  "Check for Updates…" in the app menu and the menu bar menu.
- **`Info.plist`:** the feed is the latest release's `appcast.xml`
  (`releases/latest/download/appcast.xml`, which GitHub points at the newest
  release); checked daily; never installed without asking
  (`SUAutomaticallyUpdate` and `SUAllowsAutomaticUpdates` off). The feed itself
  must be signed with the update key (`SURequireSignedFeed`, Sparkle 2.9), and an
  update's signature is checked before it is unpacked
  (`SUVerifyUpdateBeforeExtraction`, 2.7.3, which the first needs). Sparkle keeps
  its default for a feed that fails the check: updates are held back for 20 days
  (`SUSignedFeedFailureExpirationInterval`), then offered again, still only with a
  `.dmg` signed by the update key; that is its way out should the key be lost.
  - **When it checks:** at launch whenever a day has passed since the last
    check (the first launch included, as there is no last check), then every
    day while the app runs. `SUEnableAutomaticChecks` is set, so Sparkle never
    shows its "check automatically?" prompt on the second launch: with no other
    way to hear of a new version, a friend who answered no would stay on the
    old one. Settings' General tab turns checks off and on
    (`SPUUpdater.automaticallyChecksForUpdates`, which Sparkle keeps in the
    app's user defaults); it is shown only where the build has an updater.
  - **A failed check in the background is silent** (Sparkle shows an error only
    once it has shown an update); "Check for Updates…" shows Sparkle's error.
  - **A local build is offered only a later release:** its `CFBundleVersion` is
    the release it follows plus the commits since (`bin/version --build-number`,
    such as `0.1.5.12`), which Sparkle ranks above 0.1.5 and below 0.1.6.
    `0.1.5+<commit>` would rank below 0.1.5.
  - **Installing by itself** would be one key: with `SUAllowsAutomaticUpdates`
    on, Sparkle's update window gets its own "Automatically download and install
    updates in the future" box, the user's choice. Off, by the decision above.
- **`bin/sign-macos`** signs, at the end of `bin/build-macos` (or later, after
  `bin/build-macos --no-sign`), with `CRATEDIG_SIGN_IDENTITY`, from the login
  keychain or `CRATEDIG_SIGN_KEYCHAIN`, ad hoc otherwise. Every binary has the
  hardened runtime (`--options runtime`), so macOS ignores `DYLD_INSERT_LIBRARIES`
  and the like for them. Entitlements, in `macos/Entitlements` (each file says
  why): the server `allow-jit` and `disable-library-validation`, the app
  `disable-library-validation`, nothing else for the rest; Sparkle's helpers as
  Sparkle's documentation signs them. Measured (2026-12-10):
  - a single-file .NET 10 program under the hardened runtime does not start
    without `allow-jit` ("Failed to create CoreCLR") and runs with it, arm64 and
    x64 (under Rosetta 2); `allow-unsigned-executable-memory` is not needed;
  - with a self-signed certificate (or ad hoc) there is no Team ID, and the
    hardened runtime then refuses every library that is not Apple's, even one
    signed with the same certificate ("different Team IDs"): hence
    `disable-library-validation` for the two that load one (the server its
    `libe_sqlite3.dylib`, the app Sparkle.framework);
  - with `disable-library-validation`, `DYLD_INSERT_LIBRARIES` is still ignored.
- Sparkle's tools (`generate_keys`, `sign_update`, `generate_appcast`) come from
  its release tarball, pinned in `bin/sparkle-tools-macos` (version and SHA-256,
  checked against the version `macos/Package.resolved` pins for the app), which
  fetches them into `dist/macos/.build` and prints their folder.
  `generate_appcast --ed-key-file -` reads the private key from standard input,
  so in CI it never touches the disk.
- **`bin/make-release-keys-macos`**, run once by the owner, on their own Mac:
  - the signing certificate "cratedig release signing" (self-signed, RSA 3072,
    twenty years, made with macOS's own LibreSSL so the keychain imports its
    `.p12`), and Sparkle's update key, kept in the login keychain under the
    account `cratedig` so it cannot mix with another app's;
  - the public halves into the repo, to be committed:
    `macos/signing-certificate.pem` and `macos/sparkle-public-key.txt`;
  - the private halves into a folder outside it (`~/cratedig-release-keys`
    unless `--out`), readable only by the owner, with a README: what each file
    is, the designated requirement it gives, the secrets, and how to restore
    them on another Mac;
  - then it asks whether to store them as GitHub secrets (`MACOS_SIGNING_P12`,
    base64; `MACOS_SIGNING_P12_PASSWORD`; `SPARKLE_PRIVATE_KEY`), and whether to
    trust the certificate on this Mac for signed builds here.
  - It refuses when the repo already has the public halves (new keys would make
    the next release a new app everywhere), and a failed run removes its
    half-made folder, but never after the public halves are written.
  - Tried in a copy of the repo, with a test account for the update key: macOS
    imports the `.p12` as a code-signing identity, the exported update key
    (a 32-byte seed) signs what the keychain's verifies, and a second run
    refuses.

### Found while trying the signing

- **Ad hoc, the app's identity is a hash of its contents** (`designated =>
  cdhash …`), which changes with every build: to macOS each update is a new app,
  asked for Downloads again. A certificate gives an identity that stays.
- **`codesign` will not use a self-signed certificate macOS does not trust.** One
  made with `openssl` (code signing usage) and imported into a keychain shows as
  `CSSMERR_TP_NOT_TRUSTED`, and `codesign` answers "no identity found", by name
  and by fingerprint alike.
- **Trusting it for code signing works** (`security add-trusted-cert -r trustRoot
  -p codeSign`, one password prompt on a Mac), with one more condition: the
  keychain must be in the user's keychain search list (`security list-keychains
  -d user -s …`). With only `--keychain`, `codesign` answers "The specified item
  could not be found in the keychain."
- **Signed this way, the app's identity is the certificate:** `designated =>
  identifier "io.github.deviationist.cratedig" and certificate leaf = H"…"` (the
  certificate's SHA-1), the same for two builds. The app, the server, ffmpeg and
  Sparkle's parts all carry it, and `bin/build-macos` needed no change. Because the
  requirement names this one certificate, a new certificate (a renewal too) is a
  new app to every Mac: the certificate is made to last (twenty years).
- **On a Mac that neither has nor trusts the certificate** (a friend's), the app
  still checks out: `codesign --verify --deep --strict` says "valid on disk" and
  "satisfies its Designated Requirement". Trust is needed only where it is
  signed. Gatekeeper rejects it (`spctl`: "rejected", origin the certificate's
  name), as expected without notarization: Open Anyway, once.
- **A keychain name without a path is created in `~/Library/Keychains`,** not in
  the current folder: scripts pass full paths.
- **Not `rcodesign`:** it is not in Homebrew and its last release is from
  November 2024. Apple's own `codesign` with a trusted certificate needs nothing
  added.
- **Still to try on a GitHub runner** (`.github/workflows/macos.yml` does it):
  trusting without a prompt (`sudo security
  add-trusted-cert -d … -k /Library/Keychains/System.keychain`; if the runner
  refuses for want of a user, `sudo security authorizationdb write
  com.apple.trust-settings.admin allow` first).

- **The keys are made** (`bin/make-release-keys-macos`, run by the owner): the
  public halves are in the repo, the private ones in the repo's secrets and the
  owner's backup.
- **`bin/dmg-macos`:** the app and a link to Applications over a picture with the
  two steps (drag it to Applications; the first time, Done, then System Settings,
  Privacy & Security, Open Anyway). The window is written by **dmgbuild** (MIT,
  `macos/dmg/requirements.txt`: it and its two libraries pinned by hash, wheels
  only, installed into `dist/macos/.build`; Python 3.11 or newer), which writes
  Finder's layout file itself, so it needs no Finder and no one logged in, as on
  a build server. The picture is drawn by `macos/Tools/DmgBackground.swift` at 1x
  and 2x; both it and dmgbuild read the positions from `macos/dmg/layout.json`.
  LZMA (`ULMO`): 47 MB for a 158 MB app. The same file is what Sparkle installs
  updates from.
  - **The names under the icons** are Finder's, black in light mode and white in
    dark mode, whatever the background: so the picture is a middle grey behind
    them (about 4.5:1 for either), darkening only below, where the steps are
    drawn in white.
  - **Checked:** the layout file holds the picture (both sizes), the two
    positions and a 640 by 440 window with no toolbar or sidebar; installing by
    dragging works. Still to see by eye: the window in light and dark mode.
  - **A `.dmg` made on the Mac itself carries no quarantine,** so opening the app
    from it never asks for Open Anyway. That step is seen only with a download,
    from the first GitHub Release.

- **`bin/release-macos <version>`** (three numbers, the app's own version), in
  four steps, each needing only its own key, so that the workflow can run them
  apart (`--step build|sign|feed|publish`; all of them by default):
  - checks the keys the steps to run need first: a trusted identity for
    `macos/signing-certificate.pem`, and an update key whose public half is
    `macos/sparkle-public-key.txt` (worked out from `SPARKLE_PRIVATE_KEY` with
    CryptoKit, `macos/Tools/SparklePublicKey.swift`, or read from the login
    keychain);
  - with the helper, a published release first checks, without credentials and
    with a time limit, that rbx-sdk's source archive at the pinned tag can be
    downloaded from GitHub, and refuses otherwise; a `--draft` goes ahead with
    a note;
  - **build:** `bin/build-macos --app-version <version> --no-sign` (the full
    build, tests included), and refuses an app whose version is not the
    release's, that has no updater, or that does not require a signed feed. No
    key;
  - **sign:** `bin/sign-macos` with the certificate's fingerprint, refuses an app
    whose designated requirement does not name that certificate, packs the
    `.dmg`, then mounts it and checks the app in it strictly, as a friend's Mac
    will. The certificate only;
  - **feed:** signs the `.dmg` for Sparkle (`sign_update`, the key on standard
    input in CI), writes `appcast.xml` (one item, the version, the minimum macOS,
    and the download link on the release `desktop-v<version>`), then signs the
    feed itself (`sign_update` puts the signature in a comment at its end) and
    checks it with `sign_update --verify`. It also writes the release notes
    (`dist/macos/release/notes.md`): short install notes for a friend, the
    `.dmg`'s SHA-256 with the `shasum -a 256` line to check it, and, with the
    tempo helper, that the app includes rbx-analyze (GPL-3.0-or-later) with a
    link to its source at the pinned tag. The update key only;
  - **publish:** with `--publish` (`--draft`), makes the GitHub Release with
    `gh`, with those notes; only from a clean checkout whose tag is on the
    commit built, and never with a feed that is not signed.
  Tried locally as 0.1.0, without publishing: the keys checked, all tests, the
  certificate's requirement, the strict check in the `.dmg`, and Sparkle's own
  `sign_update --verify` of the signature in the feed.
- **Versions:** the app's is the release's (`CFBundleShortVersionString` and
  `CFBundleVersion`, which Sparkle compares); the server's is the
  same plus the commit (since the release after 0.1.5; before that it was
  slskd's, 0.26.0). A build that is not a release takes both from `bin/version`,
  which reads the `desktop-v...` tags and not slskd's number tags.
- **The feed** is the latest release's `appcast.xml`, and GitHub's latest release
  is the newest that is neither a draft nor a pre-release: the app's releases
  must stay the repo's only full releases.
- **`.github/workflows/macos.yml`:** started by hand on a `desktop-v*` tag
  (decided 2026-12-11: the 0.1.0 run waited for a runner, and releases are
  made on the owner's Mac instead), on `macos-15`, two jobs, so that no key is
  ever in reach of a third-party package (npm's install scripts, NuGet's build
  targets, the tests):
  - **build** (read-only, no secret): the tempo helper for both kinds of Mac
    from rbx-sdk at the pinned tag (the Intel one checked under Rosetta 2;
    [tempo-helper.md](tempo-helper.md#ci)), then `bin/release-macos --step
    build --publish` with both helpers (which also checks the tag, the clean
    checkout and the helper's public source), then the unsigned app as an
    artifact, in a tar so the framework's links survive;
  - **release** (`contents: write`; runs only the repo's own scripts, Sparkle's
    tools and dmgbuild, both pinned by hash; in the GitHub environment
    `release`, which waits for the owner's approval and takes only `desktop-v*`
    tags): the certificate into a keychain of
    its own (on the search list, trusted for code signing as root, with the
    `authorizationdb` fallback), `--step sign` with no other secret, the keychain
    deleted, `--step feed` with `SPARKLE_PRIVATE_KEY` alone, `--step publish`
    with the job's token alone.
  Both check out without keeping the token (`persist-credentials: false`). A tag
  with anything after the version (`desktop-v1.2.0-test`) makes a draft release:
  the pipeline tried without publishing. Actions: `checkout@v7`,
  `setup-dotnet@v6`, `setup-node@v7` (Node 22, as the Docker image),
  `setup-python@v7` (3.13, for dmgbuild), `upload-artifact@v7` and
  `download-artifact@v8`, all GitHub's own. Still to try: a trial tag through
  the two jobs.
- **Found in the first release:** dmgbuild's `hide_extensions` hides ".app" by
  writing Finder information onto the bundle itself. That is outside the
  signature, so the app in the `.dmg` failed a strict check ("Finder
  information, or similar detritus not allowed"), which macOS can take for a
  damaged app. Dropped (Finder hides an app's extension anyway), and the release
  now checks the app in the `.dmg`.

### Still to build

1. ~~**A draft release in CI**~~ Done (2026-12-04): a `desktop-v0.1.0-test` tag
   made a draft release with the signed `.dmg` and `appcast.xml`, then both were
   removed. The runner used the release certificate with no prompt; the app in
   the `.dmg` verifies, names that certificate in its designated requirement,
   and is 0.1.0; the feed points at the tag. Three fixes on the way (pull
   requests 234 and 236): `bin/release-macos --tag`, so a trial tag can be
   released; the runner's Bash 3.2 (an empty array under `set -u`); and its
   older SDK, which reads `MTAudioProcessingTapCreate`'s tap differently.
2. ~~**The first release**~~ Done (2026-12-11): 0.1.0, built and published
   from the owner's Mac after the trial draft passed on a runner. The plan
   was: 0.1.0 (the owner left the number to Claude), tagged
   `desktop-v0.1.0`, once a trial (`desktop-v0.1.0-test`) has made a draft.
   Decided (2026-12-11): 0.1.0 ships with the BPM helper. Its complete source
   (GPL-3.0-or-later) is offered through rbx-sdk's repository, which the owner
   makes public, at the tag `rbx-sdk.env` pins; `SOURCE.txt`, the About window
   and the release notes link to it, and the notes give the `.dmg`'s SHA-256.
   The release workflow builds the helper for both kinds of Mac; a published
   release is refused until the source can be downloaded without credentials,
   while the trial draft goes ahead (tempo-helper.md, *CI*). Left: the trial
   draft (`desktop-v0.1.0-test`) with the helper, rbx-sdk made public, then
   `desktop-v0.1.0`. Later: `THIRD-PARTY.txt`, and the release's security
   changes (parked).
3. **Docs:** the README and FORK.md describe the app (pull request 235), and
   the About window has the licence and source link. Still to write: a page on
   installing it for a friend.
4. **Checks:** that the downloaded `.dmg` asks for Open Anyway once, and that an
   update installed by Sparkle does not ask again (needs two releases).

## Now Playing and the media keys

### Built

- **The app lists the track in Now Playing itself** (`NowPlaying.swift`): title,
  artist, album, length, position and the cover, from what the page reports
  (`reportNowPlaying`, `lib/desktopApp.js`), published again on every play, pause
  and seek, with `playbackState` kept current: on a Mac, that is what makes an
  app the one the play/pause key goes to. The cover is fetched only from the
  app's own server.
- **It takes the commands** (play, pause, toggle, position, previous, next)
  from `MPRemoteCommandCenter` and passes them to the page
  (`window.cratedigMedia`), which runs the player's own handlers.
- **In the app the page sets no Media Session**: its handlers are never called
  from an app's web view.
- **The app plays the tracks** (`NativeAudio.swift`, AVAudioEngine), not the web
  view, so WebKit lists nothing and there is one row. The page's player is
  written against an `<audio>`, and in the app it is given a stand-in that sends
  the app what it is asked (`lib/player/nativeAudio.js`: load a track, play,
  pause, seek, volume, tempo) and hears back the position, length, levels and
  events, each tagged with its load. The app offers it by listing `audio` in
  `window.cratedigShell.offers` (and still sets `window.cratedigNativeAudio`,
  which a page from before the declaration reads). A `load` names the
  server's address and, when the file as it is is asked for, the download itself
  (`file`, the row's `localFilename`): the app reads that in place where it is a
  file inside the downloads folder (`FileDrag`'s rule), and otherwise fetches
  what the address sends (a transcode, or a download the page cannot name)
  whole into a temporary file, deleted with the track. Every track can be read
  one way or the other: an original the app cannot decode fails, and the page
  loads it again as a transcode, as it does in a browser. Nothing is read until
  the track is played or sought (`preload="none"`). The chain is a player node,
  a varispeed and a time-pitch unit into the mixer, which holds the volume; the
  meter's levels come from a tap on the time-pitch unit's output (`LevelMeter`),
  30 times a second; no Web Audio graph is built in the app. A new page, a
  closed window or a crashed web view stops the track; another output device
  restarts the engine where the track was. The player's tempo control reaches it
  as a `rate` message (`value`, 1/32 to 32, and `preservesPitch`): Master Tempo
  on, the time-pitch unit plays the tempo and keeps the key; off, the varispeed
  plays it, the pitch following, as far as it goes (a quarter), the time-pitch
  unit taking the rest. Both take a new rate between two render cycles, so a
  fader moved while the track plays changes only how fast it plays. Now Playing
  reports the real rate, a new page resets the tempo, and the debug bridge's
  state shows `rate`, `defaultRate`, `keepsPitch`, `varispeedRate`,
  `timePitchRate`, `readsDownload` and `engineRunning`. Every tempo is the
  app's: the browsers' Signalsmith player (`lib/player/stretch.js`) is not used
  in the app, and its setting is not shown there. For a day it was, heard in
  place of the app's player whenever the tempo was off 0%; the two handed the
  sound over at each pass through 0% (the app's player switched at once, a
  stretcher's fade, up to 100 ms apart), the track was fetched and decoded
  whole in the page rather than read from disk, and AVAudioEngine had already
  made the tempo gapless. The tag `pre-app-without-signalsmith` is that state,
  to compare. WIDE's bottom, −100%, reaches the app as a pause, never a rate
  of 0.
- **A debug bridge** (`DebugBridge.swift`), only when the app is started with
  `CRATEDIG_DEBUG_PORT`: a local port with a token file (0600 in the app's
  folder) that runs JavaScript in the page (`POST /eval`), sends media commands
  as macOS would (`POST /media`), reads what the app published and what its
  player does (`GET /nowplaying`), and takes a picture of one element as WebKit
  draws it (`POST /snapshot` with a CSS selector, PNG in base64): one element,
  as the whole page shows the account and the peers' names. The web view is inspectable, and the page's console goes
  to the app's log, only then. A way to test the app without a screen recording:

  ```sh
  open --env CRATEDIG_DEBUG_PORT=5099 /Applications/cratedig.app
  token=$(cat "$HOME/Library/Application Support/cratedig/debug-token")
  curl -H "Authorization: Bearer $token" -X POST --data 'pause' http://127.0.0.1:5099/media
  /usr/bin/log show --predicate 'subsystem == "io.github.deviationist.cratedig"' --last 5m --style compact
  ```

### Found

- **WebKit lists any playing `<audio>` in Now Playing, and in an app's web view
  its buttons do not work**: pause works, play does not, with or without a
  Media Session. So the app's own row is the one that works, and WebKit's is a
  second row beside it.
- **WebKit leaves an element out only when it is muted, suspended, has no
  source or is very short** (`MediaElementSession::canShowControlsManager`).
  Muting does silence it: WebKit honours the mute even with the element feeding
  the meter's Web Audio graph (tried, and the track went silent).
- Pure Web Audio playback is never listed, but needs the whole file decoded in
  memory: not for an hour-long FLAC.
- **AVPlayer seeks in a FLAC by estimate** unless the asset asks for precise
  timing (`AVURLAssetPreferPreciseDurationAndTimingKey`): the position ran 18 s
  from the sound at the end of a seven-minute FLAC, and the end came late.
  (Since the move to AVAudioEngine, `AVAudioFile` seeks by frame.)
- **AVPlayer empties its output on every rate change** and fills it again, while
  it says it plays: a tempo fader dragged in the app silenced the track for the
  length of the drag. Measured on a local file at volume 0, 30 rate changes
  50 ms apart left 35 of 51 level reports silent (the longest silence 1.5 s)
  with Master Tempo on, and the clock moved 0.48 s in 1.83 s during a drag's
  changes 16 ms apart; it also reported waiting, which the page shows as
  loading. Played from the app's own server, a gap lasted up to 2 s. Not the
  meter's tap (it was neither prepared again nor short of frames) nor the pitch
  algorithm. Safari's `<audio>`, which is AVPlayer underneath, has the same gap;
  Chromium's does not. AVAudioEngine's varispeed and time-pitch units take a new
  rate with no gap: the same measurement leaves 0 of 63 silent, and the macOS
  checks render a drag offline and find no silent 1/30 s.
- **AVAudioUnitTimePitch reports no latency** (0) but holds about 90 ms of the
  track ahead of what is heard (2,048 frames and 40 ms per unit of its rate, at
  the varispeed's rate): the position is the player node's less that, and a
  pause resumes from what was heard.
- **`.dataPlayedBack` never comes when rendering offline**: the end is taken
  from `.dataRendered`, once the units have played what they hold.
- **The tap is handed audio in chunks of about 100 ms** (4096 frames from
  AVPlayer's tap, 4410 at 44.1 kHz from the engine's, whatever size is asked
  for), longer than a report: the meter holds the last peaks between chunks, or
  it flickers to silence.

- **Previous and next**: the playable track either side in the list the track
  was played from, in the order it shows them (its sort, its filter), round
  the ends (after the last, the first), from the keys, Now Playing, and buttons
  either side of play. The lists and the buttons
  are the web UI's (`components/Player/PlayList.jsx`, `lib/player/queue.js`), in
  a browser too; the app offers Now Playing's previous and next while the page
  says there is a track that way. A track played from no list (restored after a
  reload, from a compare dialog) steps through the list shown last.

## Later: not in a phase yet

- ~~**Audio analysis on in the Mac app.**~~ Done: the desktop preset sets
  `player.analysis.source: builtin`, slskd's own analyser, which needs only the
  app's ffmpeg. It runs when asked, one file at a time (`concurrency: 1`): the
  playing track, and each row the downloads list draws, each analysed once and
  kept with its download. Measured in the app: a 279 MB FLAC in 2.8 s, AIFF, MP3
  and FLAC all read, all "clean".
- ~~**Compare on in the Mac app.**~~ Done: the desktop preset sets
  `transfers.compare.source: builtin`, slskd's own comparer, which needs only
  the app's ffmpeg and reads the downloads where they are. Tick two or more
  finished downloads and press Compare: the dialog says which are the same
  recording and, beside each copy, its format, size, length and analysis
  verdict. Nothing is compared until asked, and nothing is stored: what each
  file was reduced to is held in memory for five minutes. It is a preset, so
  `transfers.compare.source: off` in the configuration file turns it off. On
  a server it is off unless `source` is set (`SLSKD_COMPARE_SOURCE`); the
  Docker image sets `builtin`, as it does for analysis
  ([config.md, *Compare*](config.md#compare)). An external provider is
  optional, for either.
- **Send.** Phase 1 is in `main` (`docs/send.md`; the plan is
  `docs/plans/send.md`): finished downloads sent on to a destination, a
  folder for now; the Rekordbox connector is not built yet. The preset turns
  Send on, but nothing shows in the page and nothing is sent until a
  destination is configured, which today is done in `slskd.yml` or
  `SLSKD_SEND_FOLDERS`: the app's Settings has no Send tab yet (that plan's
  slice P).
- ~~**Search Again from the list of searches.**~~ Done, in `main` (pull request
  205): a Search Again icon left of the delete icon on each finished search,
  following `searches.search_again`.
- **Hearing a track before keeping it: the download is the preview.** Dormant
  for now (the owner, 2026-12-04). Soulseek
  has no preview, so any listen is a transfer from the other user, and the wait
  before it starts (their accepting, connecting, perhaps queueing: often 5 to 30
  seconds, sometimes never) is the same whatever is fetched. A partial preview
  (the first part of the file, then cancelled) was designed and prototyped
  (branch `wip/audio-preview-partial`, `docs/audio-preview.md` there), and set
  aside: it starts no sooner than a download, leaves a cut-off upload on the
  other user's side and, when it gave up while queued, an entry in their queue,
  and cannot play an M4A whose index is at the end. What it saves is only the
  rest of the file. The shape to build instead, for both profiles:
  - play on a search result downloads the file into a holding folder, outside
    the downloads and the shares;
  - the player plays it while it downloads (MP3, FLAC, WAV and AIFF play from a
    growing file; M4A once it is complete): the one new piece;
  - Keep moves it to the downloads; Discard cancels it if still running, deletes
    the file and removes it from the list;
  - several at once download side by side in the normal slots, which is a
    preview queue for free; uploads complete as any other, so the other user
    sees nothing unusual.
  Worth keeping from the prototype: the check for an MP4's index before playing,
  and a real download taking precedence over a listen of the same file.
- ~~**Signed out from elsewhere: another account, not only this one again.**~~
  Done: the banner has "Use Another Account…" left of "Sign In Again", opening
  Settings with the account choice showing (`Banner.other` in `MainWindow.swift`).
- ~~**A search's results: the total beside what the filter leaves.**~~ Done, in
  `main` (pull request 206): the Table View's line reads "120 of 3556 files from
  40 of 183 users" with a filter on. The card view keeps its count of users the
  filters hide, at the bottom.
- ~~**Audio conversion, built in.**~~ Done, in `main` (pull request 217), off
  by default for both profiles: a Convert dialog on a download or a selection,
  to an exact format or to what a DJ player takes, never upwards, lossy or
  lossless always shown, the choice remembered per extension. The Mac app's
  ffmpeg now carries the encoders and LAME 4.0 for MP3. How it works and what is
  left: `docs/audio-conversion.md`.
- ~~**Bigger icons in the downloads table.**~~ Done, in `main` (pull requests
  218 and 222): the row's action icons are the row text's size, as the play
  button is, and Show in Finder's lines up with the others. The search
  results table's download icon is the same size.

- ~~**Chat and Rooms in wide mode.**~~ Done: both had their own 1200px cap
  (`.chats`, `.rooms`, from upstream) that wide mode did not lift; they are now
  among the containers it widens to 2400px (`App.css`, `:root.wide`), in both
  profiles.
- **A Windows app.** Under way in its own plan, `docs/plans/windows-app.md`,
  which settles each point below again: W0 to W7 (the shell, setup and
  Settings, connectivity, desktop integration) are in `main`; the installer
  and updates (W8) and daily use (W9) are to come. Two points changed there:
  the router port goes through Windows' own UPnP service and NAT-PMP (Mono.Nat
  was dropped in W6), and the firewall rule is added by the app, from
  Settings, after one administrator prompt. The sketch as it was, first
  planned for after the Mac app has reached a friend (Phases 6 and 7): the
  server, the web UI and the `desktop` profile carry over as they are; the
  shell and the packaging are new:
  - a C# shell (WinForms or WPF) around WebView2, which Windows 10 and 11 come
    with, keeping the Mac shell's contract: the server as a child process under
    `--profile desktop`, the same `SLSKD_*` settings, the window logged in;
  - setup and Settings rewritten in that shell's UI, with folder rules for
    Windows (`C:\Windows`, `Program Files`, `AppData`, the user folder itself)
    and Nicotine+'s settings from `%APPDATA%\nicotine\config`;
  - overrides for what the Mac preset assumes: no Finder names, and originals
    without AIFF and M4A, which WebView2 (Chromium) does not play;
  - the router port through Mono.Nat (MIT; UPnP and NAT-PMP), and the server
    held in a job object so it ends with the app;
  - ffmpeg from an LGPL Windows build, with libopus, since Chromium asks for
    Opus;
  - Velopack (MIT) for the installer and for updates from GitHub Releases;
  - a firewall rule for Soulseek's port added by the installer, and the app
    declared long-path aware, since Soulseek folders nest deep;
  - SmartScreen's "Run anyway" once, the Windows "Open Anyway": avoiding it
    takes a paid certificate.

  Building and the tests run free on GitHub's Windows runners; trying it needs a
  Windows PC, a friend's or a virtual machine.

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
| 7 | Daily use, by a friend (the app is for friends; its builder runs cratedig on a server) | — | the decision to hand it out to more |

Branches: the work is on `main`, merged there before Phase 7 (2026-12-03).
Each change goes on its own branch and pull request, as the rest of the
project's changes do.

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
- Fixed: two `PlayableFileTests` failed on macOS because the temporary folder
  is `/var/...`, which resolves to `/private/var/...`. The fixture now resolves it
  the way the player does, so the whole server suite passes on a Mac.

## Open decisions

1. ~~Closing the window: keep running in the menu bar or quit?~~ Decided: the
   user's choice, in Settings' General. It keeps running unless turned off.
2. ~~Oldest macOS version to support~~ Decided (2026-12-11): macOS 14 (Sonoma),
   on Apple silicon and Intel. Checked in the built app: every binary's minimum
   is 14.0 or lower and nothing links outside the bundle. .NET 10 runs on 14,
   though Microsoft's support matrix no longer tests it there (out of support
   since 2026-09-14); raising the minimum to 15 would only follow that matrix.
3. Is a Nicotine+ settings import worth it, or is a four-step setup enough?
4. ~~**The search's cap of 250 users.**~~ Decided and built, for both profiles
   (in `main`, merged here): no cap on users unless `searches.response_limit` is
   set, and `searches.file_limit` (25,000) as the safety net; see `docs/config.md`,
   *Search Limits*. The cap kept whoever answered first: with an open port, one
   search ended after 0.8 s with 250 users and 1,535 files; without the cap the
   same search ran 40 s and kept 1,318 users and 15,353 files. The desktop
   preset needs nothing of its own: the default is what it should have.

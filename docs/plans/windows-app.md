# Plan: cratedig as a Windows app

Status: started 2026-12-06 (open question 1 settled as recommended). Done:
W0 (measured, below), W1, W2 and W3 (in `main`). W4: built, on its branch
(*W4, as built* below). Slug `windows-app`. Base branch: `main`.

Builds on `docs/desktop-app-plan.md`, the Mac app's plan, and its sketch under
*Later*, *A Windows app*. That plan's *Rules that keep it agnostic* hold here
unchanged: every server change is an option whose default is today's
behaviour, `desktop` is a preset chosen at startup, one server and one web
build, the gate is enforced on the server, and platform code lives in a few
places only.

## Decided already, not reopened here

From the Mac plan (*A Windows app*) and its Phase 6:

1. **The same server, web UI and `desktop` profile.** The shell and the
   packaging are new; nothing about the Docker image changes.
2. **A C# shell around WebView2**, which Windows 10 and 11 come with, keeping
   the Mac shell's contract: the server as its child under `--profile
   desktop`, the same `SLSKD_*` settings, the window logged in.
3. **Setup and Settings in the shell's own UI**, as on the Mac, since they come
   before the server can sign in and need the system's folder pickers.
4. **Nothing paid, nothing hosted but on GitHub**, releases built by GitHub
   Actions, and updates that ask before they install.
5. **The tempo helper stays out of releases** until its complete source can be
   offered with them, the same rule as the Mac's (`docs/tempo-helper.md`).
6. **Not before the Mac app has reached a friend** (its Phases 6 and 7). See
   open question 1 for which slices can go earlier.

## Goal

1. **A Windows app for the same friends**: no terminal, no config file, no
   login page, no ffmpeg to install. Downloads land in their own Downloads
   folder. It works while the PC is on and the app is running, as SoulseekQt
   and Nicotine+ do.
2. **The page's contract with its shell becomes platform-aware**, so one web
   build works in both shells and in a browser, with each shell saying what it
   offers.
3. **The server learns what Windows needs**, each as an option that changes
   nothing elsewhere: names Windows refuses, low priority for ffmpeg.
4. **A Windows build of everything the app carries**: the server for
   `win-x64`, an LGPL ffmpeg with Opus, and the tempo helper's existing
   `x86_64-pc-windows-msvc` build where a release may carry it.
5. **An installer and updates** from GitHub Releases, per user, no
   administrator rights.
6. **Tests that run without Windows** wherever the logic allows, and a testing
   routine on a Windows VM for the rest.

## Non-goals

- **A paid code-signing certificate.** SmartScreen's "Run anyway" once is the
  Windows equivalent of the Mac's *Open Anyway* (see *Signing*).
- **ARM64 Windows.** x64 only for now (see *ARM64*).
- **The Microsoft Store, MSIX, or winget.** A per-user installer from GitHub
  Releases only.
- **Starting at sign-in.** The Mac app does not either.
- **A native audio player** like the Mac's `NativeAudio.swift`, unless the
  first slice's measurements argue for one (open question 4).
- **The page's menu as the window's title bar** in the first version (open
  question 5).
- **Importing SoulseekQt's settings.** Nicotine+ only, as on the Mac.
- **Sharing code between the two shells.** Swift and C# stay apart; what they
  share is the page's contract and the server's settings.

## Every Mac feature, decided

*Carried over* means the same behaviour with Windows' API; *left out* says
why. File names are the Mac's, in `macos/Sources/cratedig/`.

### The server and the window

| Mac feature | Windows | Notes |
|---|---|---|
| Server as a child under `--profile desktop` (`ServerController.swift`) | Carried over: `System.Diagnostics.Process`, `CreateNoWindow`, output read continuously, last 200 lines kept | The server's environment is built as the Mac's is, plus what Windows processes need: `SystemRoot` (without it sockets and cryptography fail), `TEMP`, `TMP`, `USERPROFILE`, `APPDATA`, `LOCALAPPDATA`, and a `PATH` of the system folder only. |
| The server dies with the app | Windows equivalent: a job object with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` (`CreateJobObject`, `SetInformationJobObject`, `AssignProcessToJobObject`), assigned as soon as the server starts | When the shell ends in any way, Task Manager included, Windows ends the server and every ffmpeg it started. This replaces most of the Mac's leftover-server check; the pid file and its check stay as a second line (`Process.GetProcessById`, then the executable's path compared with ours). |
| Quit stops the server (SIGTERM, then waits) | Windows equivalent: `DELETE /api/v0/application` with the window's token (the server's own Shut Down: it cancels, stops, and exits within half a second), then wait up to 10 seconds, then end the job | Windows has no SIGTERM to send to a process without a console. Sending a console control event from a GUI parent is fragile; the API is already there and authorised. |
| Restart after a crash, three times in five minutes; failures shown with the last lines | Carried over | Same rules. |
| Fixed UI port (5030 when free), web login, JWT key in `desktop.json` | Carried over | The port check binds as the server would, which also catches ranges Windows reserves for Hyper-V and WSL (bind refused although nothing listens). |
| The window logged in: token into `sessionStorage` before any script | Carried over: `CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync` | Same injected line, with `window.cratedigShell` for Windows (see *The page's contract*). |
| Closing the window destroys the web view; the server keeps running | Carried over: the WebView2 control is disposed; WebView2's browser process ends shortly after the last view goes | To measure as the Mac's Phase 0 did: memory with the window open and closed. |
| Only the UI opens in the window; other sites go to the browser; `data:`, `blob:`, `file:` not opened | Carried over: `NavigationStarting` and `NewWindowRequested` cancel anything not at the server's scheme, host and port; `http`, `https` and `mailto` go to the default handler through `ShellExecute` | |
| Page messages listened to from the main frame and the server's origin only | Carried over: `CoreWebView2.WebMessageReceived` fires for the top-level document only (frames have their own event, never subscribed); `e.Source` checked against the server's origin | |
| Alerts, confirms and the page's own file input | Carried over: WebView2 shows its own dialogs; `ScriptDialogOpening` replaces them with the shell's if they look out of place | |
| Web content process crash: reload | Carried over: `ProcessFailed`, reload | |
| Menu bar item (Open, Settings, Quit, status lines) | Windows equivalent: a notification area icon (`System.Windows.Forms.NotifyIcon`) with the same menu and the two status lines; left click opens the window | Windows 11 puts new icons in the overflow. The first time the window is closed, a notification says once that cratedig keeps running there. |
| App menu, Edit, View, Window menus | Mostly left out: Windows apps of this kind have no menu bar, and the page has its own menu | About and Check for Updates move to the notification area menu and Settings' General. Copy and paste work in WebView2 without a menu. |
| Go menu, ⌘1 to ⌘9 | Carried over as Ctrl+1 to Ctrl+9, with no menu | Handled in the shell (WebView2's accelerator key event), with the browser's own accelerators off (`AreBrowserAcceleratorKeysEnabled = false`: no print, no browser find, no developer tools). |
| ⌘F Find, ⌘, Settings, Reload, Back | Carried over as Ctrl+F, Ctrl+comma, F5 and Ctrl+R, Alt+Left | |
| Single instance | Windows equivalent, new: a named mutex for the shell; a second launch tells the first to show its window (a named pipe) and exits | macOS gives this for free; Windows does not, and a second shell would start a second server that the server's own mutex refuses. |
| The page's menu as the title bar (`WindowHeader.swift`) | Left out at first: an ordinary title bar, dark in the dark appearance (`DwmSetWindowAttribute`, `DWMWA_USE_IMMERSIVE_DARK_MODE`) | Possible later with WebView2's `IsNonClientRegionSupportEnabled` and CSS `app-region: drag`, with the caption buttons at the right. Open question 5. |
| The app's banner above the page (not signed in, signed in elsewhere, password refused) | Carried over | A row above the web view, in WPF. |
| Debug bridge (`DebugBridge.swift`, `CRATEDIG_DEBUG_PORT`) | Carried over, same endpoints and token file; plus WebView2's DevTools Protocol on loopback (`--remote-debugging-port` through `CoreWebView2EnvironmentOptions.AdditionalBrowserArguments`), only when the variable is set | The DevTools Protocol lets a test tool attach to the page (Playwright's `connectOverCDP`). See *Testing on Windows*. |

### Settings and setup

| Mac feature | Windows | Notes |
|---|---|---|
| Setup: Welcome, Sign in or Create, Share your music (`Setup.swift`, `Account.swift`) | Carried over in WPF, same wording and the same handling of Soulseek's refusals | |
| Settings in tabs: General, Account, Sharing, Downloads, Conversion, Network (`SettingsWindow.swift`) | Carried over in WPF, as a window with a tab row; one set of changes applied together | Every choice becomes the same `SLSKD_*` variable `DesktopSettings.environment` sets. |
| Appearance: Same as Mac, Light, Dark | Carried over as Same as Windows, Light, Dark: `CoreWebView2Profile.PreferredColorScheme` for the page, WPF's Fluent theme (`ThemeMode`, .NET 9 and later) for the shell's windows, the title bar as above | The page follows it as the system's, as on the Mac. |
| Folder pickers (`NSOpenPanel`) | Windows equivalent: WPF's `OpenFolderDialog` (.NET 8 and later) and `OpenFileDialog` | Windows' dialog cannot offer files and folders in one picker: Convert Files offers files, and a second item offers a folder. |
| Folder rules for sharing (`SharedFolders.swift`) | Windows equivalent, new rules: refused are a drive's root on the system drive, `Windows`, `Program Files`, `Program Files (x86)`, `ProgramData`, `Users`, the user's own folder, anything in `AppData`, hidden or system folders, cratedig's own folders, the downloads folder, and a folder inside or around one already shared. Asked first: Documents, Desktop, Downloads, Pictures, Videos, a OneDrive folder, a whole other drive | Paths compared case-insensitively, after resolving links. |
| Downloads folder rules (`checkDownloads`) | Same, with the Windows list | |
| Share aliases (`serverValue`) | Carried over | Same format. |
| Nicotine+ import (`NicotineImport.swift`) | Carried over: Nicotine+'s config under `%APPDATA%\nicotine` (the exact file to confirm against Nicotine+'s source), same parser | Its shared folders are Windows paths. |
| Speed, slots, retries, retention, rooms, profile text and picture, conversion rules | Carried over | Same variables. |
| Time zone handed to the server (`SLSKD_WATCH_TIMEZONE`) | Carried over: `TimeZoneInfo.Local`, converted to an IANA name (`TimeZoneInfo.TryConvertWindowsIdToIanaId`) | The server expects IANA names. |
| Settings stays open when the window closes | Carried over | |
| Open Advanced (the System page) | Carried over | |

### Measured in W0 (2026-12-06)

The spike (branch `spike/windows-webview2`, not merged): a WPF window hosting
WebView2 158 on Windows 11, with a test page, driven over remote desktop.

| Question | Measured | So |
|---|---|---|
| What WebView2 plays as it is | WAV, FLAC, MP3, AAC in M4A, Ogg Vorbis, Opus in Ogg and in WebM. Refused: AIFF, ALAC in M4A, WMA, WavPack (APE not measured: no fixture could be made) | `player.originals` on Windows: the desktop preset's AIFF and M4A come out; the server transcodes them, to Opus in WebM (W2's ffmpeg has it) |
| The level meter (`createMediaElementSource` into an `AnalyserNode`) | Reads every format that plays, about -61 dBFS from a -40 dB test tone; a muted element feeds silence, as in Chrome | The page's player and meter as they are; no native player (open question 4) |
| Media Session and the keyboard's media keys | `navigator.mediaSession` with every action handler; the play and next keys arrive as `pause` and `nexttrack` | Carried over by the page with no shell code; Windows' media overlay itself not seen in a screenshot |
| Drag a file out to Explorer | A page message, then `DragDrop.DoDragDrop` with a `FileDrop`: Explorer copies the file. At the press WPF's `Mouse.LeftButton` read Released while `GetAsyncKeyState` read down | The shell checks the button with `GetAsyncKeyState` |
| Files and folders dropped on the page | The page sends the `File` objects with `chrome.webview.postMessageWithAdditionalObjects`; the host reads `CoreWebView2File.Path`: full paths, a folder marked as one. A dropped item's `FileSystemHandle` arrives as nothing | The page's own drop handling, as on the Mac; no drop area of the shell's own |
| Memory and CPU | With the window open: about 400 MB working set, 130 MB private, across the shell and six WebView2 processes; idle CPU under 1% of one core. With the web view disposed, only the shell stays: 55 to 65 MB working set | As the Mac: dispose the web view when the window closes |
| Starting a second copy | The second WebView2 on the same user data folder fails with `0x8007139F` | The single-instance rule above is required, not only tidy |

### What the page asks of the shell, and the rest

| Mac feature | Windows | Notes |
|---|---|---|
| Show in Finder (`ShowInFinder.swift`) | Windows equivalent: "Show in folder", through `SHOpenFolderAndSelectItems` (the file selected in Explorer), or the folder when the file has gone | Only shown, never opened: never `ShellExecute` on the path. "Show in folder" is the words Windows' own browsers use. |
| Dragging a download out (`FileDrag.swift`) | Windows equivalent, to try in slice W0: on the page's `dragFile` message, with the left button still down, WPF's `DragDrop.DoDragDrop` with a `DataObject` holding the file (`DataFormats.FileDrop`), copy only | The press lands in WebView2's own window, so whether the drag loop takes the mouse over from there is the thing to measure. If it does not, left out; Show in folder stays. Same rule: an existing file inside the downloads folder, links resolved. |
| Files dropped on the window to convert | Windows equivalent: the page takes the drop itself and hands the files to the shell with `chrome.webview.postMessageWithAdditionalObjects`; the shell reads each `CoreWebView2File.Path` | The page still never sees a path. The page also drives its own drop target from `dragenter` and `dragleave`, where on the Mac the shell tells it (`cratedigFilesOver`). The shell checks every path as the Mac's `droppedFiles` does. |
| Choose files to convert, choose a folder for copies | Carried over with the dialogs above | Same answers to the page (`cratedigConvertFiles`, `cratedigFolderChosen`). |
| Notifications (`Notifications.swift`): downloads finished, messages, signed out, conversions ended | Windows equivalent: toast notifications through the WinRT API in the Windows SDK projection (`Windows.UI.Notifications.ToastNotificationManager`), no package | An unpackaged app needs an AppUserModelID: set for the process (`SetCurrentProcessExplicitAppUserModelID`) and registered under `HKCU\Software\Classes\AppUserModelId\<id>` with a name and icon. A click is heard in the process (`ToastNotification.Activated`), which is enough because toasts are only sent while the app runs; the shell clears its toasts on Quit. Settings' General opens Windows' notification settings (`ms-settings:notifications`). |
| Dock badge (`DockBadge.swift`) | Windows equivalent: a number over the taskbar button (WPF's `TaskbarItemInfo.Overlay`), and in the notification area icon's tooltip | Only while the window exists; the tooltip always. |
| Dock bounce on a refusal | Windows equivalent: `FlashWindowEx` on the taskbar button, or the notification area icon's balloon when the window is closed | |
| Keeping the computer awake (`KeepAwake.swift`) | Windows equivalent: a power request (`PowerCreateRequest`, `PowerSetRequest` with `PowerRequestSystemRequired`), reason "Transferring files", cleared when nothing moves | Shown to the user in `powercfg /requests`. The display still sleeps; closing a laptop's lid still sleeps it. |
| Now Playing and the media keys (`NowPlaying.swift`) | Decided by W0: WebView2 routes the media keys to the page's Media Session, so the page keeps it and the shell has no code for it. The shell does not offer `nowPlaying` | One entry in the overlay, not two. Had W0 found otherwise, the shell would have used `SystemMediaTransportControls` for its window, fed by `reportNowPlaying`. |
| The native player (`NativeAudio.swift`) | Left out, unless W0 argues for it (open question 4) | On the Mac it exists for two WebKit faults: a second, dead Now Playing row, and a gap at every rate change. Chromium has no rate-change gap, and the page's browser path (its own `<audio>`, Signalsmith for tempo, the Web Audio meter) is what Chrome and Edge users already run. The shell does not offer `audio`, so the page uses that path. |
| Router port mapping (`PortMapper.swift`) | Windows equivalent: Mono.Nat (UPnP IGD and NAT-PMP; no PCP) | Same statuses and wording: open, not supported, switched off, double NAT, no answer, through a VPN. Mapped with a lifetime and renewed; removed on Quit. Double NAT from the external address it reports (private or `100.64.0.0/10`); VPN from the interface the default route uses (`NetworkInterfaceType.Ppp`, `Tunnel`, or a known VPN adapter description). |
| Listening port chosen once from 50301-50399 | Carried over | Same reasons. |
| Sparkle updates (`Updater.swift`) | Windows equivalent: Velopack | See *Installer and updates*. |
| The `.dmg` and Open Anyway | Windows equivalent: Velopack's `Setup.exe`, and SmartScreen's "Run anyway" | See *Signing*. |
| Folder permission prompts (macOS privacy) | No equivalent needed, with two exceptions to handle | Windows has no per-app folder consent. But Defender's *Controlled folder access*, when a user has turned it on, blocks writes to Documents, Pictures, Music, Videos and Desktop; and the firewall asks about Soulseek's port (see *Firewall*). A refused write shows a message pointing to Windows Security, *Ransomware protection*, *Allow an app*. |
| Ad hoc or certificate signing for a stable identity | Left out | On the Mac a stable identity keeps the folder permission across updates. Windows ties nothing to a signature that the app needs, and a self-signed signature earns no SmartScreen trust. |
| About window: licence, modified-version notice, source link, FFmpeg's licence | Carried over, with the Windows parts' notices added (see *Third-party pieces*) | Reached from the notification area menu and Settings' General. |

## What the desktop profile assumes about macOS

Checked against `src/slskd/Core/Profiles.cs`:

| Preset value | On Windows | What to do |
|---|---|---|
| `transfers.download.destination.finder_names` (colon and leading dot replaced) | Harmless: Windows' own name rules already replace the colon (`FileSafety.SanitizeFilename`), and a leading dot does not hide a file in Explorer | Keep. |
| `player.originals` adds `aiff`, `aif`, `m4a` | Chromium does not play AIFF (it says so, and the file is transcoded). It says it plays `audio/mp4`, but not ALAC, so an ALAC `.m4a` fails to load first and is then transcoded | The shell sets `SLSKD_PLAYER_ORIGINALS` to the list W0 measures (likely `flac,wav,mp3,ogg,opus`, plus `m4a` only if a failed first load costs little). No server change. |
| The transcode codec | The page asks for AAC only on WebKit (`audioGraph.js`); everywhere else the server's default, Opus in WebM, which needs ffmpeg's `libopus` encoder and `webm` muxer | The Windows ffmpeg build adds both (W2). The Mac's build has neither. |
| `player.analysis.builtin.write_bpm` | Needs the tempo helper; without it, nothing happens | Keep. |
| Paths | The preset sets none; the shell passes every folder | See *Where things live*. |
| Everything else (`web.*`, `searches.search_again`, `shares.*`, `transfers.conversion.*`, `metrics.runtime_stats`, the GC and thread pool settings) | Platform-neutral | Keep. Thread pool spinning and GC to be measured again on Windows in W9, as the Mac's Phase 0 did. |

What the server itself still needs on Windows (W1):

- **Names Windows refuses.** `SanitizeFilename` replaces the characters
  Windows does not allow, but not a name that ends in a dot or a space
  (`Live.`, a folder named after an album ending in `...`), which Windows
  silently trims, nor the reserved device names (`CON`, `PRN`, `AUX`, `NUL`,
  `COM1` to `COM9`, `LPT1` to `LPT9`, with or without an extension). First
  measured (does .NET's path handling trim them, and does the server then lose
  track of the file?), then a new option,
  `transfers.download.destination.windows_names`, off by default, that the
  Windows shell turns on (`SLSKD_...`). Not in the `desktop` preset: on a Mac
  those names are fine.
- **Low priority for ffmpeg and the tempo helper.** `MediaTool` runs them
  under `nice` where it exists; on Windows there is no `nice`, so they run at
  normal priority. On Windows, set the started process's
  `PriorityClass` to `BelowNormal` (or `Idle`) when `lowPriority` is asked.
  No option needed: it is what `lowPriority` already means.
- **The server's name in the firewall prompt.** Windows names the program by
  its file description. Published as is, that is `slskd`; the Windows build
  sets `-p:AssemblyTitle="cratedig server"` (build-time only, like
  `CratedigDesktop`).
- **Share scans and OneDrive.** The share scanner skips reparse points
  (`ShareScanner.cs`, `AttributesToSkip`), and OneDrive's files on demand are
  reparse points, so a Music folder kept by OneDrive may share nothing. To
  measure on the VM with a OneDrive folder; at least, Settings says so when a
  chosen folder is OneDrive's.
- **The server's test suite on Windows.** `ci.yml` runs it on Ubuntu only.
  Run it once on `windows-latest` and decide per failing test: a real
  Windows bug, or a test that assumes `/` paths.
- **Long paths.** .NET adds the long-path prefix itself, so the server needs
  nothing. ffmpeg and the tempo helper receive the paths as arguments: check
  both with a file whose full path is over 260 characters (W2, W9).
- **The single-instance mutex** is named after `slskd`, per session. A
  friend who also runs upstream slskd on the same PC cannot run both; the
  Mac has the same limit. Left as it is.

## The page's contract

The page finds its app through one channel and asks the app, request by
request, whether it takes one. All of it is in
`src/web/src/lib/desktopApp.js`; `nativeAudio.js` uses the same channel. The
shell calls back through `window.cratedig*` functions (`cratedigGo`,
`cratedigMedia`, `cratedigFind`, `cratedigAudio`, `cratedigConvertFiles`,
`cratedigFilesOver`, `cratedigFolderChosen`, `cratedigNotifications`,
`cratedigNotified`, `cratedigHeader`).

The Windows shell keeps every message and every callback as it is. The
contract, from W3:

1. **One channel for both shells.** `channel()` is
   `window.webkit?.messageHandlers?.cratedig` or, where that is absent,
   `window.chrome?.webview`; `post(message)` sends on it. Both take
   `postMessage(object)`; WebView2 delivers the object as JSON. A plain Edge
   or Chrome tab has no `chrome.webview`, so a browser stays a browser.
2. **The shell says what it is and what it takes**, at document start:
   `window.cratedigShell = { platform: 'mac' | 'windows', offers: [...] }`,
   `offers` listing the `action` names its message handler takes. The page
   reads it with `shell()`, `platform()`, `inDesktopApp()` (any shell) and
   `offers(name)`, and each feature checks its own request:

   | Request | Mac | Windows | What the page offers with it |
   |---|---|---|---|
   | `showInFinder` | yes | yes | Show in Finder, Show in folder |
   | `dragFile` | yes | yes | A download's name dragged out |
   | `sections` | yes | yes | The Go menu, and `cratedigGo` |
   | `nowPlaying` | yes | no | The shell's Now Playing and `cratedigMedia`, in place of the page's Media Session |
   | `audio` | yes | no | The shell's player (`nativeAudio.js`) |
   | `window` | yes | no | The page's menu as the title bar |
   | `chooseFiles` | yes | yes | Convert in the menu, Choose Files |
   | `chooseFolder` | yes | yes | The folder for the copies |
   | `dropFiles` | no | yes | The page's own drop target, files sent with `postMessageWithAdditionalObjects` |
   | `conversionsEnded`, `notify`, `notifications` | yes | yes | Toasts as notifications |
   | `openSettings` | yes | yes | Settings in the menu opens the shell's |
   | `logOut`, `restartServer` | yes | yes | Log Out and Restart on the System page |

   The Mac shell sets it (`PageMessages.offers` in `MainWindow.swift`), and
   still sets `window.cratedigNativeAudio` for a page from before. A page in
   a Mac shell that declares nothing (an older app) takes the WebKit channel
   as the Mac with every request it took then, `audio` only where
   `cratedigNativeAudio` is set. A WebView2 that declares nothing, or a
   declaration with no channel, is a browser. Being in either app at all
   (`inDesktopApp()`) decides only what any shell changes: the theme follows
   the system (`App.jsx`, `savedTheme`), no theme toggle, the back link,
   Find (`cratedigFind`), no Shut Down.
3. **Words per platform** (`shellWords()`): "Show in Finder" is "Show in
   folder" on Windows, "Show the copy in Finder" is "Show the copy in
   Explorer", and "this Mac" is "this computer"; outside the app, "works in
   the cratedig Mac app" is "works in the cratedig app". The message names
   stay as they are (`showInFinder`), as they are the contract, not words
   anyone reads.
4. **Media Session** follows `offers('nowPlaying')`, not the platform: where
   the shell takes Now Playing (the Mac), the page reports to it and hears
   its commands; elsewhere (Windows, a browser) the page keeps its own Media
   Session, which W0 measured working in WebView2.
5. **Dropped files on Windows**: where the shell takes `dropFiles` and its
   channel has `postMessageWithAdditionalObjects`, and the server converts
   such files, the page listens for drags of files on the document, drives
   its own drop target, and sends the dropped `File` objects with
   `chrome.webview.postMessageWithAdditionalObjects({ action: 'dropFiles' },
   files)`. The shell reads each `CoreWebView2File.Path`, checks it as the
   Mac's `droppedFiles` does, and answers through `cratedigConvertFiles`, as
   on the Mac. The Mac keeps its own drop handling.

Tests: `desktopApp.test.js` covers the Mac channel, an older Mac shell, the
WebView2 channel and a browser; `ConvertFiles.test.jsx` the drop on Windows
and its words; `Tempo.test.jsx` the Media Session in the Windows app.

## Where things live

| Location | What |
|---|---|
| `%LOCALAPPDATA%\cratedig\` | Velopack's install folder: `current\` holds the app and is replaced on each update; `Update.exe` beside it. Removed on uninstall. |
| `%LOCALAPPDATA%\cratedig\WebView2\` | WebView2's user data (the page's local storage, caches). Set explicitly: left to its default it would sit inside `current\` and go with every update. Removed on uninstall. |
| `%APPDATA%\cratedig\` | `desktop.json`, the server's application folder (its settings, database, logs), partial downloads, the player cache, the debug token. Outside the install folder, so it survives updates and uninstalling, as the Mac's Application Support folder does. Open question 6. |
| The user's Downloads folder, `cratedig\` inside it | Finished downloads. Found with `SHGetKnownFolderPath(FOLDERID_Downloads)`: .NET's `Environment.SpecialFolder` has no Downloads, and the user may have moved it to another drive. |

`desktop.json` is readable by the user only by where it lives (a user's
`AppData` is not readable by other users). It holds the web login, the JWT
key and the Soulseek password in the clear, as the Mac's does.

## Firewall

The server listens for Soulseek on all interfaces. The first time it does,
Windows Defender Firewall asks whether "cratedig server" may accept
connections. Facts that shape the plan:

- **Allowing needs administrator rights** (the dialog's button carries the
  UAC shield). A per-user install cannot add the rule itself.
- **Cancelling, or a standard user who cannot allow, adds block rules** for
  the program, which win over allow rules.
- **The rule names the program by path.** Velopack's `current\` folder keeps
  its path across updates, so one answer lasts.
- The web UI listens on `127.0.0.1` only and causes no prompt.

So: setup's sharing screen says, before the server first starts with an
account, that Windows will ask and that Allow is the answer. Settings'
Network reads the rules for the server's path (`INetFwPolicy2`, through its
COM interface; reading needs no rights) and says, in plain words, whether
others can connect. Where a block rule or no allow rule is found, a button
runs one elevated command, after UAC, that removes the program's block rules
and adds an inbound allow rule for it on private networks. Public networks
are left as the user chose; Settings says when the current network is marked
public.

## Signing

- **Unsigned, at first.** A `Setup.exe` downloaded from GitHub carries the
  mark of the web, and SmartScreen shows "Windows protected your PC": *More
  info*, then *Run anyway*, once. Updates that Velopack downloads itself carry
  no such mark, so they do not ask again. Install notes for a friend show the
  two clicks.
- **No self-signed certificate.** It is not trusted on anyone's PC, so it
  changes nothing for SmartScreen, and unlike the Mac nothing on Windows
  depends on a stable signature.
- **Free signing exists for open-source projects**: the SignPath Foundation
  signs builds made by a project's CI, with the Foundation named as
  publisher. Its terms exclude components that are not open source, which
  includes the tempo helper while its source is private. Open question 3.
- **Risks:** Windows 11's Smart App Control, where it is on (it is on only on
  some fresh installs), blocks unsigned programs with no override. And
  Defender sometimes flags a new unsigned installer. Both are reasons to
  revisit signing if a friend meets them.

## Installer and updates

- **Velopack** builds `Setup.exe`: per user, into `%LOCALAPPDATA%\cratedig`,
  no administrator rights, a Start menu shortcut, the app started after
  install. Its dependency check can install the WebView2 runtime where it is
  missing (`--framework webview2`), which matters only on old Windows 10
  installs.
- **Self-contained:** the shell and the server each carry their .NET runtime,
  so a friend installs nothing else. Installing a shared .NET runtime would
  need administrator rights.
- **Updates:** Velopack's `UpdateManager` with its GitHub source (the repo's
  releases), checked daily and from "Check for Updates…". The shell asks with
  its own dialog: Install and Restart, Later, Skip This Version (kept in
  `desktop.json`). Installing stops the server first (Quit's path), then
  `ApplyUpdatesAndRestart`. Velopack replaces `current\`, so nothing may be
  running from it: the job object sees to the server and ffmpeg.
- **Releases:** one tag, one GitHub Release for both platforms (open question
  2). The Mac's feed is the *latest* release's `appcast.xml`, so a
  Windows-only release would break the Mac's updates if it became the latest.
- **Integrity:** Velopack checks each package's hash against the release's
  `releases.win.json`. Unlike Sparkle, the feed carries no signature of its
  own: an update is as trustworthy as the repo's releases. Write access to
  releases stays with the owner.

## ARM64

No, for now. Windows 11 on ARM runs x64 programs under emulation, WebView2
included, so the x64 app should work there, untested. A native ARM64 build
would need `win-arm64` for the shell and the server (possible), ffmpeg built
for `aarch64-w64-mingw32` (possible), and the tempo helper, which rbx-sdk
does not build for ARM64 Windows. GitHub has ARM64 Windows runners for public
repos. Revisit when a friend has an ARM PC.

## Building

- **On GitHub, `windows-latest`**: the shell (WPF needs Windows to run its
  build tasks reliably and to test), Velopack's packaging, the shell's tests
  and the server's tests on Windows.
- **On a Mac or Linux**, also possible: `dotnet publish --runtime win-x64`
  for the server (cross-targeting works for console and ASP.NET apps,
  ReadyToRun included); the shell compiles with `EnableWindowsTargeting=true`
  but cannot run; ffmpeg cross-compiles with mingw-w64 (Homebrew's
  `mingw-w64` on a Mac, Ubuntu's on a runner); and Velopack can pack for
  Windows elsewhere (`vpk [win] pack`), without signing. Useful for a quick
  build to copy onto the test VM; the release is always CI's.
- **The repo's shell scripts** stay Bash, run in Git Bash on the Windows
  runner, as `docs/tempo-helper.md` already does for the helper.

## Third-party pieces

Checked on each registry page or repo on 2026-12-06. Newest stable versions;
pinned when added.

| Piece | Exact name | Version | Licence | Why |
|---|---|---|---|---|
| WebView2 SDK | NuGet `Microsoft.Web.WebView2` (Microsoft, reserved ID prefix) | 1.0.4370.26 | Microsoft's BSD-style licence (the package's `LICENSE.txt`); its `WebView2Loader.dll` is redistributed, so its notice goes with the app | The web view. The runtime itself is Windows'. |
| Port mapping | NuGet `Mono.Nat` (repo `github.com/mono/Mono.Nat`) | 3.0.4, from October 2022 | MIT | UPnP IGD and NAT-PMP. Last released in 2022 and small; it targets `net6.0` and `netstandard2.0`, both usable on .NET 10. If it fails a router W6 meets, Windows' own UPnP interface (`HNetCfg.NATUPnP`, UPnP only) is the fallback. |
| Installer and updates | NuGet `Velopack` (library, reserved ID prefix) and the .NET tool `vpk`, both from `github.com/velopack/velopack` | 1.2.161 | MIT | Installer, updates from GitHub Releases, delta packages. |
| ffmpeg | ffmpeg's own source release, the version `bin/build-ffmpeg-macos` pins (9.1) | As the Mac's | LGPL-2.1-or-later (no `--enable-gpl`) | Built by a new `bin/build-ffmpeg-windows`, see W2. |
| LAME | LAME's source, as the Mac's (4.0) | As the Mac's | LGPL | MP3 for conversion. |
| libopus | The Opus project's source release, pinned by SHA-256 as LAME is | Newest stable at W2 | BSD-3-Clause | Chromium's transcode is Opus in WebM. |
| mingw-w64 | Ubuntu's `mingw-w64` package on the runner; Homebrew's `mingw-w64` on a Mac | The runner's | Its runtime parts linked into ffmpeg are under permissive licences (notice included) | The cross compiler for ffmpeg. |
| Actions | `actions/checkout@v7`, `actions/setup-dotnet@v6`, `actions/setup-node@v7`, as `macos.yml` | | | Nothing new. |

Not taken:

- **A prebuilt ffmpeg** (BtbN's FFmpeg-Builds, its LGPL variant): ready to
  use, but a full build with every codec and network protocol, much larger,
  and a different configuration from the Mac's, so the server's
  `-format_whitelist` would meet different demuxers on each platform. Kept as
  the fallback for W0's prototype only.
- **A notification or tray package** (the Windows Community Toolkit's
  notification helpers, `H.NotifyIcon`): the WinRT API and WinForms'
  `NotifyIcon` are in the framework.
- **WinUI 3 and the Windows App SDK**: a second runtime to ship; WPF covers
  what the shell needs.
- **NAudio or a Media Foundation player**: only if open question 4 goes that
  way.

## The shell's layout

```
windows/
  Core/      cratedig.Desktop.Core.csproj, net10.0: the logic, no Windows APIs
             (settings and their environment, folder rules, Nicotine+'s parser,
             notification diffing, badge text, port status wording, page message
             checks, which file a drag or Show in folder may name)
  App/       cratedig.csproj, net10.0-windows10.0.19041.0, WPF with WinForms for
             NotifyIcon: windows, WebView2, Win32 and WinRT calls
  Tests/     xUnit (as the server's tests), against Core: runs on any OS
  app.manifest   longPathAware, per-monitor DPI, Windows 10 and 11
```

`Core` holds what `macos/Checks` checks on the Mac, written as tests that
also run on Ubuntu in `ci.yml` and on a Mac. The Windows-only code is kept
thin. Windows code lives in `windows/`, `bin/*-windows` and
`.github/workflows/windows.yml` only, the Windows half of the Mac plan's
rule 5.

## Slices

Sizes: **S** a day or two, **M** about a week, **L** two weeks or more, of
focused work.

### W0: measure (a spike, not merged)

Branch `spike/windows-webview2`. **S.**

**Goal.** Settle the questions the rest depends on, on the test VM, with the
smallest WebView2 host that loads a server started by hand.

**Measure.**
- What WebView2 plays as it is: AIFF, WAV, FLAC, MP3, M4A with AAC and with
  ALAC, Ogg Vorbis, Opus, WMA, APE, WavPack (as the Mac's table was made).
- Whether the page's Media Session shows in Windows' media overlay and gets
  the keyboard's media keys, inside WebView2.
- Whether the Web Audio level meter reads every original and the Opus
  transcode.
- The page's tempo through Signalsmith and through `playbackRate`: gaps while
  the fader moves.
- A drag out with `DoDragDrop` started from a page message (W0's open risk).
- Dropped files through `postMessageWithAdditionalObjects`: paths arrive,
  folders included.
- Memory and CPU: window open, window closed, as Phase 0 measured on the Mac.

**Done when** the results are written into this plan (a table under *Every
Mac feature, decided*) and open questions 4 and 5 can be answered.

### W1: the server on Windows

Branch `feat/windows-server`. **S.** Starts any time; touches no shell.

**Files.** `src/slskd/Player/MediaTool.cs` (priority on Windows),
`src/slskd/Transfers/Downloads/` (the Windows names option, beside
`FinderNames.cs`), `src/slskd/Core/Options.cs`, `docs/config.md`,
`tests/slskd.Tests.Unit/**`, `.github/workflows/ci.yml` (a server test job
on `windows-latest`).

**Checks.** The names option: a test per rule, and `ProfilesTests` still
pins every default. `MediaTool` on Windows runs ffmpeg below normal priority
(a test that reads the started process's priority, Windows only). The server
suite passes on `windows-latest`, each fix said in the PR.

**Done when** the checks pass and the Docker image's defaults are unchanged.

### W2: ffmpeg for Windows

Branch `feat/windows-ffmpeg`. **S to M.** Starts any time.

**Files.** `bin/build-ffmpeg-windows`: the Mac script's configuration (same
demuxers, decoders, encoders, muxers, filters), plus `libopus` and the `webm`
muxer, cross-compiled with mingw-w64 for `x86_64-w64-mingw32`, everything
static, LGPL only. The same notices: `LICENSE.md`, `COPYING.LGPLv2.1`,
`COPYING.LAME`, Opus's licence, mingw-w64's runtime notice, and
`SOURCE.txt` with versions, URLs, checksums and the script.

**Checks.** The build runs on an Ubuntu runner; a second job on
`windows-latest` runs the binaries: `ffmpeg -buildconf` shows no GPL part,
`ffmpeg -version`, a transcode to Opus in WebM, a decode of each fixture
format, and a file at a path over 260 characters.

**Done when** the binaries pass those checks on `windows-latest` and are
under 20 MB each.

### W3: the page's contract, platform-aware

Branch `feat/desktop-shell-contract`. **S to M.** After W0 (its results
decide Media Session and drops).

**Files.** `src/web/src/lib/desktopApp.js`, `src/web/src/lib/player/nativeAudio.js`,
the components named in *The page's contract*, their tests; the Mac shell's
`MainWindow.swift` (one injected line: `window.cratedigShell` with the Mac's
`offers`).

**Checks.** The web suite passes; the new cases cover both channels and a
browser. In the Mac app nothing changes (the debug bridge's existing checks:
Show in Finder, Go, drops, the player, Now Playing).

**Done when** the checks pass and the page needs no further change for the
Windows shell's first version.

### W4: the shell's core

Branch `feat/windows-shell`. **L.** After W3.

**Goal.** The Windows equivalent of the Mac's Phase 3: the app starts its
server and shows the UI logged in.

**Files.** `windows/Core`, `windows/App`, `windows/Tests`; `bin/build-windows`
(publish the server for `win-x64` with `-p:CratedigDesktop=true`, the shell,
ffmpeg from W2, lay out the app folder); `.github/workflows/windows.yml`
(build and test on pull requests that touch `windows/`, `bin/*-windows` or
the page's contract).

**What it does.** Everything under *The server and the window*: paths and
`desktop.json`, the port, the server child with its job object and API stop,
health and login, restarts, the window and its navigation rules, page
messages, the notification area icon and its menu, single instance, the
keyboard shortcuts, the banner, the debug bridge with the DevTools port.

**Checks.** `windows/Tests` on Ubuntu and Windows. On the test VM: the server
is a child in the job; killing the shell in Task Manager ends the server and
any ffmpeg; Quit stops the server within 10 seconds; killing the server
starts it again; a second launch shows the first window; the UI listens on
`127.0.0.1` only; closing the window ends WebView2's processes within a
minute; a link to another site opens the browser.

**Done when** those checks pass and the app runs a day on the VM with a test
account without a restart.

#### W4, as built

What the slice decided beyond the tables above:

- **Offers**: `sections`, `showInFinder`, `logOut`, `restartServer` and
  `dropFiles` (drops go to Convert, as on the Mac). Show in folder came
  forward from W7, being small. The file pickers, notifications, Settings
  and the drag out stay with W5 to W7, and are not declared until then.
- **Before W5's setup and Settings**: the server starts without an account,
  and the banner says so with a button that selects `desktop.json` in
  Explorer, where the account and shares are set by hand for now. A refused
  password leads there too; "signed in elsewhere" offers Sign In Again.
  Ctrl+comma opens the server's System page, as the page's own menu does
  without the shell's Settings. Log Out forgets the account and restarts the
  server without one. The tray menu has the status line, Open and Quit; About
  and Settings join it with W5.
- **An unreadable `desktop.json`** is left alone and the window says why,
  where the Mac starts over with new settings: while the file is edited by
  hand, starting over would lose the account in it. Fields this version does
  not read (the Mac's conversion rules, rooms, retention) are written back as
  they were.
- **The server's environment** is the plan's list and nothing else of the
  shell's: `SystemRoot`, `TEMP`, `TMP`, `USERPROFILE`, `APPDATA`,
  `LOCALAPPDATA`, and `PATH` as `%SystemRoot%\System32;%SystemRoot%`. W4
  sends the settings the Mac sends from `ServerController` (folders, login,
  account, shares, listening port, speeds and slots, the time zone); the
  ones from Settings' other tabs (`DesktopSettings.environment`) come with
  W5.
- **`APPDATA` and `LOCALAPPDATA` are read from the environment first**, then
  from Windows' known folders, so a test can start the app with folders of
  its own (the known folders do not follow the variables).
- **Single instance** is per session: a `Local\` mutex, and a pipe named
  for the session that only the same user can open.
- **Frames** inside the page that would load anything but the UI or an empty
  page are stopped, and not sent to the browser.
- **The debug bridge** has the Mac's endpoints where this version has what
  they read: `/eval`, `/snapshot`, `/window`, and `/media` (passed to the
  page's `cratedigMedia`, which the page sets only where the shell takes Now
  Playing). `/nowplaying` says the shell has none; `/notify` and `/settings`
  answer 501 until W7 and W5. Windows adds `GET /server` (state, process,
  whether it is in the job) and `POST /quit`. The DevTools Protocol listens on
  the bridge's port plus one, or `CRATEDIG_DEVTOOLS_PORT`.
- **The shell's own log** is `logs\cratedig-shell.log` in the app's folder.
- **CI** (`windows.yml`) builds its own ffmpeg with `bin/build-ffmpeg-windows`
  rather than take another workflow's artifact, builds the app on Ubuntu,
  and runs the smoke run on `windows-latest`. `bin/build-windows` takes
  ffmpeg from `--ffmpeg`, or downloads the latest `ffmpeg-windows` artifact.
- **The smoke run goes through the W4 checks that need no eyes**, on a
  Windows runner, which runs a desktop session: the page logged in with
  `window.cratedigShell.platform === 'windows'`, the server in the job, the
  UI on `127.0.0.1` only, the server started again when killed, WebView2's
  processes gone after the window closes, a second launch showing the first
  window, Quit within ten seconds through the server's own Shut Down, and the
  server ending when the app is killed. The VM keeps what needs a person:
  Task Manager, the notification area, a link opening the browser, and the
  day's run.
- **Size, measured** on the first build: the zip is 144 MB; unpacked, 347 MB,
  of which the app is 182 MB (one file: WPF, WinForms, WebView2's library and
  the Windows SDK's projection, with their runtime) and the server 141 MB.
  More than risk 7 guessed; compressing the app's single file is a choice
  for W8.

### W5: setup and Settings

Branch `feat/windows-settings`. **L.** After W4; beside W6 and W7.

**Files.** `windows/App` (the setup's screens, Settings' tabs, the folder
pickers), `windows/Core` (the Windows folder rules, Nicotine+'s path on
Windows, the environment for every Settings choice) and their tests.

**Checks.** The folder rules, tested in `Core` with Windows paths (drive
roots, UNC paths, `AppData`, a OneDrive folder, case differences, links). On
the VM: the setup with a test account, a refused password, a new account; a
share chosen, refused, asked about; downloads moved; every tab applied and
the server restarted with it; Appearance in all three.

**Done when** a friend could get from the first launch to a search without
reading anything else.

### W6: connectivity and the firewall

Branch `feat/windows-network`. **M.** After W4; beside W5 and W7.

**Files.** `windows/App` (port mapping with Mono.Nat, the firewall reading and
its fix), `windows/Core` (the statuses and their wording, shared with the
Mac's text where the words are the same).

**Checks.** On the VM: the firewall prompt appears once, named "cratedig
server"; Cancel leaves block rules, which Settings finds and the fix removes
after UAC; the router status reaches "did not answer" (a VM behind its host's
network address translation cannot reach a home router). On a friend's PC:
"open", as the Mac's Phase 5 still waits for.

**Done when** Settings' Network tells the truth on the VM, and the router
statuses are tested in `Core` from recorded answers.

### W7: desktop integration

Branch `feat/windows-integration`. **M.** After W4; beside W5 and W6.

**Files.** `windows/App`: toasts and the AppUserModelID, the taskbar number,
flashing, the power request, Show in folder, the drag out (if W0 found it
works), drops and the Convert pickers, media keys (as W0 decided).

**Checks.** On the VM, with the window closed and with it in the background:
a finished download, a private message and a sign-out each notify, and a
click opens the right page; the taskbar shows the unread count;
`powercfg /requests` lists cratedig only while a file moves; Show in folder
selects the file, and the folder when it has gone; a dropped folder of audio
reaches Convert; the media keys and the overlay control the track.

**Done when** those checks pass.

### W8: packaging, updates and releases

Branch `feat/windows-release`. **M.** After W4; finished after W5 to W7.

**Files.** `bin/publish-windows`, `bin/release-windows` (Velopack's `vpk
pack`, the notices, `THIRD-PARTY.txt`), `windows/App` (the update dialog),
`.github/workflows/windows.yml` (a release job on `desktop-v*` tags) and the
Mac's release so both platforms land on one release (open question 2).

**Checks.** A draft release from a `desktop-v*-test` tag carries the Mac's
files and the Windows ones; on the VM: `Setup.exe` downloaded through a
browser shows SmartScreen once, installs without UAC, starts the app; a
second draft is offered as an update, installs and restarts, keeps the
settings, the database and the firewall rule; uninstalling removes the app
and keeps `%APPDATA%\cratedig`.

**Done when** a draft release installs and updates on the VM as described.

### W9: daily use

**—.** As the Mac's Phase 7: a friend's PC, a real share, downloads at full
speed, the thread pool and GC settings measured again, a router that opens
the port, Smart App Control and Defender's reaction to an unsigned build.

## Order and parallelism

```
0. W0 (spike)                                  first; answers questions 4 and 5
1. W1  ║  W2  ║  W3                            any order; W3 after W0
2. W4                                          after W3
3. W5  ║  W6  ║  W7                            in parallel, after W4
4. W8                                          started with W4, finished last
5. W9                                          a friend's PC
```

- Disjoint paths: W1 owns `src/slskd/**` and its tests; W2
  `bin/build-ffmpeg-windows`; W3 `src/web/**` and one line of
  `MainWindow.swift`; W4 to W8 `windows/**`, `bin/*-windows` and
  `windows.yml`. W5, W6 and W7 share `windows/App` and `windows/Core`, so
  each keeps to its own files there and one rebase is expected.
- One shared file with the Mac: its release script and workflow, in W8 only.

## Testing on Windows

**Without Windows**: `windows/Tests` (the logic), the web suite (the page's
contract), and the server's suite run on Ubuntu, on a Mac and on
`windows-latest`. `windows.yml` also builds the app on every relevant pull
request, and, to try in W4, starts it on the runner with the debug port and
checks over the DevTools Protocol that the page loads logged in.

**On the test VM** (a Windows 11 x64 virtual machine the owner starts when a
slice needs it and stops afterwards):

1. **A build goes in** from CI (the workflow's artifact) or a cross build
   made on a Mac, copied into the VM's shared folder or over SSH.
2. **Scripted checks over SSH**: install silently (`Setup.exe --silent`),
   read the logs, check the processes and the job, uninstall. SSH lands in
   PowerShell.
3. **The app must run in the signed-in desktop session.** A program started
   from an SSH session runs in a session of its own, out of sight, with no
   desktop to draw on. So the app is started there by a scheduled task set to
   run in the signed-in session, or by hand over remote desktop.
4. **An agent drives it** through the app's debug bridge and WebView2's
   DevTools port, both on the VM's loopback and forwarded over SSH: script in
   the page, pictures of elements, media commands, the window's state.
5. **Hands-on over remote desktop**, for what needs eyes and ears: the
   firewall prompt, SmartScreen, toasts, the notification area, drag and
   drop, sound (through remote desktop's audio).
6. **Its limits**: no GPU (WebView2 draws in software, so CPU figures run
   high), sound only through remote desktop, and no home router behind it,
   so port mapping is tested on a friend's PC. A file copied over SSH has no
   mark of the web: SmartScreen is tested with a download through the VM's
   browser.

The VM is stopped when a test session ends.

## Risks

1. **The drag out may not work** from WebView2's window (W0). Fallback: Show
   in folder only.
2. **Media keys** may need the shell's own controls if WebView2 keeps the
   Media Session to itself (W0).
3. **SmartScreen, Smart App Control and Defender** treat an unsigned app
   from an unknown publisher with suspicion; Smart App Control has no
   override. Signing would answer all three (open question 3).
4. **The firewall prompt** is a step a friend can get wrong, and a wrong
   answer blocks quietly. Mitigated by the setup's warning and Settings'
   check and fix.
5. **OneDrive folders** may share nothing (reparse points), or, if the scan
   reads them, download the whole library from the cloud. Measured before
   W5's folder rules are final.
6. **Names Windows refuses** may lose track of a download (W1 measures).
7. **Two runtimes** (shell and server, both self-contained) make the app
   large: 347 MB unpacked and a 144 MB zip, measured in W4. Velopack's delta
   updates keep updates small.
8. **Mono.Nat is not actively released** (last in 2022). Small enough to
   carry; the built-in UPnP interface is the fallback.
9. **The update feed has no signature of its own** (see *Installer and
   updates*).
10. **WebView2 runtime updates** come with Windows and Edge, not with the
    app: a page bug can appear without a release. The page is tested against
    Chromium in CI already.

## Open questions

Ranked by how much they change the plan; each with a recommendation.

1. **When to start.** The Mac plan says after the Mac app has reached a
   friend. *Recommendation:* W0 to W3 now (small, and W1 and W3 improve the
   Mac app's code too); the shell (W4 on) after the Mac's first release.
2. **One release for both platforms, with one version number?**
   *Recommendation:* yes. One `desktop-v*` tag, one GitHub Release with the
   `.dmg`, `appcast.xml` and Velopack's files, built by two jobs and
   published when both are done. Separate releases would let a Windows
   release become the *latest* and break the Mac's update feed.
3. **Signing.** Unsigned with "Run anyway", or apply to the SignPath
   Foundation? *Recommendation:* unsigned for the first friends; apply once
   the tempo helper's source question is settled, since the Foundation signs
   only builds with no closed components, and before handing the app to
   anyone who is not a friend.
4. **A native player on Windows?** *Answered by W0: no.* The page's player,
   meter and media keys work in WebView2. *Recommendation was:* no, the page's own
   player, unless W0 finds the meter, the tempo or the media keys broken in
   WebView2.
5. **The page's menu as the title bar?** *Recommendation:* not in the first
   version; an ordinary title bar that follows the appearance. Revisit after
   W9 with WebView2's `app-region` support.
6. **Where data lives.** *Recommendation:* `%APPDATA%\cratedig` for
   everything the app and server keep, WebView2's data under
   `%LOCALAPPDATA%\cratedig`. The alternative, partial downloads and the
   player cache in `%LOCALAPPDATA%` (Windows' advice for large,
   machine-specific data), matters only on PCs with roaming profiles, which
   friends' PCs are not.
7. **Oldest Windows.** *Recommendation:* Windows 10 22H2 and Windows 11, x64.
   Windows 10 is past its end of support, but many friends' PCs still run
   it, and nothing in the plan needs Windows 11.
8. **The Windows names option**: set by the Windows shell, or applied by the
   server whenever it runs on Windows? *Recommendation:* an option, off by
   default, which the shell turns on, as the agnostic rules ask.
9. **The tempo helper on Windows.** *Recommendation:* the same rule as the
   Mac: built and tested in CI (`x86_64-pc-windows-msvc` exists), left out of
   releases until its source can be offered.

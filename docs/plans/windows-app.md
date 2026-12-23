# Plan: cratedig as a Windows app

Status: started 2026-12-06 (open question 1 settled, then overtaken by choice). Done:
W0 (measured, below) and W1 to W7, all in `main` (W5 to W7 merged together
with W4 in pull request 286; each slice's *as built* below), and W8
(packaging, updates and releases), done 2026-12-13 as phases L4 to L7. Not
started: W9 (daily use). From 2026-12-11 the
work goes on from a Linux build host and a Windows VM, without the owner's
Mac or GitHub's runners in the loop: *Working from a Linux build host*, whose
phases L1 to L7 take in W8. Slug `windows-app`. Base branch: `main`.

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
4. **Nothing paid, nothing hosted but on GitHub**, and updates that ask before
   they install. Releases are built where the owner works and only hosted on
   GitHub, as the Mac's are since 0.1.0: the Windows app's on a Linux build
   host (*Working from a Linux build host*). First planned as built by GitHub
   Actions; changed on 2026-12-11. A signed release through the SignPath
   Foundation would move the build back to GitHub (open question 3; the
   Foundation refused the project on 2026-12-15 as not yet widely known).
5. **The tempo helper goes into releases on the Mac's rule**: only while its
   complete source is offered through rbx-sdk's public repository at the
   pinned tag, checked before a release is published (`docs/tempo-helper.md`).
   The Mac's releases carry it from 0.1.0.
6. **No Windows release before the Mac app has reached a friend** (its
   Phases 6 and 7). The building went earlier by choice: W0 to W7 were built
   and merged before the Mac's first release (by 2026-12-07). What still
   waits is W8, the releases. See open question 1.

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
| Closing the window destroys the web view; the server keeps running | Carried over: the WebView2 control is disposed; WebView2's browser process ends shortly after the last view goes | To measure as the Mac's Phase 0 did: memory with the window open and closed. With "Keep running in the notification area when the window is closed" turned off in Settings' General (`keepRunning` in `desktop.json`, on when missing), closing the window quits the app as Quit does, on both. |
| Only the UI opens in the window; other sites go to the browser; `data:`, `blob:`, `file:` not opened | Carried over: `NavigationStarting` and `NewWindowRequested` cancel anything not at the server's scheme, host and port; `http`, `https` and `mailto` go to the default handler through `ShellExecute` | Since 2026-12-10, on both: the server's own `/api/` addresses (a cover from another user's file, say) are never the window's page nor a new window, only a frame's, as the archive download's hidden frame (`Navigation.IsApi`, `PageAddress.isAPI`); the server marks its API responses `nosniff` and, unless they are attachments, `Content-Security-Policy: sandbox` |
| Page messages listened to from the main frame and the server's origin only | Carried over: `CoreWebView2.WebMessageReceived` fires for the top-level document only (frames have their own event, never subscribed); `e.Source` checked against the server's origin | |
| Alerts, confirms and the page's own file input | Carried over: WebView2 shows its own dialogs; `ScriptDialogOpening` replaces them with the shell's if they look out of place | |
| Web content process crash: reload | Carried over: `ProcessFailed`, reload | |
| Menu bar item (Open, Settings, Quit, status lines) | Windows equivalent: a notification area icon (`System.Windows.Forms.NotifyIcon`) with the same menu and the two status lines; left click opens the window | Windows 11 puts new icons in the overflow. The first time the window is closed, a notification says once that cratedig keeps running there (not when closing the window quits: see the row on closing the window). |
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
| Appearance: Same as Mac, Light, Dark | Carried over as Same as Windows, Light, Dark: `CoreWebView2Profile.PreferredColorScheme` for the page, WPF's Fluent theme (`ThemeMode`, .NET 9 and later) for the shell's windows, the title bar as above | The page follows it as the system's, as on the Mac. `ThemeMode` is still marked experimental in .NET 10 (`WPF0001`), and WPF darkens the title bar itself only on Windows 11: see *Implementation notes for W5 to W7*. |
| Folder pickers (`NSOpenPanel`) | Windows equivalent: WPF's `OpenFolderDialog` (.NET 8 and later; `Multiselect` for several folders at once) and `OpenFileDialog` | Windows' dialog cannot offer files and folders in one picker: Convert Files offers files, and a second item offers a folder. |
| Folder rules for sharing (`SharedFolders.swift`) | Windows equivalent, new rules: refused are a drive's root on the system drive, `Windows`, `Program Files`, `Program Files (x86)`, `ProgramData`, `Users`, the user's own folder, anything in `AppData`, hidden or system folders, cratedig's own folders, the downloads folder, and a folder inside or around one already shared. Asked first: Documents, Desktop, Downloads, Pictures, Videos, a OneDrive folder, a whole other drive | Paths compared case-insensitively, after resolving links. |
| Downloads folder rules (`checkDownloads`) | Same, with the Windows list | |
| Share aliases (`serverValue`) | Carried over | Same format. |
| Nicotine+ import (`NicotineImport.swift`) | Carried over: Nicotine+'s config is `%APPDATA%\nicotine\config\config` (a file `config`, no extension, in a folder `config`; confirmed in Nicotine+ 3.3.11's `pynicotine/config.py`, lines 58 and 75 to 82), same format and parser | Its shared folders are Windows paths, with each backslash doubled in the file. The parser's test for "this string is a path" changes from a leading slash to a drive or UNC path. |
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
| Show in Finder (`ShowInFinder.swift`) | Windows equivalent: "Show in folder", through `SHOpenFolderAndSelectItems` (the file selected in Explorer), or the folder, selected in its own parent, when the file has gone | Only shown, never opened: never `ShellExecute` on the path. "Show in folder" is the words Windows' own browsers use. Since 2026-12-10 a path on another computer's share (`\\server\share`) is refused before anything on disk is asked, unless it is inside the downloads folder (which may itself be on a share), and a device path (`\\?\`, `\\.\`) always: looking at a share signs in to that computer with the user's account (`WindowsPath.MayTouch`). |
| Dragging a download out (`FileDrag.swift`) | Windows equivalent, measured working in W0: on the page's `dragFile` message, with the left button still down (`GetAsyncKeyState`), WPF's `DragDrop.DoDragDrop` with a `DataObject` holding the file (`DataFormats.FileDrop`), copy only | Same rule: an existing file inside the downloads folder, links resolved. Since 2026-12-10 the path must read as inside the folder before anything on disk is asked about it, and a link on the way that leads to a share outside the folder is not followed. The shell keeps its own drag from reaching the page's drop target (`AllowExternalDrop` off for the length of the drag) and refuses its own file back as a drop: see *Implementation notes for W5 to W7*. |
| Files dropped on the window to convert | Windows equivalent: the page takes the drop itself and hands the files to the shell with `chrome.webview.postMessageWithAdditionalObjects`; the shell reads each `CoreWebView2File.Path` | The page still never sees a path. The page also drives its own drop target from `dragenter` and `dragleave`, where on the Mac the shell tells it (`cratedigFilesOver`). The shell checks every path as the Mac's `droppedFiles` does. |
| Choose files to convert, choose a folder for copies | Carried over with the dialogs above | Same answers to the page (`cratedigConvertFiles`, `cratedigFolderChosen`). |
| Notifications (`Notifications.swift`): downloads finished, messages, signed out, conversions ended | Windows equivalent: toast notifications through the WinRT API in the Windows SDK projection (`Windows.UI.Notifications.ToastNotificationManager`), no package | An unpackaged app needs an AppUserModelID, one value in four places: the process (`SetCurrentProcessExplicitAppUserModelID`; Velopack's startup also sets it), the Start menu shortcut (Velopack writes it, `vpk pack --aumid`), `HKCU\Software\Classes\AppUserModelId\<id>` with a name and icon, and `CreateToastNotifier(id)`. A click is heard in the process (`ToastNotification.Activated`); whether that also holds for a toast clicked later in the notification centre is to measure, with protocol activation as the fix. The shell clears its toasts on Quit. Settings' General opens Windows' notification settings (`ms-settings:notifications`). |
| Dock badge (`DockBadge.swift`) | Windows equivalent: a number over the taskbar button (WPF's `TaskbarItemInfo.Overlay`), and in the notification area icon's tooltip | Only while the window exists; the tooltip always. |
| Dock bounce on a refusal | Windows equivalent: `FlashWindowEx` on the taskbar button, or the notification area icon's balloon when the window is closed | |
| Keeping the computer awake (`KeepAwake.swift`) | Windows equivalent: a power request (`PowerCreateRequest`, `PowerSetRequest` with `PowerRequestSystemRequired`), reason "Transferring files", cleared when nothing moves | Chosen over `SetThreadExecutionState`, which is tied to one thread and carries no reason. Shown in `powercfg /requests` (from an administrator's prompt). The display still sleeps; closing a laptop's lid still sleeps it. |
| Now Playing and the media keys (`NowPlaying.swift`) | Decided by W0: WebView2 routes the media keys to the page's Media Session, so the page keeps it and the shell has no code for it. The shell does not offer `nowPlaying` | One entry in the overlay, not two. Had W0 found otherwise, the shell would have used `SystemMediaTransportControls` for its window, fed by `reportNowPlaying`. |
| The native player (`NativeAudio.swift`) | Left out, unless W0 argues for it (open question 4) | On the Mac it exists for two WebKit faults: a second, dead Now Playing row, and a gap at every rate change. Chromium has no rate-change gap, and the page's browser path (its own `<audio>`, Signalsmith for tempo, the Web Audio meter) is what Chrome and Edge users already run. The shell does not offer `audio`, so the page uses that path. |
| Router port mapping (`PortMapper.swift`) | Windows equivalent: Windows' own UPnP service (`HNetCfg.NATUPnP`) and NAT-PMP spoken by the app from a socket connected to the router only (no PCP); Mono.Nat was planned and dropped in W6, see *W6, as built* | Same statuses and wording: open, not supported, switched off, double NAT, no answer, through a VPN. UPnP mappings through Windows' service are permanent and added again every half hour; NAT-PMP maps for an hour and renews every half hour; the shell sets its own time limit on every call; removed on Quit. Double NAT from the external address it reports (private or `100.64.0.0/10`); VPN from the interface the default route uses (`NetworkInterfaceType.Ppp`, `Tunnel`, or a known VPN adapter description). |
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
| `player.originals` adds `aiff`, `aif`, `m4a` | Chromium does not play AIFF (it says so, and the file is transcoded). It says it plays `audio/mp4`, but not ALAC, so an ALAC `.m4a` fails to load first and is then transcoded | The shell sets `SLSKD_PLAYER_ORIGINALS` to `flac,wav,mp3,ogg,opus` (`ServerEnvironment.PlayerOriginals`), from W0's measurements. No server change. |
| The transcode codec | The page asks for AAC only on WebKit (`audioGraph.js`); everywhere else the server's default, Opus in WebM, which needs ffmpeg's `libopus` encoder and `webm` muxer | The Windows ffmpeg build adds both (W2). The Mac's build has neither. |
| `player.analysis.builtin.write_bpm` | Needs the tempo helper; without it, nothing happens | Keep. |
| Paths | The preset sets none; the shell passes every folder | See *Where things live*. |
| Everything else (`web.*`, `searches.search_again`, `soulseek.distributed_network.disable_children`, `shares.*`, `player.analysis.source`, `transfers.compare.source`, `transfers.conversion.*`, `transfers.send.enabled`, `metrics.runtime_stats`, the GC and thread pool settings) | Platform-neutral | Keep. Thread pool spinning and GC to be measured again on Windows in W9, as the Mac's Phase 0 did. |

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
  reparse points, so a Music folder kept by OneDrive may share nothing. Or, if
  Windows hides that attribute from ordinary processes (Microsoft's pages
  say both), the scan reads every file's tags and so downloads the files kept
  only in the cloud. To measure on the VM with a OneDrive folder
  (*Implementation notes for W5 to W7*, *To measure*, step 2); at least,
  Settings says so when a chosen folder is OneDrive's.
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
`cratedigNotified`, `cratedigHeader`, `cratedigLogin`).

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
   | `login` | yes | yes | The page's login given again, and no login form (item 6) |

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
6. **The page's login, given again** (`login`, both shells). The shell logs
   the page in before it loads, with a username and password the user was
   never told, so the server's login form is no use in the app: where the
   shell takes `login`, the page never shows it. The token the page was
   given can stop being accepted while the page is open: it lasts seven days
   (`web.authentication.jwt.ttl`), and the computer's clock can be set
   forward past that. Then:
   - **The page asks.** A request the server answers with 401 (`lib/api.js`),
     the session check, or the hubs giving up: the page sends
     `{ action: 'login' }` (`lib/appLogin.js`) and waits up to 20 seconds.
     Requests refused at the same time share the one question. The shell
     answers with `window.cratedigLogin(token)`, or
     `window.cratedigLogin(null)` where it has no login to give. The page
     keeps the token in `sessionStorage`, sends the refused request again,
     once, and starts the hubs again if they had closed. It does not load
     again, so a track that is playing keeps playing.
   - **The shell answers** only its own page (the source checks every
     message passes). It logs in to the server again, hands the page the
     token, and replaces its document-start script, so that loading the page
     again starts with the new token: `RemoveScriptToExecuteOnDocumentCreated`
     with the id kept from adding it on Windows; on the Mac every user script
     is put again, as WebKit takes them away only all at once.
   - **A page that keeps asking** is not helped by another token. On the
     third request within a minute the shell shows the page afresh instead,
     as when the window is opened (`PageLoginGuard`, in `Core` and in
     `PageLogin.swift`). If the server refuses the shell's own login, the
     window says so in place of the page.
   - **Where the page has no login at all** it shows its loader with
     "Connecting…" (`AppLogin.jsx`) and asks, again every half minute. If
     the server has stopped, the shell's own message replaces the page, as it
     always has.
   - **A clock set back** needs none of this. A token is valid from the
     moment it is issued, so the server checks only its expiry, not the time
     it starts to be valid (`JwtValidation` in the server): a token issued
     while the clock ran hours fast is still accepted once the clock is
     corrected.
   - **In a browser**, and in a shell that does not take `login` (an older
     app), nothing changes: the form, and a reload on a 401.

Tests: `desktopApp.test.js` covers the Mac channel, an older Mac shell, the
WebView2 channel and a browser; `ConvertFiles.test.jsx` the drop on Windows
and its words; `Tempo.test.jsx` the Media Session in the Windows app;
`appLogin.test.js`, `api.test.js` and `AppLogin.test.jsx` the login given
again, `PageTests.cs` the shell's side of it, and `JwtValidationTests.cs` the
server's check.

### The shell's clock

Windows sets its clock while the app runs: a PC that starts with the wrong
time corrects it minutes later, by hours either way. What the shell
schedules therefore runs on the time that has passed (`SteadyClock` in
`Core`, from `Environment.TickCount64`, which counts time asleep), not on
the clock: the router port's retries and renewals (`PortMapper`), the
server's restart count and its two minutes to answer (`ServerController`),
how often a notification may repeat (`Notifier`), the firewall's question
still being open, the setup's waits, and the drag guard. With the clock, a
correction of eight hours back held the router port's retries for eight
hours. The log's timestamps stay the clock's. The Mac's router port has no
schedule of its own (macOS renews the mapping, and the one wait uses
dispatch time, which the clock does not move).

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
  the program, which win over allow rules (Microsoft's *Windows Firewall
  rules* page says so). Windows then does not ask again until those rules
  are deleted.
- **The rule names the program by path.** Velopack's `current\` folder keeps
  its path across updates, so one answer lasts.
- The web UI listens on `127.0.0.1` only and causes no prompt (expected;
  checked on the VM in W6).
- **Nothing can add the rule at install time**: Velopack's installer and its
  hooks are not elevated and show no window.

**Measured on the test VM (2026-12-06, Windows 11, W4's build, a network
whose profile is Private):**

- The prompt names the server program, `cratedig\server\slskd.exe`, as
  "cratedig server", and shows **Publisher: JP Dillingham**: the server
  assembly's Company field, inherited from upstream. A cratedig build should
  name cratedig there (to decide with W8's packaging). Done since:
  `bin/build-windows` sets the Company to cratedig, and the installed app's
  prompt shows **Publisher: cratedig** (*L4, as built*).
- The dialog asks to "allow public and private networks", yet whichever
  button is pressed, Windows creates **two inbound rules** for the program
  (TCP and UDP), named "cratedig server", **for the current profile only**
  (`Profiles=2`, Private).
- **Cancel** makes them Block rules (`Action=0`); **Allow** makes them Allow
  rules (`Action=1`). With the rules deleted, the next start of the server
  asks again.
- `HNetCfg.FwPolicy2` lists them by `ApplicationName`, the full path
  (read from an administrator session; an ordinary user's read is still to
  measure).
- The web UI on `127.0.0.1` caused no prompt.

So: setup's sharing screen says, before the server first starts with an
account, that Windows will ask and that Allow is the answer. Settings'
Network reads the rules for the server's path (`INetFwPolicy2`, through its
COM interface; reading needs no rights) and says, in plain words, whether
others can connect. Where a block rule or no allow rule is found, a button
starts the shell itself elevated, after one UAC prompt, with a single
argument; that copy removes the program's inbound rules and adds an inbound
allow rule for it, with `netsh`, and exits. Which profiles the rule covers
(private only, or what Windows' own Allow button would have covered) is
decided once W6 has measured the prompt; Settings says when the current
network is marked public. The exact calls are under *Implementation notes
for W5 to W7*.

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
  included the tempo helper while its source was private; rbx-sdk's
  repository is now public. Its open-source
  programme also checks that every job leading to the signing request ran on
  GitHub-hosted runners ([SignPath's GitHub
  connector](https://docs.signpath.io/trusted-build-systems/github),
  `require_github_hosted`), so a signed release cannot be built on the Linux
  build host. A project applies at <https://signpath.org/apply>. Open
  question 3.
- **Signing from Linux is possible** if a certificate is ever had:
  [osslsigncode](https://github.com/mtrojnar/osslsigncode) (GPL-3.0; Debian
  and Ubuntu package it, 2.16) signs and timestamps PE files and MSI, with the
  key in a file or behind PKCS#11. Certificate authorities now issue
  code-signing keys only on hardware tokens or in cloud key stores, which
  PKCS#11 reaches. Velopack signs each file it packs
  through `--signTemplate` (`{{file}}` substituted; osslsigncode writes to a
  second file, so a small wrapper renames it back); its `--signParams` needs
  Windows' `signtool.exe` ([cross
  compiling](https://docs.velopack.io/packaging/cross-compiling)). Any
  certificate, and Azure's signing service, cost money every year or month:
  the owner's call.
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
  releases), checked daily and from "Check for Updates…" in the notification
  area's menu (*L5, as built*). The shell asks with its own dialog: Install
  and Restart, Later, Skip This Version (kept in `desktop.json`). Installing stops the server first (Quit's path), then
  `ApplyUpdatesAndRestart`. Velopack replaces `current\`, so nothing may be
  running from it: the job object sees to the server and ffmpeg.
- **Releases:** one tag, one GitHub Release for both platforms (open question
  2). The Mac's feed is the *latest* release's `appcast.xml`, so a
  Windows-only release would break the Mac's updates if it became the latest.
  The two halves are built on two machines, so the release is put together as
  a draft and published once both are in (*Releasing*, under *Working from a
  Linux build host*).
- **How the app finds an update** (Velopack's `GithubSource`, read in its
  source, `src/lib-csharp/Sources/GithubSource.cs` and `GitBase.cs`): it asks
  GitHub's API for the newest 10 releases (one page), drops pre-releases
  unless asked for them, and reads the feed file of the channel (`win`, so
  `releases.win.json`) from every release that has one, merging them.
  Releases without it, the Mac-only ones included, are skipped. Drafts are
  not listed to an app without a token, so a draft cannot be tried as an
  update: updates are tried from a feed of the build host's own (*The VM
  loop*). Without a token the files come from their public download address,
  and GitHub's limit of 60 API requests an hour per address applies.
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
repos. From the Linux build host, `win-arm64` publishes as `win-x64` does,
but Ubuntu's `mingw-w64` has no ARM64 compiler, so ffmpeg would need an
LLVM-based mingw toolchain, and the VM is x64 only. Revisit when a friend has
an ARM PC.

## Working from a Linux build host

Planned 2026-12-11. L1 to L6 done 2026-12-12, L7 on 2026-12-13 (*L1, as
built* to *L7, as built*, under *Phases*). The Windows app is built, tested, packed and
released from a Linux build host (x64, Ubuntu or Debian), with a Windows 11
x64 VM started on demand for whatever has to run on Windows. The owner's Mac
is not needed, and GitHub's runners are not in the loop: GitHub hosts the
repo and the releases, and `windows.yml`, `ffmpeg-windows.yml` and `ci.yml`
stay as checks on pull requests (free for a public repo), never as the way a
release is made.

What the VM is and how to reach it is the owner's setup, not the repo's. The
repo's scripts need only one fact about it: **a Windows machine reachable
over SSH**, named by `CRATEDIG_WINDOWS_SSH` (an SSH host as `ssh` takes it,
landing in PowerShell, with a desktop session signed in), set where the
scripts run.

### What runs where

| Step | Where | Tool | Why |
|---|---|---|---|
| The web UI | Linux | `bin/build` (Node 22) | Platform-neutral; CI builds it this way already |
| The server for `win-x64` | Linux | `dotnet publish --runtime win-x64`, self-contained, single file, ReadyToRun (`bin/build-windows`) | .NET cross-publishes console and ASP.NET apps; `windows.yml`'s build job does exactly this on Ubuntu |
| The shell (`windows/App`) | Linux | `dotnet publish` with `EnableWindowsTargeting` (set in `cratedig.csproj`) | The SDK fetches Windows' targeting and runtime packs only when that property opts in ([NETSDK1100](https://learn.microsoft.com/en-us/dotnet/core/tools/sdk-errors/netsdk1100)). The shell's WPF is written in C# with no XAML, so no markup step depends on Windows; `windows.yml` builds it on Ubuntu |
| `windows/Core`'s tests, the server's and the web UI's suites | Linux | `dotnet test windows/Tests`, `bin/test` | No Windows API in them |
| The server's suite on Windows | GitHub (`ci.yml`, `server-windows`), on pull requests | `dotnet test tests/slskd.Tests.Unit` | Needs a .NET SDK on Windows. Not in the loop; run in the VM only to look at a failure |
| ffmpeg and ffprobe | Linux | `bin/build-ffmpeg-windows` (mingw-w64) | Already Linux-only by design |
| Running ffmpeg, ffprobe and the helper | VM | `ffmpeg -version`, `-buildconf`, `rbx-analyze.exe --version` over SSH | Linux cannot run a Windows program without Wine, which is not taken (*Third-party pieces*) |
| The tempo helper, `x86_64-pc-windows-msvc` | Taken as rbx-sdk's own build for the pinned tag, checked against its `.sha256` on Linux and run in the VM | `bin/build-rbx-analyze --prebuilt` | See *The tempo helper from Linux* |
| The installer and update packages | Linux | `vpk [win] pack` | Velopack: "it is possible to create Windows packages on any OS" ([cross compiling](https://docs.velopack.io/packaging/cross-compiling)). To prove in L4 (risk 11) |
| Signing | None at first; Linux, with osslsigncode, if ever | See *Signing* | |
| The app's smoke run, hands-on checks, installing, updating, SmartScreen | VM | SSH, a scheduled task in the signed-in session, the debug bridge, remote desktop | See *The VM loop* |
| The release | Linux | `bin/release-windows`, then `gh release upload` | GitHub hosts the files; see *Releasing* |

The repo's scripts stay Bash, as now. `bin/build-windows` keeps working in
Git Bash on Windows and on a Mac; nothing here takes that away.

### The build host

The host needs Docker, `git`, and `gh` (signed in as the owner, for releases
only); nothing else is installed on it. Every build step runs in the build
image, `windows/Build/Dockerfile`, through `bin/container-windows <command>`:
the .NET 10 SDK image the server's `Dockerfile` builds with
(`mcr.microsoft.com/dotnet/sdk:10.0-noble`, Ubuntu 24.04 as the runner),
Node.js 22 copied from the official `node:22-bookworm-slim` image, and from
Ubuntu's archive what `windows.yml` installs for ffmpeg (`mingw-w64`, `make`,
`pkg-config`, `xz-utils`, `curl`), `gcc` (ffmpeg builds a few tools for the
machine it builds on; the runner has it already), `zip`, and `zstd`, which
`vpk` runs on Linux to make delta packages (added in L5, approved by the
owner on 2026-12-12). The checkout is
mounted at its own path and the command runs as the calling user; NuGet's
and npm's caches stay in a volume between runs. The image has no `gh` and no
SSH: fetching from GitHub, releasing and reaching the VM stay on the host.
Chosen over installing the tools on the host on 2026-12-12: the host keeps
no SDK or cross compiler to update, the SDK is Microsoft's own build (as
`setup-dotnet` gives the runner) rather than the distribution's source build,
and any Linux machine with Docker builds the same way.

`vpk` is pinned in the repo's tool manifest (`.config/dotnet-tools.json`,
`dotnet tool restore`) at the same version as the app's `Velopack` package
(*Third-party pieces*), and runs in the image too. Rust is not needed (*The
tempo helper from Linux*). The VM shares the host's memory and processors,
so a build runs before the VM starts, and the VM is stopped when a test ends.

### The tempo helper from Linux

`bin/build-rbx-analyze` lays a helper out only where it runs, to check its
version line, and `bin/build-windows` takes rbx-sdk's notices from a folder
laid out for another target. On a Linux host neither holds for the Windows
helper. The plan:

1. **The binary** is rbx-sdk's own build for the pinned tag (its `helper.yml`
   builds `x86_64-pc-windows-msvc` with the C runtime linked in), as the
   Mac's release step 2 already allows. `--prebuilt` checks the name and the
   `.sha256` on Linux, as it does now.
2. **The notices** (`COPYRIGHT`, `LICENSE`, `Cargo.lock`) come from an rbx-sdk
   checkout at the tag, as for every target; that needs no Windows.
3. **The version line** is checked where the helper runs: a new
   `--run-on-ssh HOST` (or `CRATEDIG_WINDOWS_SSH`) copies the `.exe` to the
   Windows machine, runs `--version` there, and checks the line as today.
   Without a Windows machine the folder is refused, as now.

Not taken, kept as candidates:

- **Building it in the VM** (rustup and Visual Studio's Build Tools installed
  there, `bin/build-rbx-analyze` in Git Bash, as the script already supports).
  Works with no change to the scripts, but makes the VM a build machine with a
  checkout to keep current. The fallback if rbx-sdk's own build is not
  available for a tag.
- **Cross-building on Linux with
  [cargo-xwin](https://github.com/rust-cross/cargo-xwin)** (MIT; clang-cl and
  lld with Microsoft's C runtime and Windows SDK, which it downloads; using it
  means accepting Microsoft's licence for them). rbx-sdk's
  `scripts/build-helper.sh` runs plain `cargo`, so this needs a change in
  rbx-sdk; the helper links LAME's C code, so its build goes through clang-cl;
  and the result is a different file from rbx-sdk's own, still to be run in
  the VM. Worth it only if rbx-sdk itself adopts it.

### The VM loop

One script, `bin/try-windows` (new, Linux or a Mac), does what a person did
by hand in W4 to W7:

1. **Copies the build in** over SSH (`scp` to `CRATEDIG_WINDOWS_SSH`), into a
   test folder of its own, with its own `APPDATA`, `LOCALAPPDATA` and
   downloads folder, as the smoke run does. A VM's shared folder works the
   same; SSH needs nothing beyond the one variable.
2. **Starts the app in the signed-in session**: a program started from SSH
   runs out of sight with no desktop (*Testing on Windows*). A scheduled task
   registered for the signed-in user with an interactive logon
   (`Register-ScheduledTask` with `-LogonType Interactive`), started at once
   and removed afterwards, with `CRATEDIG_DEBUG_PORT` set.
3. **Runs the smoke run there.** The checks once written as steps in
   `windows.yml` are in one PowerShell script, `windows/Smoke/smoke.ps1`,
   which `windows.yml` and `bin/try-windows` both run, so the runner and the
   VM check the same things. `smoke.mjs` stays, and needs Node.js 22 on the
   Windows machine (the VM has it from its own setup).
4. **Brings the logs back** (the shell's and the server's, never
   `desktop.json`) and **removes what it started**: the task, the app, the
   test folder.
5. **Then the hands-on part**, over remote desktop, as before: the firewall
   prompt, toasts, the notification area, drag and drop, sound.

The same script installs and updates, for L4 and L5:

- `--setup FILE` copies `Setup.exe` in, marks it as downloaded from the
  internet (an NTFS stream `Zone.Identifier` with `ZoneId=3`, which is what a
  browser writes), and leaves the double-click to a person, as SmartScreen
  shows its dialog on the desktop. Whether SmartScreen treats the hand-made
  mark as it treats a real download is checked once, against a download in
  the VM's browser.
- `--silent` installs with `Setup.exe --silent` for scripted runs, and
  uninstalls through Velopack's `Update.exe`.
- **Updates without GitHub**: the app takes `CRATEDIG_UPDATE_FEED` (new, a
  testing variable like `CRATEDIG_DEBUG_PORT`): a folder or an `http` address
  holding a `releases.win.json` and its packages, read with Velopack's
  `SimpleFileSource` or `SimpleWebSource` in place of `GithubSource`. The
  script copies two packed versions into the VM's test folder; the first is
  installed, the second is offered. GitHub drafts cannot serve this (*How the
  app finds an update*, under *Installer and updates*).

### Releasing

`bin/release-windows <version> [--publish]`, run on the build host, in the
Mac's pattern (`docs/build.md`, *Releasing the Mac app*). Its steps:

1. **Refuses** a version that is not three numbers, a checkout that is not
   clean or not on `desktop-v<version>` (or the `--tag` of a trial), and with
   `--publish` a release `desktop-v<version>` that does not exist yet or is
   not a draft (the Mac's half is made first, see below).
2. **ffmpeg**: `bin/build-ffmpeg-windows`, kept between runs while the script
   that built it is unchanged (a `.built-by` checksum, as
   `bin/build-rbx-analyze` writes), never downloaded from another run.
3. **The helper**: `--rbx-analyze FILE`, laid out as in *The tempo helper
   from Linux*, its version line run on the Windows machine; or `--no-tempo`.
   With `--publish` and the helper, the same check as `bin/release-macos`:
   the tag's source archive downloads without credentials.
4. **The app**: `bin/build-windows --app-version <version>` (through
   `bin/publish-windows`), its tests run, and `windows/Tests`.
5. **The previous release's full package**, for the delta: `vpk download
   github --repoUrl <repo> --channel win` (a public repo needs no token).
   None before the first Windows release.
6. **Packing**: `bin/publish-windows --app-version <version> --no-build`,
   whose `vpk [win] pack` names the id `cratedig`, the version, the folder,
   `cratedig.exe`, the icon, `--framework webview2`, `--aumid` (the
   AppUserModelID, `AppIdentity.AppUserModelId`), `--runtime win-x64`,
   `--channel win`, `--shortcuts StartMenuRoot` (open question 12) and no
   portable zip, into `dist/windows/release` (*L4, as built*). No signing.
7. **The notes**: the Windows part is added to the release's notes beside the
   Mac's (`gh release view --json body`, then `gh release edit
   --notes-file`): installing, SmartScreen's *More info* and *Run anyway*,
   `Setup.exe`'s SHA-256, and the helper's source with it.
8. **Upload**: `gh release upload desktop-v<version>` with the files `vpk`
   lists in `assets.win.json` (`Setup.exe`, the full and delta packages),
   names unchanged, as `GithubSource` finds them by name, and
   `releases.win.json` naming this version's packages only: `GithubSource`
   reads every public release's feed and downloads a package from the release
   whose feed named it, so the previous version's full package, downloaded for
   the delta, stays on its own release. This is what `vpk upload github`
   uploads, less the legacy `RELEASES` file, which only Squirrel-era installs
   read. `gh` uses the owner's own sign-in; no token is written anywhere.
   (`vpk upload github --merge` needs the token passed to it.)

**One release from two machines**, in this order:

1. The tag is pushed (`docs/build.md`, step 1).
2. The Mac's half: `bin/release-macos <version> --publish --draft`.
3. The Windows half: `bin/release-windows <version> --publish`, into that
   draft.
4. On the VM: `Setup.exe` from the draft (downloaded with `gh release
   download`, marked as from the internet) installs and starts.
5. The draft is published (`gh release edit desktop-v<version>
   --draft=false`). Then the checks from the public addresses: the Mac's, and
   `releases/download/desktop-v<version>/releases.win.json` naming the
   version, `Setup.exe`'s SHA-256 against the notes.

Every release carries both platforms (open question 11, decided
2026-12-12): `bin/release-windows --publish` refuses a draft without the
Mac's `appcast.xml`, except for a trial.

### Phases

Each phase ends with a check that can be seen; none starts before the one
before it passes, except where said.

- **L1. The app built on the Linux host.** The tools under *The build host*;
  `dotnet test windows/Tests`, `bin/test`; `bin/build-ffmpeg-windows`, then
  `bin/build-windows --ffmpeg dist/windows/ffmpeg`. `bin/build-windows`
  takes `dist/windows/ffmpeg` when it is there and current, before trying
  `gh`. *Check:* the zip is made with no network call to GitHub, and its size
  is within a few MB of `windows.yml`'s artifact.
- **L2. The VM loop.** `windows/Smoke/smoke.ps1` from `windows.yml`'s steps
  (the workflow then runs the script; one pull request), and `bin/try-windows`
  with steps 1 to 4 of *The VM loop*. *Check:* the smoke run passes in the
  VM as on the runner; afterwards no task, process or test folder is left
  there. Can go beside L3.
- **L3. The helper from Linux.** `bin/build-rbx-analyze --prebuilt` for the
  Windows target with its version line run over SSH; `bin/build-windows`
  takes that folder's own notices. *Check:* the app built on Linux, tried in
  the VM, logs the helper's version line at start and shows BPM for a
  download, as measured in W4.
- **L4. The installer (W8's first half).** `Velopack` in `windows/App`
  (`VelopackApp.Build().Run()` first in `Main`), `vpk` in the tool manifest,
  `bin/publish-windows` (`bin/build-windows`, then step 6 of *Releasing*).
  *Check:* on the VM, `Setup.exe` marked as from the internet shows
  SmartScreen once, installs without UAC into `%LOCALAPPDATA%\cratedig`,
  starts the app; the Start menu shortcut carries the icon and the
  AppUserModelID (toasts name cratedig); the firewall prompt names "cratedig
  server"; uninstalling removes the app and keeps `%APPDATA%\cratedig`. Also
  `Setup.exe`'s own icon and version details, which a Linux pack may lack.
- **L5. Updates (W8's second half).** The update dialog (*Installer and
  updates*) and `CRATEDIG_UPDATE_FEED`. *Check:* with two versions packed on
  Linux, the first installed, the second is offered, installs and restarts;
  the settings, the database and the firewall rule are kept; the delta
  package is the one used (Velopack's log). Skip This Version is kept in
  `desktop.json`.
- **L6. The release script.** `bin/release-windows`, and *Releasing the
  Windows app* in `docs/build.md` (where the procedure then lives; this
  section keeps the why). *Check:* a `desktop-v<version>-test` tag: the Mac's
  draft, the Windows half added, both platforms' files on one draft, nothing
  public; the draft deleted afterwards.
- **L7. The first release with Windows.** After the Mac's release that is
  current then, at its next version: the order under *Releasing*. *Check:*
  W8's checks, and from a browser in the VM, the public `Setup.exe`
  downloads, SmartScreen shows once, the app installs. The first update from
  GitHub itself is seen at the release after.

W9 follows as planned, on a friend's PC.

#### L1, as built

- **The tools are in an image, not on the host** (*The build host*):
  `windows/Build/Dockerfile`, run through `bin/container-windows`. Asked
  for by the owner in place of installing the SDK, Node.js and mingw-w64 on
  the host.
- **`gcc` was missing from the list**: ffmpeg's `configure` needs a C
  compiler for the build machine itself, which GitHub's runner has without
  asking. The image has it, and `bin/build-ffmpeg-windows` now checks for it
  with the cross compiler.
- **`bin/build-ffmpeg-windows` writes `OUT.built-by`** beside its folder,
  last (the script's SHA-256), and removes it first, so a build that stopped
  halfway is never taken. `bin/build-windows` without `--ffmpeg` takes
  `dist/windows/ffmpeg` while that file matches the script, and says so;
  otherwise it falls back to `gh`, as before.
- **Checked on 2026-12-12**: in the image, `dotnet test windows/Tests` (355
  passed), then `bin/build-ffmpeg-windows` (`ffmpeg.exe` 7.7 MB, `ffprobe.exe`
  7.5 MB, importing only `KERNEL32`, `SHELL32`, `bcrypt` and `msvcrt`), then
  `bin/build-windows` with its tests (the web suite's 1466 and the server's
  3131 passed). ffmpeg came from `dist/windows/ffmpeg`, and the image has no
  `gh`, so nothing was fetched from GitHub; npm's packages all resolve to
  `registry.npmjs.org` and NuGet's to its default feed. The zip is 144.6 MB
  (144,586,502 bytes), against 148.2 MB for `windows.yml`'s
  `cratedig-windows` artifact of 2026-12-11 (GitHub's own compression of the
  same folder); unpacked, 348 MB, as W4 measured.

#### L2, as built

- **`windows/Smoke/smoke.ps1`** holds every step `windows.yml`'s smoke job
  had, and the job now runs it alone (`-Launch Process`). It runs on Windows
  PowerShell 5.1, which is all a fresh Windows has, and on PowerShell 7. It
  starts by refusing to run beside a cratedig or slskd already running (a
  copy in the same session would take the launches), and whatever happens it
  ends every process of its own copy, found by path and by WebView2's data
  folder, and removes its task. `smoke.mjs` keeps its checks and modes.
- **`-Launch Task`** starts the app through a scheduled task registered for
  the user running the script, `-LogonType Interactive`, no time limit (the
  task's own limit would end what it started), its action a small
  `launch.ps1` in the test folder that sets the app's folders and ports and
  writes the app's process id down. The second launch goes the same way, so
  it lands in the same session as the first.
- **Over SSH, `$env:USERDOMAIN` reads `WORKGROUP`**: a task registered for
  `WORKGROUP\<user>` hung in `Register-ScheduledTask`. The user is taken from
  `WindowsIdentity.GetCurrent()`, and the script refuses when that user is
  not the one signed in to the desktop.
- **`bin/try-windows`** sends each PowerShell script as base64, decoded and
  run by the SSH session's own PowerShell: a second `powershell.exe
  -EncodedCommand` under it wrote its host and progress lines as CLIXML.
  Execution policy is bypassed for that process only. The zip is unpacked
  with Windows' own `tar`.
- **The firewall**: each run's server is a new program to Windows, which
  asked on the desktop at every run and added two block rules for it as it
  asked, left behind afterwards. `bin/try-windows` now adds a block rule for
  the run's server before it starts (no prompt; the server is signed out and
  needs no one to connect), and removes every inbound rule naming a program
  in a test folder. The app then reads the firewall as blocked, which the
  smoke run takes as read.
- **What a run may leave is looked for by name and checked after each run**:
  test folders `%TEMP%\cratedig-try-*`, tasks `cratedig smoke *`, processes
  running from a test folder or keeping WebView2's data there, and firewall
  rules naming a program in one. A run refuses to start while any is there;
  `--clean` removes them; `--keep` leaves the test folder only.
- **Node.js in the VM** is the owner's VM setup, installed from its
  first-boot scripts with a pinned version and checksum (decided by the owner
  on 2026-12-12, over carrying a portable Node in with each run or porting
  `smoke.mjs` to PowerShell). The repo says only that the Windows machine
  needs Node.js 22 or later.
- **Checked on 2026-12-12** on the Windows 11 VM (25H2, build 26200,
  WebView2 158): `CRATEDIG_WINDOWS_SSH=<host> bin/try-windows` with the
  build from L1 passes every step, in about a minute and a half, and ends
  with "nothing left on the machine: no test folder, task, process or
  firewall rule". A run stopped halfway was cleaned up the same way. The
  runner's side of `smoke.ps1` is checked by `windows.yml` on the pull
  request.

#### L3, as built

- **`bin/build-rbx-analyze --run-on-ssh HOST`** (or `CRATEDIG_WINDOWS_SSH`)
  checks a Windows helper's version line on the Windows machine: the `.exe`
  copied into the SSH user's folder under a name of its own, run with
  `--version`, removed whether it ran or not. With a build, `--prebuilt` and
  `--verify`. Without a Windows machine the folder is refused, as before.
- **`bin/build-windows --rbx DIR`** takes a folder laid out for
  `x86_64-pc-windows-msvc` as it is (its target, files, checksum and pin
  checked; its own notices and `SOURCE.txt`), in place of `--rbx-analyze`
  with another target's notices.
- **The smoke run measures a BPM** where the app carries the helper
  (`smoke.mjs tempo`): the server's log names the helper's own version line,
  and a click track at 128 BPM, written into the downloads folder and recorded
  as a finished download in the server's `transfers.db` (with Node's
  `node:sqlite`, as `bin/seed` writes records), is analysed through the page's
  own login and reads 128. No Soulseek account is needed. EF Core keeps a
  download's id as upper-case text, so the record's id is written so.
- **The helper used for the check** is rbx-sdk's own build for the pinned
  `v0.4.2`, from the `helper` workflow's run on rbx-sdk's release pull
  request, whose tree is the tag's (artifact kept until 2027-03-04, risk 15).
  Releases carry rbx-sdk's own build (open question 10, decided
  2026-12-12).
- **Checked on 2026-12-12**: the version line read in the VM over SSH
  (`rbx-analyze 0.4.2 (rbx-sdk 0.4.2, upstream v1.11.0)`), the app built
  with `--rbx`, and `bin/try-windows`: the server logged the helper at start,
  the download's analysis is labelled `cratedig-v1+t1` and reads 128 BPM, and
  every other step passed.

#### L4, as built

- **Velopack 1.2.161**, the library in `windows/App` and `vpk` in the tool
  manifest (`.config/dotnet-tools.json`, `rollForward` off), approved by the
  owner on 2026-12-12. `Velopack` carries nuget.org's verified reserved
  prefix; `vpk` has none, but comes from the same owner, was built from the
  same commit (`92d6a1c`, the `1.2.161` tag, both packages' repository
  metadata) and published in the same minute as the GitHub release, by its
  CI. Newest stable; 1.3 was a pre-release.
- **`VelopackApp.Build().Run()` in `Main`**, with `SetAppUserModelId` (the
  same id `vpk --aumid` writes on the shortcut) and an uninstall hook that
  removes the toasts' registration
  (`HKCU\Software\Classes\AppUserModelId\cratedig.desktop`). Two departures from "first in `Main`": the firewall's
  fix comes before it, so the elevated copy never applies a downloaded
  update; and it runs only where Velopack installed the app (`Update.exe`
  beside the app's folder, as Velopack's own locator looks). Velopack's
  locator otherwise opens a log in the user's own `%LOCALAPPDATA%\velopack`
  for any copy, even one run from a zip or a test folder, whatever
  `LOCALAPPDATA` says (it reads the known folder).
- **`bin/publish-windows --app-version X.Y.Z`** runs `bin/build-windows`
  (every other option passed on) and packs `dist/windows/cratedig` into
  `dist/windows/release`: `cratedig-win-Setup.exe`, the full package
  (`cratedig-<version>-full.nupkg`; a delta too when a version was packed
  there before), `releases.win.json`, `assets.win.json` and `RELEASES`. No
  portable zip: the app keeps its data in `%APPDATA%` from any folder, so it
  would not be portable. `--packTitle` and `--packAuthors` are both
  `cratedig`, which Installed apps and `Setup.exe`'s details show as the
  publisher. Runs in the build image like the rest; `vpk` checks nuget.org
  for a newer `vpk` unless told not to (`--skip-updates`).
- **`--runtime win-x64` is needed**: without it `vpk` warned that it took
  x86 and wrote that architecture into the package.
- **`bin/build-windows --app-version`** gives the app its own version, three
  numbers, as the Mac's `--app-version`; the server gets the
  same version with the commit (`bin/version` without it).
- **What Velopack's `Setup.exe` does with a folder already there** (read in
  its source at the tag, `src/bins/src/commands/install.rs`): a non-empty
  `%LOCALAPPDATA%\cratedig`, such as WebView2's data from a zip run, gets a
  dialog offering to overwrite or repair, then the whole folder is replaced,
  WebView2's data with it. Uninstalling empties the folder too. Only the
  window's browser data is there; the app's own is in `%APPDATA%`.
- **`bin/try-windows --setup FILE [--silent]` and `--uninstall`** (*The VM
  loop*). An install is the user's, so the user's own `%APPDATA%\cratedig`,
  `%LOCALAPPDATA%\cratedig`, `Downloads\cratedig` and Velopack's logs are
  moved aside into `%TEMP%\cratedig-install-try` first and put back at the
  end; a run refuses while cratedig is installed or running, or anything is
  aside. `--silent` installs with `Setup.exe --silent` (which starts nothing),
  checks the install, runs the smoke run on the installed copy, uninstalls
  through the Installed apps entry's `QuietUninstallString` and checks what
  went and what stayed (a file put in `%APPDATA%\cratedig` beforehand).
- **A leftover of L2's runs**: every start of the app writes the toasts'
  registration, so each zip run left one pointing into its deleted test
  folder. `bin/try-windows` now removes it with the rest, and checks for it.
- **Checked on 2026-12-12** on the Windows 11 VM, with version 0.1.4 packed
  on Linux (`Setup.exe` 160.8 MB, the full package 153.3 MB):
  - `--silent`: installed without a window; `Setup.exe` names cratedig
    0.1.4, publisher cratedig, and shows the app's icon (compared as Explorer
    draws both); Installed apps lists cratedig 0.1.4; the Start menu shortcut
    points at `current\cratedig.exe` with its icon and the AppUserModelID
    `cratedig.desktop`; no desktop shortcut. The smoke run passed on the
    installed copy, BPM included. Uninstalling removed the folder, the
    shortcut, the entry and the toasts' registration (the hook), kept
    `%APPDATA%\cratedig`, and nothing of the run was left.
  - By hand, through the VM's screen: `Setup.exe` in Downloads, marked as
    downloaded (`ZoneId=3`), double-clicked in Explorer, showed SmartScreen's
    "Windows protected your PC"; *More info* named the file and "Unknown
    publisher", *Run anyway* went on. No UAC prompt. Velopack's window
    "Installing cratedig" showed its progress, then the app opened at its
    Welcome screen. Windows asked about **"cratedig server", Publisher
    cratedig**. Cancel made two block rules for the installed server, TCP and
    UDP, Private profile, **named `slskd.exe`** where W6 measured "cratedig
    server" (the app finds the rules by the program's path, so nothing
    depends on the name). Start menu search showed cratedig with its icon.
    Velopack's log showed the install hook and the AppUserModelID set.
    `--uninstall` with the app still running stopped it, removed it as
    above, and put the user's folders back.
  - The zip run (`bin/try-windows`) still passes, and leaves no Velopack
    log: the app run from a folder leaves Velopack out.
- **Not checked yet**: a toast seen from the installed app (the smoke run
  checks the identity; none was sent by hand), and SmartScreen on a file
  really downloaded by a browser rather than marked by hand: L7 downloads the
  public `Setup.exe` in the VM's browser.

#### L5, as built

- **`windows/App/Updater.cs`**, only in a copy Velopack installed (as
  `VelopackApp` in `Main`), as the Mac's `Updater.swift` with Sparkle:
  - **When:** a minute after the start, then each hour, it looks if a day has
    passed since the last look (`lastUpdateCheck` in `desktop.json`, so a
    day is counted across restarts; a last look in the future, a clock set
    back, counts as due). Only a look that answered is kept, so an offline
    start looks again an hour later. Settings' General has "Check for updates
    automatically" (`checkForUpdates`, on), shown only where there is an
    updater. *Check for Updates…* in the notification area's menu looks at
    once whatever the settings say, offers a skipped version too, and says
    "You have the newest version" or why the look failed.
  - **The dialog** is Windows' own task dialog: "cratedig X is available",
    the version installed, and Install and Restart, Later, Skip This Version
    (`skippedVersion`; a newer version is offered as usual). The release's
    notes, where the package has them (`vpk pack --releaseNotes`, which L6
    passes), are under "Show details". Later waits for the next day's look.
  - **Install and Restart** downloads with a progress dialog and Cancel
    (Velopack's `DownloadUpdatesAsync`: the delta package where the feed has
    one, which it applies to the full package Setup.exe left in `packages\`),
    then quits as Quit does, the server stopped, and calls
    `WaitExitThenApplyUpdates` last: Velopack's `Update.exe` waits for the app
    to exit, shows its own "Installing Update" window, replaces `current\`
    and starts the app again. `Update.exe` is started by the app, so the
    app comes back with its environment.
  - **Where from:** GitHub's releases (`GithubSource`, no token, no
    pre-releases), or `CRATEDIG_UPDATE_FEED` for tests: a full path with its
    drive (`SimpleFileSource`) or an `http(s)` address (`SimpleWebSource`).
    Anything else, `none` included, means no updater rather than the real
    feed (`UpdateFeed` in `windows/Core/Updates.cs`, with its tests).
  - **The debug bridge:** `GET /update`, and `POST /update` with `check` or
    `install` (Install and Restart without the dialogs).
- **The smoke run never reaches GitHub**: an installed copy would look at
  the real releases a minute after its start, so `smoke.ps1` starts the app
  with `CRATEDIG_UPDATE_FEED=none`, except in its update step.
- **`smoke.ps1 -UpdateFeed DIR`** and **`bin/try-windows --setup FILE
  --silent --update DIR`** (*The VM loop*): after the smoke run on the
  installed copy, the app is started with the feed, installs its newer
  version through the bridge, and is checked to come back as it, with the
  settings (port, login, the signing key), the server's databases and the
  firewall's rules for the app kept, and the delta package named in
  Velopack's log. Two versions are packed for it into two folders, the newer
  into a copy of the older's, so `vpk` makes the delta (README, *Try it on a
  Windows machine*).
- **`vpk` needs `zstd` on Linux** for delta packages: without it, packing
  the second version stopped with "Could not find 'zstd' binary". Ubuntu's
  `zstd` (1.5.5) is in the build image now.
- **Checked on 2026-12-12** on the Windows 11 VM, with 0.1.4 and 0.1.5
  packed on the build host (the full packages 153.3 MB, the delta 120 kB):
  - `--setup --silent --update`: the smoke run passed on the installed
    0.1.4. Then it found 0.1.5 in the feed and installed it: the delta was
    downloaded and applied to the base package (15 s, most of it putting
    the full package back together), the app quit, and 0.1.5 answered 14 s
    later. `cratedig.exe` says 0.1.5. The settings, the 5 databases and the
    firewall rule for the app were kept. Uninstalling left nothing of the run.
  - By hand, through the VM's screen, 0.1.4 installed with the feed set:
    the dialog came by itself a minute after the start. Skip This Version was
    kept (`skippedVersion` 0.1.5). *Check for Updates…* offered it again. On
    Install and Restart, "Downloading cratedig 0.1.5…" showed its progress,
    then Velopack's "Installing Update", and the app came back 12 s after
    quitting, still blocked by the firewall rule made at install time
    (Cancel). Installed apps showed 0.1.5. *Check for Updates…* then said
    "You have the newest version". Settings' General showed *Updates*, and
    turning it off was saved at once (`checkForUpdates` false).
- **Not checked yet**: an update from GitHub itself, which needs two public
  releases with Windows packages (L7 and the release after it). The release
  notes under "Show details" were checked in L6.

#### L6, as built

- **`bin/release-windows <version>`**, on the build host, with the build and
  the packing in the build image (or without it where the .NET SDK and
  Node.js are installed), `gh` and SSH on the host. It must be told about the
  helper: `--rbx DIR` (laid out by `bin/build-rbx-analyze`, *L3, as built*),
  `--rbx-analyze FILE` (laid out first, its version line run on the Windows
  machine) or `--no-tempo`; which build a release carries is still open
  question 10 (decided since: rbx-sdk's own build). Its steps are those of *Releasing*: ffmpeg kept while its
  script is unchanged, the previous release's full package (`vpk download
  github`, which finds none and goes on while no release has Windows
  packages), `windows/Tests`, `bin/publish-windows` (with `bin/build`'s
  tests), checks of what `vpk` wrote, and the notes. With `--publish` it
  uploads to the draft and puts the Windows part of the notes between
  `<!-- windows -->` markers, after the Mac's part or in place of an earlier
  run's.
- **`--publish` only adds to a draft**: it refuses a release that is not
  there or not a draft, a checkout not clean or not on the tag, and with the
  helper an rbx-sdk tag whose source archive does not download without
  credentials (a trial tag goes ahead with a note). Where the draft has no
  `appcast.xml` it warns that publishing it so would leave the Mac app without
  updates; whether a release may carry one platform only is still open
  question 11, so it warned and did not refuse. Decided since (every release
  carries both): it refuses, except for a trial. The repository comes from
  `UpdateFeed.Repository`, so `gh` is given `-R` and never picks another
  remote (in a clone with upstream's remote, `gh` alone picked upstream's).
- **`bin/publish-windows --notes FILE`**: what changed, packed with
  `--releaseNotes` into the packages and the feed (`NotesMarkdown`). The
  update dialog shows it as written, so it is plain text; a list of `- `
  lines reads well.
- **Checked on 2026-12-12**, without `--publish`:
  `bin/release-windows 0.1.4 --rbx dist/windows/rbx --notes FILE --tag
  desktop-v0.1.4-test` built, tested (`windows/Tests` and `bin/build`'s) and
  packed 0.1.4 with the helper: `Setup.exe` 160.8 MB, the full package
  153.3 MB, `releases.win.json` naming that package with its notes, no delta
  (no Windows release yet). The notes for the release page are as *Releasing*
  step 7 says. On the VM, 0.1.4 installed and offered 0.1.5 from a feed
  whose 0.1.5 carried the same notes: "Show details" showed them under the
  installed version's line.
- **The trial on GitHub, 2026-12-12**, as the owner chose: the tag
  `desktop-v0.1.4-test` on the branch's commit, and a stand-in for the Mac's
  draft made with `gh` (notes only, no Mac files, no Mac needed). Then
  `bin/release-windows 0.1.4 --publish --rbx dist/windows/rbx --notes FILE
  --tag desktop-v0.1.4-test`: it warned that the draft had no `appcast.xml`,
  found the helper's source public, built, and uploaded `Setup.exe`, the full
  package and `releases.win.json` to the draft, which stayed a draft. Its
  notes had the stand-in's part first and the Windows part after it between
  the markers; taking that part out again (as a second run does) left the
  stand-in's part as it was. The draft's `Setup.exe`, downloaded with `gh
  release download` (*Releasing the Windows app*, step 5), had the SHA-256
  the notes give. Nothing was public: the release's public address for
  `releases.win.json` gave 404, and the latest release stayed 0.1.3. The
  draft and the tag were deleted afterwards (`gh release delete
  --cleanup-tag`, `git tag -d`).
- **Not checked with the real Mac half**: both platforms' files on one draft
  (`appcast.xml` beside the Windows files). Each half uploads under its own
  names, so they do not touch; L7 is the first release with both. It was:
  see *L7, as built*.

#### L7, as built

- **Released** 2026-12-13, 15:15 UTC: `desktop-v0.1.4`, the first release
  with both apps on one GitHub Release. The Mac's half (`cratedig-0.1.4.dmg`,
  `appcast.xml`) and the Windows half (`cratedig-win-Setup.exe`, the full
  package `cratedig-0.1.4-full.nupkg`, `releases.win.json`) stand side by
  side, each with its part of the notes and its SHA-256. No delta package:
  there was no earlier Windows release to make one from.
- **Checked from the public addresses** on 2026-12-15, without credentials:
  the latest release's `releases.win.json` names 0.1.4 (its full package
  only), its `appcast.xml` names 0.1.4, and the public `Setup.exe` has the
  SHA-256 the notes give.
- **Still to see**: the first update from GitHub itself, from 0.1.4 to the
  next release, with its delta package; and, if the releasing session did
  not, the public `Setup.exe` downloaded by a browser on Windows (SmartScreen
  once, then the install).

## Third-party pieces

Checked on each registry page or repo on 2026-12-06. Newest stable versions;
pinned when added.

| Piece | Exact name | Version | Licence | Why |
|---|---|---|---|---|
| WebView2 SDK | NuGet `Microsoft.Web.WebView2` (Microsoft, reserved ID prefix) | 1.0.4370.26 | Microsoft's BSD-style licence (the package's `LICENSE.txt`); its `WebView2Loader.dll` is redistributed, so its notice goes with the app | The web view. The runtime itself is Windows'. |
| Port mapping | None: Windows' own UPnP service (`HNetCfg.NATUPnP`) and NAT-PMP in the app's own code | | | Mono.Nat 3.0.4 (MIT) was planned and dropped in W6: its discovery listens on UDP, so Windows asked a second firewall question, about the app itself (measured on the test VM). |
| Installer and updates | NuGet `Velopack` (library, reserved ID prefix) and the .NET tool `vpk`, both from `github.com/velopack/velopack` | 1.2.161 (pinned 2026-12-12, *L4, as built*) | MIT | Installer, updates from GitHub Releases, delta packages. |
| Delta packages on Linux | Ubuntu's `zstd`, in the build image | 1.5.5 (Ubuntu 24.04's, 2026-12-12) | BSD-3-Clause or GPL-2.0 (a build tool, not shipped) | `vpk` runs it to make delta packages (*L5, as built*). |
| ffmpeg | ffmpeg's own source release, the version `bin/build-ffmpeg-macos` pins (9.1) | As the Mac's | LGPL-2.1-or-later (no `--enable-gpl`) | Built by a new `bin/build-ffmpeg-windows`, see W2. |
| LAME | LAME's source, as the Mac's (4.0) | As the Mac's | LGPL | MP3 for conversion. |
| libopus | The Opus project's source release, pinned by SHA-256 as LAME is | Newest stable at W2 | BSD-3-Clause | Chromium's transcode is Opus in WebM. |
| mingw-w64 | Ubuntu's `mingw-w64` package on the runner; Homebrew's `mingw-w64` on a Mac | The runner's | Its runtime parts linked into ffmpeg are under permissive licences (notice included) | The cross compiler for ffmpeg. |
| Actions | `actions/checkout@v7`, `actions/setup-dotnet@v6`, `actions/setup-node@v7`, as `macos.yml` | | | Nothing new. |
| The build image's base | `mcr.microsoft.com/dotnet/sdk:10.0-noble` (Microsoft's registry), as the server's `Dockerfile` | 10.0 (SDK 10.0.405 on 2026-12-12) | MIT (.NET); Ubuntu's packages under their own | The .NET SDK on the Linux build host (*The build host*). |
| Node.js for the build image | Docker's official `node:22-bookworm-slim` (dep-vet: official image) | 22 (22.24.0 on 2026-12-12) | MIT | The web UI, with the Node.js `ci.yml` uses. |
| Signing on Linux (only if a certificate is ever had) | Debian's and Ubuntu's `osslsigncode`, from `github.com/mtrojnar/osslsigncode` | 2.16 in Ubuntu and Debian testing (checked 2026-12-11) | GPL-3.0 (a build tool, not shipped) | Authenticode on the build host; see *Signing*. |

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
- **Wine on the build host**, to run ffmpeg and the helper on Linux: one more
  large dependency, and not Windows; the VM runs them instead.
- **cargo-xwin** for the helper: see *The tempo helper from Linux*.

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

Branch `spike/windows-webview2`. **S.** Done: its results are in this plan.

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
Done, in `main`.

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

Branch `feat/windows-ffmpeg`. **S to M.** Starts any time. Done, in `main`.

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
decide Media Session and drops). Done, in `main`.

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

Branch `feat/windows-shell`. **L.** After W3. Done, in `main`.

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

**Checked on the test VM (2026-12-06):** the window opens logged in, with
the banner and `platform: 'windows'`; the server runs in the job
(`inJob: true`); the UI listens on `127.0.0.1` only; a killed server is back
in 2 s; ending the shell during a conversion leaves no server, ffmpeg or
WebView2 process; closing the window ends WebView2's processes within 2 s
while the server runs on, with the once-only notice; a second launch shows
the first window (one process); Ctrl+2, Ctrl+3, Ctrl+F, Alt+Left and
Ctrl+comma act; a file dropped on the page opens Convert with it; a link to
another site opens the browser and the window stays; Quit from the tray
stops everything in 0.4 s ("server exited with code 0, as asked"). The day
run with an account is left for later: it needs a Soulseek account of its
own, as the owner's app uses the test account.

### W5: setup and Settings

Branch `feat/windows-settings`. **L.** After W4; beside W6 and W7. Done, in
`main`.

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

#### W5, as built

What the slice decided beyond the tables and the notes above:

- **Offers**: `openSettings` joins W4's five.
- **The setup** is shown in the main window once the server first answers,
  while `desktop.json` has no `setupComplete`: Welcome, Sign in or Create,
  Share your music, in the Mac's words with "this computer" for "this Mac".
  Not Now leaves it until the next launch. Log Out goes back to it.
- **The firewall is said on the sign-in screen**, not the sharing screen:
  signing in is when the server first starts with an account, so that is
  the last screen before Windows asks.
- **A sign-in that fails puts the server back** as it was, with the earlier
  account or with none. The Mac does so only where there was an account.
- **Settings** is one window with a tab row and one Revert and Apply bar
  under every tab. Appearance is applied as it is chosen, as on the Mac. The
  window is made anew each time it is opened and opens on the tab it was
  left on. Applying restarts the server with the saved settings.
- **The banner** has the Mac's words and buttons: Sign In… and Open Settings
  open Settings' Account tab, and "signed in elsewhere" has Use Another
  Account… as its second button.
- **The Network tab** has the router switch, searching and speed. The port's
  status is W6's: `SettingsWindow.NetworkPanel`, a function that gives the
  panel to show under the switch, asked each time the tab is drawn. Its
  text says UPnP or NAT-PMP, as Windows has no PCP.
- **The folder rules** (`Core/SharedFolders.cs`) take Windows' folders as a
  record (`KnownFolders`) and the disk as an interface (`IFolderProbe`), so
  they are tested on any OS. Beyond the plan's list:
  - A folder whose name starts with a dot is refused as hidden, as on the
    Mac: `.ssh` and its like are not hidden on Windows.
  - Links are followed from the drive down, one folder at a time.
  - A path that is not a whole one, or has `.` or `..` in it, is refused.
  - A whole other drive may take downloads, as a volume may on the Mac.
  - The downloads folder is not asked about when it is OneDrive's: the app
    writes its files on this PC itself.
- **OneDrive** is found by the sync client's three variables, by a cloud
  attribute on the folder, or by one on any of the first 300 entries in it.
- **Known folders**: `Environment.GetFolderPath` with `DoNotVerify`, and W4's
  `SHGetKnownFolderPath` call for Downloads, which passes no flag yet
  (`KF_FLAG_DONT_VERIFY` is in the notes above).
- **The time zone** is converted with the computer's region first, then
  without.
- **Conversion rules**: a rule with a lossy type is turned to MP3 before its
  bit depth is checked, so no depth is sent for MP3. The Mac checks the
  depth first.
- **`desktop.json`** has every field the Mac's has, under the same names;
  what this version does not know is still written back.
- **The debug bridge** gains `GET` and `POST /setup` (`notnow`, `show
  choose|signin|create|sharing`) and `GET` and `POST /settings` (a tab's
  name, or `close`). The smoke run draws every setup screen and opens every
  tab on the Windows runner, then checks the app's log for errors.
- **Left for later**: About and Check for Updates (W8), which Settings'
  General and the notification area menu are to carry; the port's status
  and the firewall (W6); the Convert pickers (W7); the two measurements
  under *To measure on the VM*, steps 1 and 2.

### W6: connectivity and the firewall

Branch `feat/windows-network`. **M.** After W4; beside W5 and W7. Done, in
`main`.

**Files.** `windows/App` (port mapping through Windows' UPnP service and NAT-PMP, the firewall reading and
its fix), `windows/Core` (the statuses and their wording, shared with the
Mac's text where the words are the same).

**Checks.** On the VM: the firewall prompt appears once, named "cratedig
server"; Cancel leaves block rules, which Settings finds and the fix removes
after UAC; the router status reaches "did not answer" (a VM behind its host's
network address translation cannot reach a home router). On a friend's PC:
"open", as the Mac's Phase 5 still waits for.

**Done when** Settings' Network tells the truth on the VM, and the router
statuses are tested in `Core` from recorded answers.

#### W6, as built

Branch `feat/windows-connectivity`.

- **Where it is.** `Core/ConnectivityRouter.cs` holds the router port's state
  machine (`RouterPort`), its statuses and the Mac's wording;
  `Core/ConnectivityFirewall.cs` the firewall decision, its wording and the
  fix's `netsh` arguments. Both are tested in `Tests/ConnectivityTests.cs`
  against a router that only records what it is asked.
  `Core/ConnectivityNatPmp.cs` has NAT-PMP's messages as bytes, tested too.
  `App/PortMapper.cs` passes requests to the router and answers back;
  `App/Firewall.cs` reads the rules and runs the fix;
  `App/ConnectivityPanel.cs` has the panel and `Connectivity`, which holds
  the two together for the app.
- **Mono.Nat is not used, and its package reference is removed.** Measured
  on the VM with the first build: Mono.Nat's discovery binds UDP sockets
  that listen, so Windows Firewall asked about `cratedig.exe` as well, a
  second prompt beside the server's, and Cancel left block rules for the app
  that could drop the routers' answers. The app must never listen. So:
  - **UPnP** goes through Windows' own UPnP NAT interface
    (`HNetCfg.NATUPnP`, `IStaticPortMappingCollection`), late bound. Windows'
    SSDP service does the search, and the app opens no socket for it. That
    interface knows no leases: a mapping stays until removed (so UPnP 725
    cannot arise there), and is asked for again every half hour all the
    same. A port another computer holds is seen in the list before adding,
    and told as 718.
  - **NAT-PMP** is spoken by the app itself (RFC 6886; two requests), from
    a UDP socket connected to each gateway's port 5351 only. Answers come
    back on the flow the request opened. Nothing is bound to 5350 or 5351,
    no multicast group is joined, and announcements are not listened for.
    A request is sent again after 250 ms, doubling, for about eight
    seconds.
  - The state machine, its statuses and wording are unchanged; 725 stays in
    it and its tests for a router that answers so by any path.
- **The state machine holds no clock and no thread.** It is told the time
  with every event and once a second, so every limit is tested: 20 seconds
  for a router to answer, 2 seconds for a second protocol's answer (NAT-PMP
  is then preferred), 10 seconds for each request, renewal at half the lease
  (never under 30 seconds), 3 seconds for a network change to settle. Each
  request has a number, and an answer to an older request is not heard.
- **Beyond the notes.**
  - When the chosen protocol fails or times out, the router's other protocol
    is tried before anything is said. A refusal's number outlasts the other
    protocol's silence.
  - After silence or a refusal the routers are looked for again every ten
    minutes, with the status left standing until there is something new to
    say.
  - A permanent lease (after UPnP 725) is still asked for again every half
    hour: a restarted router has forgotten it.
  - A renewal that fails starts over from discovery.
  - A router that will not say its outside address still reads "open",
    without the address.
  - A moved listening port (UPnP 718, or NAT-PMP giving another port) is
    saved and the server restarted, twice at most, as on the Mac.
- **A VPN** is told from the adapter Windows' routing table gives for a
  public address (`GetBestInterface`; nothing is sent), by its kind or its
  description.
- **The firewall, measured on the VM** (Windows 11, a network marked
  private, W4's build, 2026-12-06):
  - The prompt names the server, shown as "cratedig server". Its publisher
    reads as the server assembly's Company field, left for a later decision.
  - Whatever is pressed, Windows creates two inbound rules named "cratedig
    server", one for TCP and one for UDP, for the kind of network in use
    only (`Profiles=2` there). Cancel makes them block rules, Allow makes
    them allow rules.
  - The rules read through `HNetCfg.FwPolicy2`, matched on the server's full
    path; that was from an administrator's session, so reading as a standard
    user is still to measure.
  - With the rules deleted and the server restarted, the prompt comes back.
- **Windows adds the block rules when it asks**, before the question is
  answered. So block rules that were not there at the last reading are told
  as "waiting for your answer to Windows" for a minute, and as "blocked"
  after that, with the fix. Rules already there at the first reading are
  "blocked" at once.
- **The fix** (changed 2026-12-10) adds **one allow
  rule: TCP, the server's program, the port Soulseek listens on**, for
  **private and public networks** (`FirewallFix.Profiles`, the one place to
  change it). Not the whole program on every port and protocol, as before
  and as Windows' own Allow makes it: with the desktop's web UI held on
  loopback (a profile lock), nothing else the server listens on is opened.
  Where the server already has inbound rules other than that one (Windows'
  block rules after Cancel, its program-wide rules after Allow, an earlier
  build's TCP and UDP rules for every port, a rule for a port no longer
  listened on), every inbound rule for it is removed first, since a block
  rule wins over any allow rule. The private-and-public choice is more than
  Windows' own Allow, which covers the current kind of network only: one
  answer lasts on any network the user joins. Domain networks are left out.
- **When the listening port changes**, the rule no longer covers it: the
  firewall reads as not allowed yet, and the fix replaces the rule.
- **An existing install** whose rules already read as open (an earlier
  build's fix, or Windows' Allow) keeps them: the fix is offered only where
  others cannot connect. Its rules are replaced the next time the fix runs.
- **No longer done:** removing the rules an earlier build's prompt left for
  `cratedig.exe` itself. They are harmless (the app listens for nothing), and
  removing them would take a UAC prompt of its own.
- **The states**: open, off, not allowed yet (no rule), blocked (a block
  rule on this kind of network; it wins over an allow rule), blocked on this
  network (rules exist, but only for another kind of network), blocking all
  incoming connections (no fix offered), and could not be read. A network
  marked public is said where others cannot connect.
- **What is elevated** is Windows' own `%SystemRoot%\System32\netsh.exe`
  (the path from `Environment.SystemDirectory`), with arguments fixed before
  the UAC prompt shows them: one prompt where there are no rules for the
  server yet (the add), two where old ones are removed first (the delete,
  then the add). Until 2026-12-10 the app started its own program again as
  an administrator (`--allow-server`); that program sits in
  `%LOCALAPPDATA%`, where anything running as a standard user could swap it,
  or a library beside it, while the prompt waits for an administrator's
  password. The app then reads the rules again: what they say is the result.
  Still to measure on the VM: both prompts, and the rule as Windows reads it
  back (`LocalPorts` the port, `Protocol` 6).
- **Where it shows.** The notification area's menu has a router line (hidden
  when the port is switched off) and a firewall line under the status, and
  *Network…*, which opens the panel in a small window of its own until
  Settings has its Network tab (`Connectivity.Panel()` is what W5's hook
  takes). The firewall is read when the server starts, 15 seconds later,
  every minute, and every 5 seconds while the panel is on show.
- **The debug bridge** has `GET /connectivity`; the smoke run checks that a
  runner, with no router, reads "did not answer", and that the firewall's
  rules read there.
- **Not built**: the "open the port" switch and the listening port's field
  (W5's Settings; `openPort` in `desktop.json` is followed already), and the
  setup's line that Windows will ask (W5). Since built in W5: the switch, in
  Settings' Network, and the setup's line. The listening port is shown there,
  with no field, as on the Mac.
- **Measured since**: the fix works on the VM (allow rules for TCP and UDP,
  `Profiles=6`, the elevated copy answering 0), with UAC switched off there,
  so the UAC prompt itself is not yet seen.
- **Still to measure on the VM**: that a fresh install now shows one prompt
  only, the server's; reading the rules as a standard user; the prompt and
  its rules on a network marked public; the fix with UAC on, accepted and
  refused. On a friend's PC: "open" by each path, Windows' UPnP interface
  and NAT-PMP, neither of which a VM or a runner can reach.

### W7: desktop integration

Branch `feat/windows-integration`. **M.** After W4; beside W5 and W6. Done,
in `main`.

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

#### W7, as built

What the slice decided beyond the tables and the notes:

- **Offers added**: `dragFile`, `chooseFiles`, `chooseFolder`,
  `conversionsEnded`, `notify` and `notifications`. `openSettings` comes
  with W5.
- **The identity** `cratedig.desktop` is one constant
  (`AppIdentity.AppUserModelId` in `Core`). The shell sets it on the process
  before any window, and at each start writes the registry entry with the
  name and an icon: the page's icon, saved as `cratedig.png` in
  `%APPDATA%\cratedig`. W8 passes the same value to `vpk pack --aumid` and
  removes the registry entry in the uninstall hook.
- **Notifications** are the Mac's, in the same words, decided in `Core`
  (`Notifier`): nothing while the window is looked at (open, not minimized,
  and the one taking keys), nothing where Windows has the app's toasts off,
  the page's own limited to three a minute with one "More messages in
  cratedig". Windows asks no permission question, so the Mac's "asked once"
  has no counterpart. `Toasts.cs` holds the WinRT calls.
- **Whether notifications are allowed** comes from the user's switches in
  the registry, not from `ToastNotifier.Setting`: measured on the VM, reading
  `Setting` fails for the app as it is registered, although its toasts show.
  `HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications`,
  `ToastEnabled` 0, is every app switched off (`DisabledForApplication`);
  `...\Notifications\Settings\cratedig.desktop`, `Enabled` 0, is cratedig
  switched off (`DisabledForUser`). A missing value means allowed. `Setting`
  is a second opinion only where it can be read
  (`NotificationsAllowed.Decide`, tested).
- **A click** is heard in the process (`ToastNotification.Activated`), and
  the toasts of the same kind are then taken out of the notification centre.
  A toast that timed out stays remembered, in case Windows raises the click
  from the notification centre too. Quit clears them all. Protocol
  activation (`cratedig://open/<section>`, in the notes) is not written: it
  is the follow-up if *To measure*, step 6 (d), finds that a click in the
  notification centre is not heard.
- **A click on "Signed out of Soulseek"** opens the window, whose banner
  says what to do. It opens Settings' Account once W5 has it
  (`Note.AccountSettings`, in `AppShell.Integration.cs`).
- **Where Windows has the app's notifications off**, a new refusal flashes
  the taskbar button (`FlashWindowEx`), or shows the notification area
  icon's balloon when the window is closed.
- **The notice that the app keeps running** is a toast, once
  (`trayNoticeShown`), in place of W4's balloon.
- **The unread count** is drawn over the taskbar button
  (`TaskbarItemInfo.Overlay`), at the window's scale, and is in the
  notification area icon's tooltip.
- **The power request's numbers** were checked against the headers
  mingw-w64 ships (`winnt.h`, `minwinbase.h`): `POWER_REQUEST_CONTEXT_VERSION`
  0, `POWER_REQUEST_CONTEXT_SIMPLE_STRING` 1, `PowerRequestSystemRequired` 1.
  `REASON_CONTEXT` is padded to the full size of its union. The same headers
  gave `FLASHW_TRAY` 2 and `FLASHW_TIMERNOFG` 12.
- **The drag out** checks the button with `GetAsyncKeyState`, the right
  button where Windows has the buttons swapped. Links are resolved for the
  file and for every folder above it, so a junction inside the downloads
  folder cannot lead out. Both layers of the guard are in: `AllowExternalDrop`
  off around the drag, and a drop that names the dragged file refused during
  the drag and for two seconds after (`DragGuard`).
- **The pickers and the drag** start after the page's message has been
  answered, not inside WebView2's event: each runs a message loop of its own.
- **The pickers open** in the folder last chosen from in the same run, or
  in the user's Music folder, never in the process's working folder. Choose
  Files offers "Audio files" first, then "All files"; the extensions are
  listed once, in `Core` (`FilePickers.AudioExtensions`), after the formats
  the server reads (`AudioFormats.Readable`), since the app shares no code
  with the server.
- **Choose Files offers files only.** A folder is dropped on the window. A
  second item for a folder needs a change to the page, and is left for later.
- **Show in folder** selects the file, or, when it has gone, its folder in
  the folder that is in. Where Explorer does not find a download, the
  folders above it are tried as far as the downloads folder
  (`ShowInFolder.Candidates`). Show Logs now selects the logs folder in the
  same way.
- **The debug bridge** gains `POST /notify` (`downloads`, `message`,
  `signedout` or `running`) and `GET /desktop` (the identity, Windows' word
  on notifications, keeping awake, the unread count, whether the window is
  looked at). The smoke run reads both and checks the new offers.
- **`Native.cs` is left as it was**: the new Win32 calls sit beside their
  one use, so that the three slices built side by side do not meet in one
  file. They can move to `Native.cs` after the merge.

### W8: packaging, updates and releases

Branch `feat/windows-release`. **M.** After W4; finished after W5 to W7.
L4 to L6 done 2026-12-12 (the installer, updates, the release script); L7,
the first release with Windows (0.1.4), on 2026-12-13. Done from the Linux
build host, as phases L4 to L7 of *Working from a Linux build host*, after L1
to L3.

**Files.** `bin/publish-windows`, `bin/release-windows` (Velopack's `vpk
pack`, the notices, `THIRD-PARTY.txt`), `bin/try-windows`, `windows/App` (the
update dialog, `CRATEDIG_UPDATE_FEED`), `.config/dotnet-tools.json` (`vpk`),
`docs/build.md` (*Releasing the Windows app*). No release job in
`windows.yml`. The Mac's `bin/release-macos` is unchanged: its `--draft` is
the first half of a shared release (open question 2).

**Checks.** A draft release from a `desktop-v*-test` tag carries the Mac's
files and the Windows ones. On the VM: `Setup.exe` marked as downloaded shows
SmartScreen once, installs without UAC, starts the app; a second version,
served from the test feed (a draft is not seen by the app), is offered as an
update, installs and restarts, keeps the settings, the database and the
firewall rule; uninstalling removes the app and keeps `%APPDATA%\cratedig`.

**Done when** those checks pass and the first release with Windows is out
(L7).

### W9: daily use

**—.** Not started. As the Mac's Phase 7: a friend's PC, a real share, downloads at full
speed, the thread pool and GC settings measured again, a router that opens
the port, Smart App Control and Defender's reaction to an unsigned build.

## Order and parallelism

```
0. W0 (spike)                                  first; answers questions 4 and 5
1. W1  ║  W2  ║  W3                            any order; W3 after W0
2. W4                                          after W3
3. W5  ║  W6  ║  W7                            in parallel, after W4
4. L1, then L2  ║  L3                          the Linux build host
5. W8 (L4 to L7)                               after L1 to L3
6. W9                                          a friend's PC
```

- Disjoint paths: W1 owns `src/slskd/**` and its tests; W2
  `bin/build-ffmpeg-windows`; W3 `src/web/**` and one line of
  `MainWindow.swift`; W4 to W8 `windows/**`, `bin/*-windows` and
  `windows.yml`. W5, W6 and W7 share `windows/App` and `windows/Core`, so
  each keeps to its own files there and one rebase is expected.
- Shared with the Mac: `docs/build.md` (a section beside the Mac's release)
  and the GitHub Release itself. The Mac's release script and workflow stay
  as they are.

## Testing on Windows

**Without Windows**: `windows/Tests` (the logic), the web suite (the page's
contract), and the server's suite run on Ubuntu, on a Mac and on
`windows-latest`. `windows.yml` also builds the app on every relevant pull
request, and, to try in W4, starts it on the runner with the debug port and
checks over the DevTools Protocol that the page loads logged in.

**On the test VM** (a Windows 11 x64 virtual machine the owner starts when a
slice needs it and stops afterwards):

1. **A build goes in** from the Linux build host over SSH (`bin/try-windows`,
   *The VM loop*), or from CI (the workflow's artifact).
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
   mark of the web: SmartScreen is tested with the mark added by hand
   (`Zone.Identifier`, *The VM loop*), and once with a download through the
   VM's browser.

The VM is stopped when a test session ends.

## Implementation notes for W5 to W7

Researched on 2026-12-06 from Microsoft Learn and the projects' own source,
without a Windows machine. Each item gives the choice, its exact names, the
pitfalls and the source. **Measured** means W0 saw it; **documented** means a
primary source says it; **to measure** means no primary source settles it, and
the steps are under *To measure on the VM* at the end. No slice adds a
package: everything below is in .NET 10, the Windows SDK projection that the
`net10.0-windows10.0.19041.0` target brings, Win32, or the two packages the
plan already names (Velopack; Mono.Nat was dropped in W6).

### W5: setup and Settings

**Nicotine+'s config (documented).**
- The file is `%APPDATA%\nicotine\config\config`: a file named `config`, no
  extension, inside a folder named `config`, inside Nicotine+'s data folder.
  `Config.get_user_folders` builds it from `os.environ["APPDATA"]`, and
  `__init__` appends `config`. It was the same in 3.2.9. The `~/.nicotine`
  and XDG paths the Mac reader tries do not exist on Windows. `config.old`
  beside it is Nicotine+'s own backup: not read.
  Source: `pynicotine/config.py` at tag 3.3.11, lines 58 and 75 to 82,
  <https://github.com/nicotine-plus/nicotine-plus/blob/3.3.11/pynicotine/config.py#L75-L82>.
- Nicotine+ can be started with `--config <file>` or `--user-data <folder>`;
  such a setup is not found, as on the Mac. Read with
  `Environment.GetFolderPath(SpecialFolder.ApplicationData)`, never by
  building the path from the user's name.
- The format is the one the Mac parser reads: an INI file, UTF-8, `=` the only
  delimiter, no interpolation, no comment prefixes (line 162). `[server]`
  `login` and `passw` are plain strings, taken as written after the first
  `=`. `[transfers]` `shared` is a Python list of `(virtual name, path)`
  tuples, written with `str()` and read back with `ast.literal_eval` (lines
  669 to 707), so each backslash of a Windows path is doubled in the file:
  `shared = [('Music', 'C:\\Users\\me\\Music')]`. That line is derived from
  the code, not copied from a real file: see *To measure*, step 1.
- What changes in the port of `NicotineImport.swift`: the Mac keeps the
  strings that start with `/`; Windows keeps the strings that are fully
  qualified paths (`Path.IsPathFullyQualified`: a drive path or a UNC path),
  which also drops the virtual names. The unescaping is the Mac's (`\\`, `\'`,
  `\"`). `buddyshared` and `trustedshared` are left out, as on the Mac.
- Only read, never written. Each folder then goes through the folder rules.

**Known folders (documented).**
- `SHGetKnownFolderPath` in `shell32.dll`, declared as .NET itself declares it:
  `[LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
  static partial int SHGetKnownFolderPath(in Guid rfid, uint dwFlags, IntPtr
  hToken, out string ppszPath)`; the `out string` marshaller frees the
  buffer. Flags: `KF_FLAG_DONT_VERIFY` (`0x4000`), so a Downloads folder on a
  drive that is not plugged in still gives its path. A failure (`E_FAIL`,
  `E_INVALIDARG`) falls back to `%USERPROFILE%\Downloads`.
  <https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shgetknownfolderpath>
- GUIDs: Downloads `374DE290-123F-4565-9164-39C4925E467B`, Music
  `4BD8D571-6D19-48D3-BE97-422220080E43`, Documents
  `FDD39AD0-238F-46AF-ADB4-6C85480369C7`, Desktop
  `B4BFCC3A-DB2C-424C-B029-7FE99A87C641`, Pictures
  `33E28130-4E1E-4676-835A-98395C3BC3BB`, Videos
  `18989B1D-99B5-455B-841C-AB7C74E4DDFC`.
  <https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid>
- `Environment.GetFolderPath` calls the same function for `MyMusic`,
  `MyDocuments`, `Desktop`, `MyPictures` and `MyVideos` and returns the
  redirected path, so only Downloads needs the P/Invoke. The folder rules in
  `Core` take these paths as input (a record of known folders), never the
  defaults under the user's folder: a moved Documents folder is still
  "Documents".
- The call lives in `App`; `Core` gets the values, so its tests run anywhere.

**OneDrive folders.**
- Detection, in `Core`, from values `App` reads:
  1. The path is inside a folder named by the environment variables
     `OneDrive`, `OneDriveConsumer` or `OneDriveCommercial`. The sync client
     sets them; Microsoft documents none of them, so they are a hint, checked
     in *To measure*, step 2.
  2. Or the folder, or a file in it, carries a cloud attribute:
     `FILE_ATTRIBUTE_OFFLINE` (`0x1000`), `FILE_ATTRIBUTE_RECALL_ON_OPEN`
     (`0x40000`), `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS` (`0x400000`),
     `FILE_ATTRIBUTE_PINNED` (`0x80000`) or `FILE_ATTRIBUTE_UNPINNED`
     (`0x100000`). .NET's `FileAttributes` names only `Offline`; the others
     are tested by casting (`(FileAttributes)0x400000`). Reading attributes
     never downloads a file. This should also catch other sync apps that use
     the same Windows feature.
     <https://learn.microsoft.com/en-us/windows/win32/fileio/file-attribute-constants>
- OneDrive's folder backup moves Desktop, Documents and Pictures into the
  OneDrive folder; Microsoft's page names Music only as not affected by its
  policies. So Music is OneDrive's only when its known-folder path says so.
  <https://learn.microsoft.com/en-us/sharepoint/redirect-known-folders>
- What the server's scan does, read in `src/slskd/Shares/ShareScanner.cs`:
  - Lines 233 to 238 list a share's folders, and lines 337 to 342 a folder's
    files, both with `AttributesToSkip = Hidden | System | ReparsePoint`.
    .NET drops any entry with one of those attributes before it would descend
    into it, so a folder with the reparse attribute is left out with
    everything under it. The share's own root is added without a check (line
    240).
  - Every file that is listed is then opened: `SoulseekFileFactory.Create`
    reads its tags with TagLib (`SoulseekFileFactory.cs`, line 99). Opening a
    file that is only in the cloud downloads it.
  - So the outcome turns on one fact that Microsoft's pages state both ways:
    whether an ordinary process sees the reparse attribute on OneDrive's
    files and folders. The cloud files page says it is hidden from ordinary
    apps; the function's reference says most apps see it.
    <https://learn.microsoft.com/en-us/windows/win32/cfapi/build-a-cloud-file-sync-engine>,
    <https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/nf-ntifs-rtlsetprocessplaceholdercompatibilitymode>
  - If it is seen: a OneDrive folder shares nothing, quietly. If it is not
    seen: a scan downloads every cloud-only file in the share. *To measure*,
    step 2, tells which.
- Until measured, W5 builds this, which is right in both cases: a folder
  found to be OneDrive's is "asked first" (the plan's rule), and the question
  says that files kept only in the cloud may not be shared, or may be
  downloaded to this PC when the folder is scanned. Choosing "Always keep on
  this device" for the folder in Explorer avoids both. Any server change
  (skipping cloud-only files by attribute instead of all reparse points) is
  its own slice, after the measurement, as an option whose default is
  today's behaviour.

**Folder rules on Windows: what the port must get right.**
- Compare with `StringComparison.OrdinalIgnoreCase`, after
  `Path.GetFullPath`, with trailing separators trimmed and `/` turned into
  `\`.
- Links: `Directory.ResolveLinkTarget(path, returnFinalTarget: true)` for the
  folder itself (null when it is not a link); a junction or symbolic link
  anywhere above it is not resolved by that call. Resolve each parent in
  turn, or accept the folder's own link only and say so in a test.
- "Hidden or system": `File.GetAttributes` with `Hidden` or `System`, on the
  folder and each parent below the drive's root. A drive's root itself has
  both attributes set and is not hidden: skip it.
- A whole drive is `Path.GetPathRoot(path) == path`. The system drive is the
  root of `Environment.GetFolderPath(SpecialFolder.Windows)`. `Windows`,
  `Program Files`, `Program Files (x86)` and `ProgramData` come from
  `SpecialFolder.Windows`, `ProgramFiles`, `ProgramFilesX86` and
  `CommonApplicationData`, never from fixed names.
- UNC paths (`\\server\share\Music`): allowed, treated as another drive at
  the share's root (asked first). `\\?\` and `\\.\` paths: refused.
- The server's list of shares is one variable, entries separated by `;`, and
  a Windows folder name may contain `;`. Refuse such a folder with a plain
  message, as `Settings.swift` drops a room name with one.

**Folder and file pickers (documented).**
- `Microsoft.Win32.OpenFolderDialog`: `Multiselect = true`, then
  `FolderNames` (all) or `FolderName` (one); `Title`, `InitialDirectory`,
  `ShowDialog(owner)` returning `true` when accepted. The sharing screen takes
  several folders at once; the downloads folder and the folder for copies
  take one.
  <https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.openfolderdialog>
- `DereferenceLinks` stays true (the default), so a chosen shortcut gives its
  target, which the folder rules then check.

**Appearance.**
- The shell's windows: `Application.Current.ThemeMode = ThemeMode.System`,
  `ThemeMode.Light` or `ThemeMode.Dark`, set at startup from the setting and
  again when Settings changes it. `ThemeMode.System` follows Windows' light
  and dark mode while the app runs (WPF's `ThemeManager` reacts to the
  system's change; read in its source, not tried). Never set
  `ThemeMode.None` after another value: WPF refuses the way back.
- It is still experimental in .NET 10 (documented): the property carries
  `[Experimental("WPF0001")]`, and Microsoft's page says it may change or be
  removed. Set it in code with `<NoWarn>$(NoWarn);WPF0001</NoWarn>` in
  `cratedig.csproj` only, keep every use in one class, and pin the .NET SDK
  the release builds with. If a later .NET removes it, the fallback is that
  class alone.
  <https://learn.microsoft.com/en-us/dotnet/api/system.windows.application.thememode>,
  <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net90>,
  <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100>
- Known faults to look for on the VM: a white flash as a dark window opens
  (<https://github.com/dotnet/wpf/issues/10513>, open), and a black instead
  of dark grey window background reported for .NET 10
  (<https://github.com/dotnet/wpf/issues/11275>). On Windows 10 the Fluent
  styles apply, without the Mica backdrop and rounded corners.
- The title bar: WPF darkens it itself, but only on Windows 11 (build 22000
  and later, in `Window.cs`). For Windows 10 the shell calls
  `DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref
  int value, 4)` from `dwmapi.dll` in each window's `SourceInitialized`, with
  `new WindowInteropHelper(window).Handle`, and again when the appearance
  changes. Harmless on Windows 11. Microsoft documents value 20 from build
  22000; that it also works on Windows 10 20H1 and later is widely reported,
  not documented: *To measure*, step 3, if a Windows 10 machine is at hand.
  The return value is ignored.
  <https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute>
- Whether Windows is dark now, for "Same as Windows" on the title bar:
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`,
  `AppsUseLightTheme` (a DWORD, 0 is dark), which is what WPF reads. Changes
  arrive as `SystemEvents.UserPreferenceChanged` (category `General`); read
  the value again then.
- The page: `CoreWebView2.Profile.PreferredColorScheme` =
  `CoreWebView2PreferredColorScheme.Auto`, `Light` or `Dark`. It sets the
  page's `prefers-color-scheme`, which the page already follows in a shell.
  <https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2profile.preferredcolorscheme>

**The time zone.** `TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id,
RegionInfo.CurrentRegion.TwoLetterISORegionName, out var iana)`, then the
overload without a region; nothing sent when both fail.

### W6: connectivity and the firewall

*Superseded in W6: the shell no longer uses Mono.Nat (see* W6, as built*); what follows is kept as the record of why.*

**Mono.Nat 3.0.4 (documented, from its source at tag `release-v3.0.4`).**
Source links are of the form
`https://github.com/mono/Mono.Nat/blob/release-v3.0.4/Mono.Nat/<file>`.
- The port mapped is the listening port the shell chose (50301 to 50399),
  not 50300.
- Discover: subscribe `NatUtility.DeviceFound` (`EventHandler<DeviceEventArgs>`,
  `e.Device` an `INatDevice`), then `NatUtility.StartDiscovery()` (no
  arguments: UPnP and NAT-PMP). `NatUtility.StopDiscovery()` ends it. There
  is no "device lost" event (`NatUtility.cs`).
- A router that speaks both is announced twice, once per protocol
  (`device.NatProtocol` is `NatProtocol.Upnp` or `NatProtocol.Pmp`). Wait two
  seconds after the first, then prefer NAT-PMP: its answer carries the
  lifetime and the outside port the router really gave.
- The event's thread is not fixed: NAT-PMP's comes on the context that called
  `StartDiscovery`, UPnP's on a thread pool thread (`Searcher.cs`,
  `UpnpSearcher.cs`). Call `StartDiscovery` from `Task.Run` and pass every
  result to the dispatcher.
- Map: `await device.CreatePortMapAsync(new Mapping(Protocol.Tcp, port, port,
  3600, "cratedig"))`. `Mapping` has two constructors only: `(protocol,
  privatePort, publicPort)` and `(protocol, privatePort, publicPort,
  lifetime, description)`, the lifetime in seconds; 0 means the protocol's
  default (UPnP: until removed; NAT-PMP: 7200 seconds) (`Mapping.cs`).
- What comes back: NAT-PMP returns a new `Mapping` with the router's own
  `PublicPort` and `Lifetime` (`Pmp/Messages/Responses/ResponseMessage.cs`);
  UPnP returns the object passed in, so it tells nothing. For UPnP confirm
  with `GetSpecificMappingAsync(Protocol.Tcp, port)`.
- The outside address: `await device.GetExternalIPAsync()`, both protocols.
  NAT-PMP's is the one heard at discovery. A private address (`10/8`,
  `172.16/12`, `192.168/16`) or `100.64.0.0/10` means double NAT.
- **Mono.Nat never renews.** The shell renews with the same
  `CreatePortMapAsync` call at half the lifetime (every 30 minutes for 3600
  seconds; half of what NAT-PMP granted). `Mapping.Expiration` is computed
  on this PC and reads as expired at once for lifetime 0: do not use it.
- Routers that take only permanent leases answer UPnP error 725. Mono.Nat
  does not retry, and its `ErrorCode` enum has no 725: catch
  `MappingException`, test `(int)ex.ErrorCode == 725`, and map again with
  lifetime 0. Such a mapping stays if the app is killed; the next start maps
  the same port again, so it does no harm.
- Remove on Quit and when the switch goes off: `await
  device.DeletePortMapAsync(mapping)`, with a two-second limit so Quit never
  waits on a router.
- Failures: `MappingException` with `ErrorCode` and `ErrorText`
  (`Exceptions/MappingException.cs`); `ErrorCode.Unknown` (-9999) for a
  transport failure. UPnP 718 (`ConflictInMappingEntry`: another PC holds the
  port): choose another port from the range, as the Mac does when the router
  gives a different one, twice at most. NAT-PMP result 2 (not authorised) is
  "switched off in the router". Anything else is "could not open" with the
  number.
- **Every call needs the shell's own time limit.** A router that does not
  answer raises nothing, ever; and a NAT-PMP request that gets no reply may
  never complete (`PmpNatDevice.cs`, `SendMessageAsync`; read in the code,
  not run). Use `task.WaitAsync(TimeSpan.FromSeconds(10))` on each call, and
  the Mac's 20 seconds of patience for discovery, after which the status is
  "did not answer" or "through a VPN". A late `DeviceFound` still replaces
  it.
- The adapters are read once, at `StartDiscovery`. On
  `NetworkChange.NetworkAddressChanged` (waited to settle for a few
  seconds): `StopDiscovery`, forget the device, `StartDiscovery`, map again.
  The same on resume from sleep (`SystemEvents.PowerModeChanged`, `Resume`).
- No PCP, and nothing tells "not supported" from "switched off" when the
  router is silent: both read "did not answer", as on the Mac.
- Compared with the Mac: there `DNSServiceNATPortMappingCreate` discovers,
  renews, follows network changes and removes the mapping when the app ends
  in any way, and speaks PCP too. On Windows the shell does each of those
  itself, and a killed app leaves the mapping until its lease ends (one hour
  at most, except on a permanent-lease router). The statuses and the wording
  are the Mac's (`PortMapper.describe`), with "this Mac" as "this computer".
- `Core` holds a state machine fed with plain events (device found, mapped
  with port and lifetime, external address, error code, time passed, the
  default route's adapter), so the statuses are tested from recorded answers;
  `App` holds the thin part that calls Mono.Nat.
- Discovery opens UDP sockets in the shell's process: per local address, one
  on a free port and one bound to port 1900 in the multicast group
  `239.255.255.250` (`UpnpSearcher.cs`, lines 64 to 94), and one per gateway
  for NAT-PMP, sent to UDP 5351. Whether that makes Windows ask about
  `cratedig.exe` as well as the server is *To measure*, step 5. If it does,
  discovery by `NatUtility.Search(gatewayAddress, NatProtocol.Pmp)` plus
  Windows' own UPnP interface (`HNetCfg.NATUPnP`, which runs outside the
  process) is the way out.
- dep-vet (`nuget:Mono.Nat`): "ask". 1.8 million downloads, 12 years old,
  repo `mono/mono.nat`; "could not confirm where it comes from (no matching
  source repo or provenance)". Looked at by hand: the NuGet page's owners are
  the library's author and one other; version 3.0.4 is from 2022-10-19 and
  matches the repo's last tag `release-v3.0.4`; the package lists no
  dependencies; MIT. Recommended, pinned to 3.0.4; the tool's "ask" is the
  owner's to answer before W6 adds it.
  <https://www.nuget.org/packages/Mono.Nat/3.0.4>

**The firewall prompt.**
- Documented: an app that listens with no rule for it makes Windows ask; an
  administrator who answers Cancel gets block rules, "typically" one for TCP
  and one for UDP; a standard user gets block rules whatever they press;
  once rules exist Windows does not ask again until they are deleted; a block
  rule wins over an allow rule.
  <https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/windows-firewall/rules>
- Expected, not documented, so in *To measure*, step 4: the prompt names the
  process that owns the listening socket (the server, by its file
  description "cratedig server"), not the shell; a socket on `127.0.0.1`
  alone does not prompt; which profiles the rules that Allow and Cancel
  create cover on Windows 11 24H2, whose dialog has changed.
- A new network is Public by default on current Windows (from memory, not
  looked up; step 4 shows it as `CurrentProfileTypes`). If so, an allow rule
  for private networks only would leave many friends closed. The plan's
  "private networks only" is to be decided again once step 4 shows what
  Windows' own Allow creates: *recommendation*, the fix creates what Allow
  would have, no more.

**Reading the rules (expected to need no rights; step 4 confirms as a standard user).**
- `Type.GetTypeFromProgID("HNetCfg.FwPolicy2")`, `Activator.CreateInstance`,
  used through `dynamic`. The shell is not trimmed, so built-in COM interop
  is on. No interop package.
  <https://learn.microsoft.com/en-us/windows/win32/api/netfw/nn-netfw-inetfwpolicy2>
- `policy.CurrentProfileTypes`: a bit mask, possibly several: domain 1,
  private 2, public 4 (`NET_FW_PROFILE_TYPE2`).
  `policy.FirewallEnabled[profile]` and
  `policy.BlockAllInboundTraffic[profile]`, one profile at a time.
  <https://learn.microsoft.com/en-us/windows/win32/api/icftypes/ne-icftypes-net_fw_profile_type2>
- `foreach (dynamic rule in policy.Rules)`, keeping those with
  `rule.ApplicationName` equal to the server's path. How Windows stores that
  path is not documented: compare after
  `Environment.ExpandEnvironmentVariables` and `Path.GetFullPath`,
  `OrdinalIgnoreCase`. Then `rule.Enabled`, `rule.Direction` (1 in, 2 out),
  `rule.Action` (0 block, 1 allow), `rule.Profiles` (the mask above;
  `0x7fffffff` all), `rule.Protocol` (6 TCP, 17 UDP, 256 any),
  `rule.LocalPorts` (`*` or a list), `rule.Name`. The numbers for direction,
  action and protocol are the SDK's `icftypes.h` values, from memory: step 4
  prints them.
  <https://learn.microsoft.com/en-us/windows/win32/api/netfw/nn-netfw-inetfwrule>
- `App` turns each rule into a plain record; `Core` decides, for the current
  profiles: *blocked* (an enabled inbound block rule for the path on a
  current profile), *open* (no such block, and an enabled inbound allow rule
  for TCP or any protocol whose ports include the listening port), *not
  answered yet* (neither), *firewall off* (not enabled for the profile), and
  whether a current profile is public. Tested from recorded rule lists.
- The server's path is inside Velopack's `current\` folder (W4 lays it out).
  Velopack replaces `current\` in place, so the path, and with it the rule,
  stays across updates. The stub executable beside `current\` is not the one
  to name.
  <https://docs.velopack.io/integrating/overview>

**The fix: one UAC prompt.** (Superseded on 2026-12-10, see W6 above: the
app now elevates `netsh.exe` itself, once per command, and the rule is TCP on
the listening port only. What follows is the first design, kept for its
reasons.)
- Chosen: the shell starts itself elevated with one argument, and that copy
  does the work and exits: `Process.Start(new ProcessStartInfo(Environment.ProcessPath)
  { UseShellExecute = true, Verb = "runas", ArgumentList = { "--allow-server" } })`.
  A refused prompt is expected to throw `Win32Exception` with
  `NativeErrorCode` 1223 (`ERROR_CANCELLED`): say nothing changed.
- Why not an elevated `cmd.exe` or PowerShell: two commands in one prompt
  need a command line built from the install path, which holds the user's
  name; `cmd` expands `%` and splits on `&`, and an encoded PowerShell
  command from an unsigned app looks like what security software hunts for.
  The elevated copy needs no path passed in at all: it works out the
  server's path from its own folder (`AppContext.BaseDirectory`), which also
  holds when an administrator's account answers the prompt for a standard
  user (the elevated copy then runs as that other user, with another
  `%LOCALAPPDATA%`). The price: the prompt says the publisher is unknown, as
  SmartScreen already did.
- `--allow-server` is handled first in `Main`, before Velopack's startup,
  the single-instance mutex and any window. It runs `netsh.exe` (full path
  from `Environment.SystemDirectory`, `CreateNoWindow`) twice, directly, with
  no shell in between:
  1. `advfirewall firewall delete rule name=all dir=in program="<path>"`
     (every inbound rule for the program; no `profile=`, which would match
     only rules with exactly that list). Its exit code is ignored: "no rules
     match" is fine.
  2. `advfirewall firewall add rule name="cratedig server" dir=in
     action=allow program="<path>" protocol=TCP profile=<profiles>
     enable=yes`. No `localport`: the listening port can change (the router
     may give another), and the rule is already tied to the program.
  A Windows path cannot hold a quotation mark, so quoting the path is
  enough. Never name a rule `all`.
  <https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2008-R2-and-2008/dd734783(v=ws.10)>
- The elevated copy does nothing else, takes no other input, and shows no
  window. The shell waits for it to exit, then reads the rules again: what
  the rules now say is the result, not the exit code.
- Uninstalling leaves the rule behind (Velopack removes its folder and
  shortcuts only). Harmless: it names a path that no longer exists. Said in
  the install notes.
  <https://docs.velopack.io/integrating/uninstalling>

**At install time: not possible.** Velopack's `Setup.exe` is per user and
never elevated, and its hooks (`--veloapp-install` and the others) must show
no window and are ended after 30 seconds; they run as the user (not stated
in Velopack's pages, but nothing in a per-user install elevates). So nothing
can add a rule at install. The first prompt comes when the server first
listens, and the setup's sharing screen says so beforehand.
<https://docs.velopack.io/integrating/hooks>

### W7: desktop integration

**The app's identity (AppUserModelID).**
- One constant in `Core`, `cratedig.desktop`, used in four places that must
  agree: the process, the Start Menu shortcut, the registry entry, and
  `CreateToastNotifier`.
- Velopack does the first two (documented, from its source at tag 1.2.161):
  `vpk pack --aumid <id>` writes the id on the shortcuts it creates (default
  `velopack.<packId>`), and `VelopackApp.Build().Run()` calls
  `SetCurrentProcessExplicitAppUserModelID` with the same id; in the shell,
  `VelopackApp.Build().SetAppUserModelId(id)` names it explicitly. W8 passes
  `--aumid cratedig.desktop`.
  `src/lib-csharp/VelopackApp.cs` lines 69 to 74 and 191 to 194,
  `src/bins/src/windows/shortcuts.rs`,
  <https://docs.velopack.io/reference/cli/content/vpk-windows>
- The shell also calls `SetCurrentProcessExplicitAppUserModelID(id)`
  (`shell32.dll`) itself, first thing in `Main`, before any window: a build
  run from a folder, not installed, may have no Velopack id to set.
  <https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-setcurrentprocessexplicitappusermodelid>
- At each start the shell writes `HKCU\Software\Classes\AppUserModelId\cratedig.desktop`
  with `DisplayName` = `cratedig` and `IconUri` = the full path of a PNG in
  the app's folder. That gives toasts their name and icon, and, by what the
  Windows Community Toolkit's source says of the same entry, lets toasts
  show with no shortcut at all (a build run from a folder). Microsoft's page
  lists the values and not which are required: *To measure*, step 6. Removed
  in Velopack's uninstall hook.
  <https://github.com/MicrosoftDocs/windows-dev-docs/blob/docs/hub/apps/develop/notifications/app-notifications/send-local-toast-other-apps.md>

**Toasts: the WinRT API, no package.**
- `Windows.UI.Notifications` and `Windows.Data.Xml.Dom`, from the target
  framework's projection:
  `var notifier = ToastNotificationManager.CreateToastNotifier(id);`
  `var xml = new XmlDocument(); xml.LoadXml(text);`
  `var toast = new ToastNotification(xml) { Tag = ..., Group = note.thread };`
  `toast.Activated += ...; notifier.Show(toast);`
  Always the overload with the id: the one without is for packaged apps.
- The XML: `<toast launch="{opens}"><visual><binding
  template="ToastGeneric"><text>{title}</text><text>{body}</text></binding></visual></toast>`,
  built with `XmlDocument`'s own node methods or with every value escaped
  (`SecurityElement.Escape`): a title holds a Soulseek user's name.
- A click: `toast.Activated` (`TypedEventHandler<ToastNotification,
  object>`); assume it is raised off the UI thread and pass to the
  dispatcher. What it opens is kept in a dictionary by `Tag`, not read back
  from the event. The shell keeps a reference to each toast it has shown
  until it is clicked, dismissed (`Dismissed`) or removed, so its events are
  not lost to garbage collection.
  <https://learn.microsoft.com/en-us/uwp/api/windows.ui.notifications.toastnotification.activated>
- What a click does once the banner has gone and the toast sits in the
  notification centre is not documented for an app with no COM activator:
  *To measure*, step 6. If `Activated` is not raised there, the fix is
  protocol activation, not a COM server: `<toast activationType="protocol"
  launch="cratedig://open/downloads">`, with `cratedig` registered under
  `HKCU\Software\Classes\cratedig` (`URL Protocol`, `shell\open\command` =
  the app with `"%1"`). Windows then starts a second copy, which hands the
  address to the first over the single-instance pipe and exits. The first
  takes only `cratedig://open/` followed by one of a fixed list of sections,
  since any web page can ask a browser to open such an address.
- On Quit: `ToastNotificationManager.History.Clear(id)`, so no toast is left
  that nothing answers. When the window comes to the front:
  `History.RemoveGroup(group, id)` for what it now shows.
  <https://learn.microsoft.com/en-us/uwp/api/windows.ui.notifications.toastnotificationhistory>
- Allowed or not, for the page's `notifications` request and
  `cratedigNotifications`: `notifier.Setting == NotificationSetting.Enabled`.
  The other values (`DisabledForApplication`, `DisabledForUser`,
  `DisabledByGroupPolicy`, `DisabledByManifest`) all mean no. Read each time
  it is asked, inside a `try`: any exception means no. Windows asks no
  permission question, so the Mac's "asked once" logic has no counterpart;
  a new app is allowed until the user switches it off.
  <https://learn.microsoft.com/en-us/uwp/api/windows.ui.notifications.notificationsetting>
- Do not disturb (Focus Assist): Windows keeps the toast for the
  notification centre and shows no banner; `Setting` still reads `Enabled`
  (expected; step 6 checks it). The shell does nothing about it, as the Mac
  does nothing about Focus. (`SHQueryUserNotificationState` can tell, should
  it ever matter.)
- Settings' General opens `ms-settings:notifications` (the list of apps;
  cratedig appears there after its first toast).
- The rest is the Mac's, moved to `Core` as it is: `Notifier.notes`, `Note`'s
  titles and bodies, `PageLimit`, `fromPage`, "nothing while someone is
  looking".
- Not taken: `Microsoft.Toolkit.Uwp.Notifications` (7.1.3, its repo
  archived), `CommunityToolkit.WinUI.Notifications`, and the Windows App
  SDK's `AppNotificationManager` (a second runtime). None vetted, since none
  is added.

**The unread count.**
- `window.TaskbarItemInfo = new TaskbarItemInfo { Overlay = image,
  Description = "3 unread messages" }`; `Overlay = null` for none. It is
  `ITaskbarList3::SetOverlayIcon` underneath.
- The image: a 16 by 16 unit `DrawingVisual` (a filled circle, the text
  from `DockBadge.label`, "99+" at most) rendered into a
  `RenderTargetBitmap` at the window's DPI and frozen (`Freeze()`).
- Limits (documented): it needs a taskbar button, so it shows only while the
  window exists, minimised included; Windows 10's small taskbar buttons hide
  it. So the count also goes in the notification area icon's tooltip
  (`NotifyIcon.Text`, 127 characters at most).
  <https://learn.microsoft.com/en-us/dotnet/api/system.windows.shell.taskbariteminfo.overlay>,
  <https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-itaskbarlist3-setoverlayicon>
- Badge notifications (`BadgeUpdateManager`) are not used: Microsoft's page
  says nothing of apps without a package identity, and the overlay needs no
  identity at all.
  <https://learn.microsoft.com/en-us/windows/apps/develop/notifications/badges>
- Flashing: `FlashWindowEx` (`user32.dll`) with `FLASHWINFO { cbSize, hwnd,
  dwFlags = FLASHW_TRAY (2) | FLASHW_TIMERNOFG (12), uCount = 3 }`.
  <https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-flashwinfo>

**Keeping the PC awake: a power request.**
- Chosen: `PowerCreateRequest` and `PowerSetRequest`, not
  `SetThreadExecutionState`. The request is a handle that any thread may set
  and clear, and it carries a reason that `powercfg /requests` shows;
  `SetThreadExecutionState` belongs to the thread that called it and gives no
  reason.
- `kernel32.dll`: `PowerCreateRequest(ref REASON_CONTEXT)` with `Version = 0`
  (`POWER_REQUEST_CONTEXT_VERSION`), `Flags = 1`
  (`POWER_REQUEST_CONTEXT_SIMPLE_STRING`), `SimpleReasonString =
  "Transferring files"`; `PowerSetRequest(handle, 1)` and
  `PowerClearRequest(handle, 1)` (`PowerRequestSystemRequired`; 0 is the
  display, not asked for); `CloseHandle` on exit. One handle for the app's
  life, set and cleared as `KeepAwake.moving` changes, with a flag so it is
  set once. The numbers are `winnt.h`'s, from memory: the builder checks
  them against the header.
  <https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-powersetrequest>
- Limits (documented): the lid, the power button and Sleep in the Start menu
  still sleep the PC; on a Modern Standby PC on battery the request ends
  five minutes after the sleep timeout. As on the Mac: only idle sleep is
  held off.
- `powercfg /requests` needs an administrator's prompt; the request is
  expected under SYSTEM with the shell's executable and the reason (step
  10).

**Show in folder.**
- Chosen: `SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _)`, then
  `SHOpenFolderAndSelectItems(pidl, 0, null, 0)`, then `ILFree(pidl)`
  (`shell32.dll`). With no items named, Windows opens the item's parent with
  the item selected (documented). Called on the UI thread, which WPF has
  already set up for COM.
  <https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shopenfolderandselectitems>
- Not `explorer.exe /select,<path>`: Explorer splits its arguments on
  commas, so a file named `Artist, The - Song.flac` depends on quoting that
  Microsoft does not document. The function takes an item id, not text, so
  commas, spaces and `&` need nothing.
- When the file has gone: the same call on its folder, which selects the
  folder in its own parent. Nothing is ever opened, so the rule "only shown"
  holds without `ShellExecute`. This differs from the Mac, which opens the
  folder.
- Paths: `Path.GetFullPath` first, and no `\\?\` prefix. Whether an item
  past 260 characters parses is not documented ("the shell and the file
  system have different requirements"): *To measure*, step 8. When
  `SHParseDisplayName` fails, try the folder, then its parents, and stop at
  the downloads folder.
  <https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation>
- The path checks are the Mac's `ShowInFinder.target`, in `Core`, with "a
  path that is absolute" meaning `Path.IsPathFullyQualified`.

**Dragging a download out, and the guard.**
- The page stays as it is: on a press on a name it posts `{ action:
  'dragFile', path }` and prevents its own selection.
- The shell, on that message: check the path as `FileDrag.file` does (an
  existing file, inside the downloads folder, links resolved); check the
  left button is still down with `GetAsyncKeyState(VK_LBUTTON /* 0x01 */) &
  0x8000` (measured: WPF's `Mouse.LeftButton` reads Released here); then, on
  the dispatcher, `DragDrop.DoDragDrop(webView, new
  DataObject(DataFormats.FileDrop, new[] { path }),
  DragDropEffects.Copy)`. Copy only: Explorer must never move a download
  out. The call returns when the button is released. There is no "armed
  until the mouse moves" step as on the Mac: a press with no movement ends
  as a drop on the page, which the guard makes a no-op.
- The problem: the drag starts over the web view, the web view is a drop
  target, and the page lights its Convert drop target for any drag that
  carries files; a drop there would send the download to Convert.
- The guard, in the shell alone, in two layers:
  1. Around the call: `webView.AllowExternalDrop = false` before
     `DoDragDrop`, and back to `true` in a `finally`. The page should then
     see no `dragenter`, show no drop target, and get no drop. The property
     is documented as settable; that it takes effect for a drag that begins
     in the same turn is *to measure*, step 7.
     <https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.wpf.webview2.allowexternaldrop>
  2. Whatever layer 1 does: the shell remembers the dragged path and when
     `DoDragDrop` returned, and drops a `dropFiles` message that arrives
     during the call or within two seconds after it and names that path. A
     download can then never be registered for conversion by its own drag.
- If step 7 shows that layer 1 does not hold, the page takes over the look,
  with no new message: it already knows when it asked for a drag. In
  `desktopApp.js`, `pressOnFileName` sets a flag; while it is set,
  `carriesFiles` answers false for showing the target and for the drop, and
  `dragover` still prevents the default with `dropEffect = 'none'`, so the
  web view does not open the file. The flag clears at the next `mousedown`,
  or `mousemove` with no button down, or `drop`. Layer 2 stays.
- What each side does, in short: the page says which file a press is on,
  and nothing else changes; the shell alone decides whether a drag starts,
  keeps its own drag from reaching the page, and refuses its own file back.

**Media keys and Windows' media overlay.**
- Measured in W0: the page's Media Session gets the keys inside WebView2.
  In Chromium that is its link to Windows' media controls
  (`SystemMediaTransportControls`), and the same link carries
  `navigator.mediaSession.metadata` (title, artist, artwork) to the overlay
  and to the media tile in quick settings. So nothing should be needed from
  the shell, and the shell does not offer `nowPlaying`.
- Not documented by Microsoft for WebView2, so *to measure*, step 9: that
  the overlay shows the track, and under which name and icon. A related open
  report has WebView2's sound listed as "Microsoft Edge WebView2" in the
  volume mixer, not as the host app
  (<https://github.com/MicrosoftEdge/WebView2Feedback/issues/2236>).
- If the name is wrong, it is left: the track and its controls are what
  matter. The way to own it would be the shell's own controls
  (`SystemMediaTransportControlsInterop.GetForWindow`) with Chromium's
  switched off (`--disable-features=HardwareMediaKeyHandling` in
  `AdditionalBrowserArguments`, a flag named in WebView2's feedback issue
  350, not in its documentation) and the shell offering `nowPlaying`: a
  slice of its own, not W7.

**The notification area icon.**
- A new icon goes in the overflow (the arrow by the clock), and an app
  cannot move itself out; only the user can, by dragging it or in Settings,
  Personalisation, Taskbar, *Other system tray icons*. Microsoft's page
  says so for Windows 7; Windows 11 behaves the same as far as is known.
  <https://learn.microsoft.com/en-us/windows/win32/shell/notification-area>
- The once-only notice: the first time the window is closed with the app
  still running, one toast through the path above: "cratedig is still
  running", "Find it under the arrow next to the clock. Quit from there."
  Sent even though the user was looking at the window a moment ago. A flag
  in `desktop.json` (`trayNoticeShown`) keeps it to once. Where
  notifications are off, nothing is shown and the flag is still set.
- Whether the app stays there is the user's choice: Settings' General,
  "Keep running in the notification area when the window is closed"
  (`keepRunning` in `desktop.json`; on when the file has no value). It is
  kept as it is chosen, not with Apply, as the appearance is. Turned off,
  closing the window goes through Quit: the server is stopped, then the
  app ends, and the notice above is not sent. The icon stays while the app
  runs either way. Minimizing still goes to the taskbar, and the app does
  not start with Windows: neither is built.
- Windows remembers where the user put the icon by the icon's GUID, or,
  for an icon without one (`NotifyIcon` sets none), by a guess from the
  executable's path and the icon's id. The path stays across updates, so
  the choice should too: *to measure* in W8's update check, not before.
  <https://devblogs.microsoft.com/oldnewthing/20171027-00/?p=97296>
- `NotifyIcon.Text` is 127 characters at most and throws beyond; set
  `Visible = false` and `Dispose()` on Quit, so no dead icon stays behind.
  <https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.notifyicon.text>

**Start at sign-in: not built.**
- The Mac app has none today (no login item anywhere in `macos/`), and the
  plan's non-goals leave it out on Windows too.
- For when it is wanted: a value under
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, named `cratedig`,
  holding the quoted path of the app and an argument that starts it with no
  window; written and removed by a switch in Settings, and removed in
  Velopack's uninstall hook. Windows lists it under Startup apps, where the
  user can switch it off without the app knowing.
  <https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys>
- Not Velopack's own way: `vpk pack --shortcuts` takes `Startup` (a
  shortcut in the Startup folder, kept across updates), but the set is fixed
  when the package is built, so it cannot follow a setting.
  `src/lib-csharp/Windows/Shortcuts.cs`, lines 19 to 48, at tag 1.2.161.

### To measure on the VM

Each step says what to do and what to look for. The results go into the
notes above, in place of "to measure".

1. **Nicotine+'s file.** Install Nicotine+ 3.3.11, sign in with the test
   account, share one folder whose name has a space and an apostrophe, quit.
   `Get-Content "$env:APPDATA\nicotine\config\config" | Select-String
   '^(login|shared) ='`. Look for: the file is there; `shared` reads
   `[('name', 'C:\\...')]` with doubled backslashes. Do not print `passw`.
2. **OneDrive.** Sign the VM in to a OneDrive account, and put three audio
   files in a folder in it: one "Always keep on this device", one opened
   once (on this device), one "Free up space" (cloud only). Then in
   PowerShell 7 (an ordinary process, as the server is):
   `Get-ChildItem Env:OneDrive*`;
   `'{0:X}' -f [int][IO.File]::GetAttributes($path)` for the OneDrive folder,
   the subfolder and each file. Look for: bit `0x400` (reparse point) on
   any of them, and which of `0x1000`, `0x40000`, `0x80000`, `0x100000`,
   `0x400000` mark the cloud-only file. Then share the folder in the app
   and read the scan's log line ("Scan found ... files"): 0, 2 or 3 files;
   and whether the cloud-only file's icon in Explorer turned to "on this
   device" (the scan downloaded it).
3. **The dark title bar on Windows 10** (only if a Windows 10 machine is at
   hand): Appearance set to Dark; the title bar of the window and of
   Settings is dark.
4. **The firewall.** With no rule for the server
   (`netsh advfirewall firewall show rule name=all dir=in | Select-String
   -Context 0,12 slskd`), start the app as an administrator account:
   - Look for one prompt, its name ("cratedig server"), and no prompt before
     an account is set (only `127.0.0.1` listening).
   - Press Cancel. In PowerShell, not elevated:
     `$p = New-Object -ComObject HNetCfg.FwPolicy2; $p.CurrentProfileTypes;
     $p.Rules | Where-Object { $_.ApplicationName -like '*slskd.exe' } |
     Format-List Name, ApplicationName, Enabled, Direction, Action, Profiles,
     Protocol, LocalPorts`. Look for: the rules read without elevation; how
     many, their `Action` (0), `Profiles`, `Protocol`, and how
     `ApplicationName` is written (case, any `%...%`).
   - Delete them from an elevated prompt (`netsh advfirewall firewall delete
     rule name=all dir=in program="<path>"`), start again, press Allow, and
     list again: which `Profiles` and protocols Allow creates. That decides
     `profile=` in the fix.
   - The same once as a standard user account: the rules after either
     button, and that the list still reads.
   - The fix: with block rules in place, press the button in Settings; one
     UAC prompt; the list shows no block rule and one allow rule; refusing
     UAC changes nothing and says so.
5. **Port mapping's sockets.** With no rule for `cratedig.exe`, switch the
   router port on. Look for: a second firewall prompt, naming cratedig
   itself. Then the status reaches "did not answer" after 20 seconds, and a
   VPN on the VM turns it into "through a VPN".
6. **Toasts.** (a) From a build run from a folder, with no shortcut: a toast
   shows, with the name cratedig and its icon. (b) Installed: the same, and
   Settings, System, Notifications lists cratedig once. (c) Click the
   banner: the right page opens. (d) Let a banner time out, open the
   notification centre, click it there: does the page open (`Activated`
   raised), does the window only come forward, or nothing? (e) Switch
   cratedig off in Settings, Notifications: `Setting` reads
   `DisabledForUser`, and the page shows its own toasts again. (f) With Do
   not disturb on: no banner, the toast in the notification centre,
   `Setting` still `Enabled`. (g) Quit: the notification centre holds no
   cratedig toast.
7. **The drag guard.** Drag a finished download's name out and back over
   the window: the Convert drop target must not show. Drop it on the
   window: Convert must list nothing new. Drag it to the desktop: one copy,
   the download still in place. Then drag a file from Explorer onto the
   window: the drop target shows and Convert takes it (the guard has been
   lifted again).
8. **Show in folder.** On files named `a, b & c (1).flac`, one with two
   spaces in a row, one at a full path over 260 characters (made with
   `New-Item` under PowerShell 7), and one deleted since: the file is
   selected in Explorer; for the long path, which folder opens; for the
   deleted one, its folder is selected.
9. **The media overlay.** Play a track, press a volume key and open quick
   settings: look for the track's title, artist and artwork, working
   previous, play and next, and the name and icon the tile carries
   (cratedig, "Microsoft Edge WebView2", or none). Over remote desktop the
   keys may not pass through: use the tile's buttons there.
10. **Keeping awake.** In an elevated prompt, `powercfg /requests` while a
    file downloads and again when nothing moves: `cratedig.exe` with
    "Transferring files" under SYSTEM, then gone.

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
8. ~~**Mono.Nat is not actively released**~~ Gone: Mono.Nat was dropped in
   W6, for Windows' own UPnP service and NAT-PMP in the app's own code (*W6,
   as built*).
9. **The update feed has no signature of its own** (see *Installer and
   updates*).
10. **WebView2 runtime updates** come with Windows and Edge, not with the
    app: a page bug can appear without a release. The page is tested against
    Chromium in CI already.
11. **Packing for Windows on Linux** is supported by Velopack in one sentence
    of its docs, with no Windows example. What may differ from a pack on
    Windows: `Setup.exe`'s icon and version details, the check that the app
    calls `VelopackApp` (`--skipVeloAppCheck` exists) on a single-file app.
    L4 checks these first. Fallback: `vpk` in the VM (a .NET SDK there), or
    the pack alone on a Windows runner. *Checked in L4: none differs.*
    `Setup.exe` packed on Linux carries the app's icon and its version
    details, and `vpk` found `VelopackApp.Run()` in the single-file app's
    `Main` (*L4, as built*).
12. **The update feed reads the newest 10 releases only.** Ten releases in a
    row without Windows files, or ten pre-releases, would hide every Windows
    update. Kept away by releasing both platforms each time and keeping
    trials as drafts, which the app does not see.
13. **The VM shares the build host's memory and processors.** A build and a
    VM run together slow both; a VM left running takes from the host's other
    work. `bin/try-windows` does not start or stop the VM: that stays a
    person's step, and the end of every test session.
14. **One machine builds each half of a release.** Whoever controls the build
    host controls the Windows release, as the owner's Mac does the Mac's; and
    the feed has no signature of its own (risk 9). The same trust as the Mac
    release, not less.
15. **rbx-sdk's own Windows build** of a tag may be gone (CI artifacts expire)
    when a release needs it. The fallback is a build in the VM (*The tempo
    helper from Linux*).

## Open questions

Ranked by how much they change the plan; each with a recommendation.

1. **When to start.** *Settled, then overtaken by choice.* The
   recommendation was W0 to W3 at once and the shell (W4 on) after the Mac's
   first release. The shell was built earlier, by choice: W4 to W7 were
   merged on 2026-12-07, before any Mac release. Releases still wait for the
   Mac's (W8).
2. **One release for both platforms, with one version number?**
   *Recommendation:* yes. One `desktop-v*` tag, one GitHub Release with the
   `.dmg`, `appcast.xml` and Velopack's files, built on two machines, put
   together as a draft and published when both are in (*Releasing*).
   Separate releases would let a Windows release become the *latest* and
   break the Mac's update feed.
3. **Signing.** *Decided by the owner on 2026-12-12: apply to the SignPath
   Foundation now*; releases stay unsigned (SmartScreen's "Run anyway")
   until the project is accepted, and the Windows release build then moves
   to a workflow on GitHub-hosted runners. What the Foundation asks of a
   project, read on its terms page that day: an OSI licence for every
   component, no proprietary part, a verifiable automated build, manual
   approval of each signing, metadata (product name and version) set in each
   binary, a published *Code signing policy* (the attribution line, the
   team's roles, a privacy statement), multi-factor sign-in for the team,
   and a verifiable reputation for executables. The certificate names
   SignPath Foundation as the publisher, not cratedig. The application form
   is at <https://signpath.org/apply>. Applied on 2026-12-15 and refused the
   same day: the Foundation looks for public signs of trust (stars, forks,
   contributors, articles, independent discussion, sustained activity) and
   found too few. It welcomes a new application once the project is more
   widely known. Until then releases stay unsigned, with SmartScreen's "Run
   anyway". SignPath's paid subscription, a bought certificate and other
   paid signing are the owner's call, as anything that costs money is. The
   question was:
   Unsigned with "Run anyway", or apply to the SignPath
   Foundation? *Recommendation:* unsigned for the first friends; apply
   before handing the app to anyone who is not a friend (the Foundation signs
   only builds with no closed components, which the tempo helper no longer
   is, its source being public). The Foundation signs only what GitHub-hosted
   runners built, so signing would move the Windows release build back to a
   workflow, with the build host for everything before it. A certificate of
   the owner's own works from the build host (osslsigncode) but costs money
   every year: the owner's call.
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
   Mac: in releases while its source is offered at the pinned tag (decided
   item 5).
10. **Which Windows build of the helper.** *Decided by the owner on
    2026-12-12: rbx-sdk's own build of the pinned tag*, checked against its
    `.sha256` and its version line run on Windows (`bin/build-rbx-analyze
    --prebuilt`). Its CI artifact for a tag expires after 90 days, so a
    later release may need it built again there. The question was: rbx-sdk's own build of the tag,
    run in the VM to check it; a build in the VM; or a cross build on Linux
    with cargo-xwin. *Recommendation:* rbx-sdk's own, as the Mac's release
    may take it, so the file shipped is the one rbx-sdk built and checked; a
    build in the VM when it is missing (*The tempo helper from Linux*).
11. **A release for one platform only.** *Decided by the owner on
    2026-12-12: every release carries both platforms*, as recommended;
    `bin/release-windows` refuses a draft without the Mac's half. The
    question was: A fix only Windows needs still has
    to keep the Mac's feed: the new release must carry an `appcast.xml`, the
    previous one again, or it becomes the latest with none. *Recommendation:*
    every release carries both platforms, rebuilt from the same tag, even when
    one has not changed; Sparkle and Velopack both offer it as an update, so
    the notes say which platform it is for.
12. **Shortcuts.** *Decided by the owner on 2026-12-12: the Start menu
    only.* Velopack puts a shortcut on the desktop and in the Start menu
    unless told otherwise; `bin/publish-windows` passes `--shortcuts
    StartMenuRoot`, as the Mac app adds nothing to the Dock by itself.

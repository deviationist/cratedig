# cratedig for Windows

The Windows app: a window around WebView2 that starts the cratedig server as
its child and shows its web UI, logged in. The plan, and what each slice
adds, is `docs/plans/windows-app.md`. The Mac app it follows is in `macos/`.

## Layout

| Folder | What |
|---|---|
| `Core/` | The logic, with no Windows API in it: `desktop.json` and every Settings choice as the server reads it, the folder rules for sharing and downloads, the Nicotine+ reader, the port checks, the page's messages and navigation rules, the status banner, the router port's state machine and the firewall decision with their wording, the debug bridge, and what decides about notifications, the taskbar number, keeping the PC awake and dragging a download out. Builds and runs on any OS. |
| `App/` | The app itself (`cratedig.exe`): WPF with WebView2, the first-run setup (`Setup*.cs`) and Settings (`Settings*.cs`), WinForms for the notification area icon, the server's job object, toasts and the other Win32 and WinRT calls. Builds anywhere, runs on Windows 10 and 11 (x64). |
| `Tests/` | xUnit tests for `Core`, run on any OS. |
| `Smoke/` | The smoke run CI does on a Windows runner (`.github/workflows/windows.yml`). |
| `app.manifest` | Long paths, per-monitor DPI, Windows 10 and 11. |

## Build

Needs the .NET 10 SDK and Node.js (for the web UI). On Windows, run it in
Git Bash.

```sh
dotnet test windows/Tests
bin/build-windows --skip-tests --ffmpeg <folder> \
  --rbx-analyze <rbx-analyze-<version>-x86_64-pc-windows-msvc.exe>
```

`--rbx-analyze` adds the tempo helper, so downloads get their BPM: rbx-sdk's
Windows build, its `.sha256` beside it (`docs/tempo-helper.md`). Its licence
notices come from a folder `bin/build-rbx-analyze` wrote for another target of
the same tag: `dist/macos/rbx/<target>` when there is one, or
`--rbx-notices <folder>`. Without the helper the app works, with no BPM.

`--ffmpeg` takes a folder as `bin/build-ffmpeg-windows` makes it (on Linux),
or the `ffmpeg-windows` artifact of `.github/workflows/ffmpeg-windows.yml`.
Without it, the script downloads that artifact from the latest successful run
with `gh`. The app lands in `dist/windows/cratedig/`, zipped beside it as
`dist/windows/cratedig-win-x64.zip`:

```
cratedig/
  cratedig.exe        the app, with its .NET runtime inside
  server/slskd.exe    the server, with the web UI
  ffmpeg/             ffmpeg.exe, ffprobe.exe and their licences
  rbx/                rbx-analyze.exe, the tempo helper, with its licences
                      (only with --rbx-analyze)
  LICENSE, NOTICE
```

## Run

Unzip it anywhere on a Windows PC and run `cratedig.exe`. Nothing else is
installed; WebView2's runtime comes with Windows 10 and 11. The app keeps:

- `%APPDATA%\cratedig\`: `desktop.json`, the server's settings, database and
  logs (`logs\`, with the app's own `cratedig-shell.log`), partial downloads.
- `%LOCALAPPDATA%\cratedig\WebView2\`: the window's browser data.
- `Downloads\cratedig\`: finished downloads.

The window is logged in to the server by the app, and stays so: when the
server stops accepting the window's login (it lasts seven days, and a clock
that is set can end it early), the page asks the app, which logs it in again
without loading the page again. The server's own login form is never shown.
`cratedig-shell.log` says when that happens ("the page asked for a new
login").

The first run opens the setup: sign in to Soulseek or create an account, then
choose what to share. Settings (Ctrl+comma, the page's menu, or the
notification area icon's menu) changes any of it later, and the rest: where
downloads go, conversion, speed, appearance, and the filter search results
open with (General, *Default search filter*: images hidden, as the desktop
preset has it, until changed; left empty, results open unfiltered).

Closing the window leaves cratedig running in the notification area, so
downloads, uploads and watched searches carry on. Quit from the icon's menu
stops the server too. Settings' General has "Keep running in the
notification area when the window is closed": turned off, closing the
window quits cratedig as Quit does. It is on unless turned off
(`keepRunning` in `desktop.json`).

While nobody is looking at the window, a finished download, a private
message and Soulseek signing the app out each show as a Windows
notification, and a click opens the page it is about. They are switched off
in Windows' Settings, System, Notifications. The taskbar button carries the
number of unread private messages, and the PC is kept from sleeping on its
own while a file transfers (`powercfg /requests`, from an administrator's
prompt, lists it).

The icon's menu also says whether other people can connect: a line for the
router port (cratedig asks the router to open Soulseek's port with UPnP or
NAT-PMP, and closes it on Quit) and one for Windows Firewall. *Network…*
shows both in full, with a button that allows the server through the
firewall after one administrator prompt.

### For testing

| Variable | What |
|---|---|
| `CRATEDIG_DEBUG_PORT` | Starts the debug bridge on `127.0.0.1` at that port, with its token in `debug-token` in the app's folder: the Mac's endpoints, plus `GET /server`, `GET /desktop` (the app's identity, notifications, keeping awake, the unread count), `GET /connectivity` (the router port and Windows Firewall), `GET` and `POST /setup` and `/settings`, and `POST /quit`. `POST /notify` with `downloads`, `message`, `signedout` or `running` sends that notification as if it had happened. WebView2's DevTools Protocol opens on the next port (or `CRATEDIG_DEVTOOLS_PORT`). |
| `APPDATA`, `LOCALAPPDATA` | Folders of a test's own, in place of the user's. |
| `CRATEDIG_HOME` | The app's folder, in place of `%APPDATA%\cratedig`. |
| `SLSKD_DOWNLOADS_DIR` | Where downloads go, in place of `Downloads\cratedig`. |

The app must run in the signed-in desktop session: one started from an SSH
session has no desktop to draw on.

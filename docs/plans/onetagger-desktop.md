# Plan: OneTagger in the desktop apps

Status: **idea, not started** (written 2026-12-10). Slug `onetagger-desktop`.
Base branch: `main`. Today OneTagger works only where it runs as a service of
its own and cratedig is pointed at it (`integrations.onetagger`, see
[`docs/config.md`](../config.md) → *OneTagger*). The Mac and Windows apps
leave it off, and nothing in them can turn it on
([`desktop-app-plan.md`](../desktop-app-plan.md) → *Which feature goes where*).

## Goal

On the Mac (Apple silicon and Intel) and on Windows, the OneTagger button
beside a finished download opens that file in OneTagger's Tag Editor, in a
window of the app, with nothing to install or set up. Saving tags writes the
file in the downloads folder, where cratedig plays, converts and sends it
from.

## What OneTagger already offers

OneTagger is one program with two ways to run:

- **As an app:** it starts its HTTP and WebSocket server on `127.0.0.1` and
  opens its own window on it.
- **As a server** (`--server`): the same server, no window. `--expose`
  listens on every address instead of loopback; `--path` is the folder it
  starts on.

The port is fixed (36913, a constant in `onetagger-shared`). The fork
([deviationist/onetagger](https://github.com/deviationist/onetagger)), which
cratedig already needs for opening a file by address, keeps file access
inside `--path`. Its CI builds Linux, Windows and macOS binaries. It is GPL-3.0.

## Options

1. **The app runs the fork as a server, and shows it in a window of its own
   (recommended).** The Mac and Windows shells start OneTagger the first time
   it is asked for (not at launch), as a child process like the server:
   `--server --path <downloads>`, on loopback. The row's button opens the
   Tag Editor address in a second shell window (`WKWebView`, WebView2), and
   later opens reuse that window. OneTagger stops when the app quits. The
   profile sets `integrations.onetagger` itself (`enabled`, `url` with the
   port it got, `downloads` unset because both see the same paths).
2. **The friend installs OneTagger, and cratedig opens it.** Less to ship,
   but the upstream app cannot open a file by address, the friend has to
   install and start a second program, and it does not meet the goal
   (nothing to set up).
3. **Start OneTagger as an app (its own window) with the file as an
   argument.** Needs a fork change to take a file at start, and a second
   start finds the port already taken, so a later file needs the running
   instance told instead. Option 1 has neither problem.

## Work in the fork (before cratedig can use it)

1. **Refuse other callers.** The server checks no `Origin` on `/ws`, and
   browsers let any web page open a WebSocket to `127.0.0.1`. A page
   visited in the friend's browser could then drive OneTagger and write or
   rename files in the downloads folder. The fork needs a token per launch
   (given by the shell, carried in the address the window opens), required
   on `/ws` and on the HTTP routes, and a `Host` check against DNS
   rebinding.
2. **A port chosen at start** (`--port`, `0` for any free one, the port
   printed on standard output for the shell to read), so a OneTagger the
   friend runs themselves, or a second cratedig user, does not collide.
   To check first: Spotify sign-in in Auto Tag returns to a fixed loopback
   address on 36913; with another port it may need 36913 kept when free.
3. **Release builds** cratedig can take: macOS `aarch64` and `x86_64`,
   Windows `x64`, from a tagged release, with checksums. `bin/build-macos`
   and `bin/build-windows` take them like `rbx-analyze` (`--onetagger
   <path>`), and refuse a build from an untagged run.

## Work in cratedig

1. **The desktop profile** offers OneTagger: on when the binary is bundled,
   with an on/off under Settings.
2. **The shells:** start and stop the child process, read its port, pass the
   token, open the second window, and route the row button's address there
   instead of to the default browser. On the Mac the binary is signed inside
   the app bundle with the rest; on Windows it sits beside the server.
3. **Notices:** ship OneTagger's license text and point to the fork's
   source, as GPL-3.0 asks of a shipped binary. GPL-3.0 and AGPL-3.0 can be
   combined (section 13 of each).
4. **Tests:** the profile switch, the shell's start, stop and restart of the
   child, and a check that a request without the token is refused.

## To find out before building

1. The size the binary adds to each download.
2. How much memory it uses while open, and whether to stop it when its
   window closes.
3. Whether its Auto Tag and audio features work unchanged with the
   downloads folder as `--path`.

# Plan: Send, a finished download sent on to a destination (Rekordbox first)

Status: **phase 1 (core and folder connector) done**, in `main` since
2026-12-09 (pull requests 296 and 297: the write probe for readiness, and a
resumed send removing its own `.partial`). Later phases (*Waits*, below) are
not started. The Rekordbox connector stays parked until rbx-sdk can write a
library and its command-line tool is ready for use. Slug `send`. Base branch: `main`. What
phase 1 ships and what waits: *Phase 1* below. The user docs are
[`docs/send.md`](../send.md), which is the home of every option, state and
route that has shipped; where this plan and that page differ, the page is
right.

## Phase 1: the core and the `folder` connector

**Shipped** (slices C0, A, K and W below):

- The core: the `Sends` table (migration `Z2026_12_09_SendsMigration`), one
  worker per destination, the states, retries (1, 5, 30, 120 minutes),
  waiting at no cost, cancel, send again, restart recovery, pruning with the
  download, `on_completion` per destination, the conversion first through the
  conversion service (`ConversionService.ConvertCopyAsync`, sharing its one
  ffmpeg slot), and the API under `/api/v0/send`.
- Connectors as **adapters behind one interface** (`ISendConnector`), found in
  a registry keyed by kind (`SendConnectors`, filled from dependency
  injection). A destination names its connector and carries a `settings`
  block that the connector validates itself; the core holds no
  connector-specific logic. Each connector reports its capabilities, and the
  dialog shows only the choices that apply.
- The `folder` connector, inside the server, so it works in Docker with the
  folder mounted.
- The web UI: the Send button for a selection, the row's paper plane and its
  states, the Send dialog, the `sends` on each downloads row.
- Options under `transfers.send` (`enabled`, `destinations`, `folders_line` /
  `SLSKD_SEND_FOLDERS`); the desktop preset turns `enabled` on.

**Added in phase 1** (decided 2026-12-09, beyond the plan below):

1. **A name per file** in the Send dialog: each file can be renamed before it
   goes, the extension kept (the field edits the stem; the extension is shown
   beside it and cannot change). The default is the file's own name. Programs
   that watch a folder often match on file names when the tags are thin. With
   a conversion first, the name keeps the chosen stem and takes the converted
   file's extension.
2. **Copy or move, per destination**, with a per-send choice in the dialog.
   The `folder` connector defaults to copy. Move is copy, check, then remove
   the download's file through the file service, so it works across disks and
   never removes the original before the copy is whole; the row then shows the
   existing "file moved away" mark. **Remove the row once sent** is a
   per-destination default (`remove_row`) and a per-send choice: the download's
   row leaves the list (the record only; the file goes only with a move).
3. **Safe landing**: the file is written to `.<name>.<id>.partial` in the
   destination folder (hidden, so a watcher ignores it), flushed to the disk
   (`fsync`), checked by size, then renamed into place in one step. The `<id>`
   is the send's, so a send a restart cut short removes its own hidden file
   when it starts again (see [send.md](../send.md)).
4. **Already there**: a file with the name and the same size and SHA-256 is
   `already`, nothing written. A different one **refuses** the send (code
   `exists`) with the reason; never a silent "(2)" copy. The dialog offers
   **Rename** and **Replace** (`POST /send/{id}/retry` with a `name` or
   `replace: true`). This replaces the `exists: skip|number` setting below.
5. **Large files do not depend on one request**: `POST /send` queues and
   answers 202 at once; the dialog polls `GET /send` (as the conversion
   watcher polls), and the rows carry `sends` from the downloads list's own
   poll.

**Waits** for later phases:

- The **Rekordbox connector** (slices P, R1, R2): it needs rbx-sdk's library
  writer (X1 to X10) and experiment E2.
- **`http` and `ftp` connectors** (*Later*).
- The **Send settings page** (slice P): the Mac app's Send tab, the web
  System section, the Rekordbox folder pickers and inspect route.
- A `DownloadSentEvent` for notifications, webhooks and scripts, and a
  `DownloadConvertedEvent` (a send now waits while the download's own
  conversion is queued or running, which covers `original: replace`).
- **Same audio under another download** (`AudioChecksum`): not recorded yet;
  "already" is the destination's own check by name and content.
- The Transfers header's "Sending" indicator, the details popup's "Sent" part
  and Show in Finder for a sent file. The row's tooltip and the dialog carry
  the state meanwhile.
- Files that are not downloads.

**How the Rekordbox connector plugs in**: a class `RekordboxConnector :
ISendConnector` with `Kind` `rekordbox`, registered in `Program.cs` beside
`FolderConnector`; nothing else in the core changes. Its capabilities:
`Names` off (the library keeps its own titles), `Modes` copy only, `Replace`
off, `MaxBatch` above one (one staged-copy swap per batch: the core already
hands a connector up to `MaxBatch` due sends at once), `Formats` from the
device profile. `CheckAsync` answers waiting while Rekordbox runs or the
library is not at rest; `SendAsync` copies each file into the music folder
(the safe landing above, shared), then runs `rbx-send add` once for the
batch and maps its JSON lines onto `sent`, `already` and `failed`. Its
destination is the fixed `transfers.send.rekordbox` block (it has
environment names, which a map cannot), turned into a destination with
`connector: rekordbox` and its settings by `SendDestinations`. The dialog
needs no change: it reads the capabilities.

**Reconciled with what exists.** No earlier plan covers sending files on or
writing a Rekordbox library, so this plan extends nothing and supersedes
nothing. It builds on:

- `docs/plans/bpm-analysis-options.md` and `docs/plans/bpm-helper.md`: rbx-sdk,
  rbxport, the pinned tag, the update pipeline, and why a GPL helper runs as a
  separate program. The Rekordbox connector's helper follows the same rules.
- `docs/tempo-helper.md`: how `rbx-analyze` is built, bundled, signed, located
  and kept out of releases until its source can be offered. A second helper
  copies every part of that.
- `docs/audio-conversion.md`: conversion for a device profile
  (`alphatheta-rekordbox` is one), its queue and its checks. Send converts
  through it.
- `docs/player-analysis-provider.md` and `docs/transfers-compare-provider.md`:
  the fork's contract pattern (a named shape, refusals, states, a builtin and
  an external implementation). A connector is shaped the same way.
- `docs/desktop-app-plan.md`: the two profiles, the preset, the locks, Settings.

## Decided (operator), not reopened here

1. **The name is Send**: in the UI ("Send", "Send to Rekordbox"), the API
   (`/api/v0/send`), the options (`transfers.send`) and the code
   (`src/slskd/Transfers/Send/`).
2. **Agnostic**: Send is a general system of **connectors** (kinds of
   destination, in code) and **destinations** (a connector configured: a
   folder, a Rekordbox library). Nothing in the core knows Rekordbox.
3. **Rekordbox is the first real connector.**
4. **The Rekordbox goal**: a file sent from cratedig is in the Rekordbox
   collection, **fully analysed** (below), the next time Rekordbox (or a tool
   built on rbxport) opens the library. Rekordbox does not analyse it again.

## Goal

1. A user sends one download, a selection, or every download as it finishes
   (a rule per destination) to one or more destinations.
2. Each send is a **job with a state that survives a restart**, per file per
   destination: queued, waiting (the destination is not ready, such as
   Rekordbox being open), sending, sent, already there, refused, failed.
   Retries and a resend are explicit.
3. Two connectors in the first version: **`folder`** (copy into a folder:
   proves the model, works in the Docker image and on a USB stick) and
   **`rekordbox`** (into the Rekordbox library, fully analysed).
4. A conversion first where the destination wants one, through the existing
   conversion service and its device profiles.
5. The Rekordbox library is never left damaged: it is written only while
   Rekordbox is closed and the database is at rest, on a staged copy, with a
   backup, a verified swap and a way back.

### What "fully analysed" means for Rekordbox

From rbx-sdk's `docs/library.md` and rbxport's `rbl-db` and `rbl-anlz`
(upstream; to be confirmed at the tag the helper pins, see *Facts still to
establish*):

| Part | Where | What it holds |
|---|---|---|
| The track row | `master.db`, `djmdContent` (SQLCipher-encrypted SQLite) | Path, tags, length, `BPM` (hundredths), `KeyID` (a `djmdKey` row), `AnalysisDataPath`, `Analysed` (0 not analysed; upstream writes 105 for a full analysis), `UUID`, `rb_local_usn` |
| Rows it points at | `djmdArtist`, `djmdAlbum`, `djmdGenre`, `djmdLabel`, `djmdKey` | Made where missing |
| Playlist membership | `djmdPlaylist`, `djmdSongPlaylist` | Optional: a playlist for what cratedig sent |
| `ANLZ0000.DAT` | `share/PIONEER/USBANLZ/<uuid[0..3]>/<uuid[3..]>/` beside `master.db` (the folder comes from the row's `UUID`) | `PQTZ` beat grid, `PWAV` and `PWV2` previews, `PVBR` (MP3 seek table), `PCOB` cues (empty) |
| `ANLZ0000.EXT` | Same folder | `PWV3` detail, `PWV4` and `PWV5` colour waveforms, `PCO2` cues (empty), `PQT2`, `PSSI` phrases |
| `ANLZ0000.2EX` | Same folder | `PWV6` and `PWV7` three-band waveforms (newer players) |
| Artwork | `share/PIONEER/Artwork/...`, `djmdContent.ImagePath` | Upstream's importer adds it after the insert |
| Bookkeeping | `agentRegistry.localUpdateCount`, `rb_local_usn` on every row touched | Rekordbox's own change counter |

The ANLZ files also matter beyond Rekordbox's own screen: an export to a deck
USB copies them, so a wrong or missing waveform there shows on the deck.

## Non-goals

- **A Rekordbox inside the Docker image.** Rekordbox runs on a Mac (or
  Windows); the Docker server reaches only the folders it mounts. See
  *Profiles*.
- **Writing the library while Rekordbox runs**, or while anything else is
  writing or syncing it. Send waits instead.
- **Deleting anything at a destination.** Files sent are the user's, as
  conversion copies are. Removing a download never removes what was sent.
- ~~**Moving a download.**~~ Reversed in phase 1: a destination may offer
  move (copy, check, then remove the download's file); copy stays the
  default.
- **Cue points, hot cues, comments or ratings** written into Rekordbox.
- **Phrase analysis (`PSSI`) of cratedig's own**: upstream's is a placeholder.
  What Rekordbox does without it is an experiment (*E2*), and the answer
  decides between "accepted for now" and an rbx-sdk work item.
- **Replacing the upstream FTP integration** (`integrations.ftp`, which
  uploads every finished download). It stays as it is; it could become a
  connector later.
- **Windows.** The model is the same; the Rekordbox helper's Windows build
  comes with the Windows port.
- Any change in rbx-sdk from this repository. What cratedig needs from it is
  under *rbx-sdk work items*.

## What exists (the facts the slices rely on)

- **Events.** `DownloadFileCompleteEvent` (`src/slskd/Events/Types/Events.cs`)
  is raised once a file is in place and its path recorded.
  `ConversionService` subscribes to it for `on_completion`. Conversion raises
  no event of its own when it ends.
- **Conversion.** One queue, one worker, `nice -n 19`, copies written under a
  hidden `.part` name and renamed into place, history in `ConversionSteps`
  (migration `Z2026_12_05_ConversionStepsMigration`). Device profiles in
  `src/slskd/Transfers/Conversion/device-profiles.json`, among them
  `alphatheta-rekordbox`. A download is named by its id and its file resolved
  by `PlayableFile.Resolve`; no caller names a path.
- **The analysis.** Stored per download for good, with an id of
  `<audio checksum>-<label>`. The checksum is of the coded audio alone, so it
  survives a retag. It is the natural key for "this audio was already sent".
- **The tempo helper.** `rbx-analyze` (rbx-sdk at the tag in `rbx-sdk.env`)
  takes `--steps bpm,key,waveform` and `--preset rekordbox|rbxport`; the BPM
  step carries the beat grid (`first_beat_ms`, `beats`), which cratedig does not
  keep today. Built with rbx-sdk's default features: no SQLCipher, no write
  code. Released apps leave it out (`--no-tempo`) until its source archive is
  attached to the release.
- **Profiles.** `--profile desktop` adds a preset and locks
  (`src/slskd/Core/Profiles.cs`); `ProfilesTests` fails until every new
  controller is decided on (`ServerOnlyControllers`).
- **The Mac shell** passes settings to the server as `SLSKD_*` variables
  (`ServerController.swift`), has Settings tabs (General, Account, Sharing,
  Downloads, Conversion, Network), notifications, and Show in Finder.
- **rbx-sdk v0.4.2** (checked 2026-12-06): reads a **copy** of `master.db`
  (`LibraryCopy::open` copies it and any `-wal`, `-shm`, `-journal` and opens
  the copy read-only; it refuses the live file). The `write` feature exposes
  only two tag-writing stubs that answer `unsupported`. **It cannot add a
  track, write a row, or write an ANLZ file.** A write-surface guard blocks any
  new write site until it is reviewed. Its `TODO.md` has the open item "Add a
  track from a local path" (ready the next time Rekordbox opens; a staged copy
  only, while Rekordbox and any sync are idle; the boundary between the SDK
  and a consumer still open).
- **rbxport upstream** (read on its `main`, newer than the pinned v1.11.0):
  `rbl-db` has `import_file` (cleans the path, refuses a file already in the
  library, makes artist, album, genre, label and key rows, inserts the
  content row with a new id and UUID, leaves `Analysed` empty, adds artwork),
  `register_analysis` (BPM, key, `AnalysisDataPath`, `Analysed` = 105 and the
  usn in one transaction), playlist writes, usn bookkeeping, soft deletes,
  a refusal while Rekordbox runs, and a backup before the first write.
  `rbl-anlz` has an `AnlzBuilder` that builds the bytes of `PQTZ`, `PWAV`,
  `PWV2` to `PWV7`, `PVBR`, `PCOB`, `PCO2` and `PQT2` in memory (no file
  writing), copies `PSSI` from an existing file but cannot make one, and does
  not mention `.2EX`. rbxport is written against Rekordbox 7.2.x.
- **Another tool that already writes a Rekordbox library** (deletes, not
  adds) and has learned what to copy: work on a copy of `master.db`, verify the
  copy with a second reader, back it up outside any synced folder, and swap it
  in only when the original has not changed since it was copied (same inode,
  size and modification time), under a lock file; treat the database as
  **at rest** only with no `-wal`, `-shm` or `-journal` beside it and nothing
  in its folder changed for 60 seconds (closing Rekordbox removes the sidecars
  about two seconds before the final file lands); never trust `stat` on a
  network mount. Its "send to an ingress folder" is a synchronous copy with no
  recorded state, which large files and proxies time out on, and a second send
  makes a silent `(2)` copy. Send avoids both.

---

## The model

### Connector, destination, send

- A **connector** is a kind of destination, in code: `folder`, `rekordbox`;
  later perhaps `http` (a provider contract, below) or `ftp`.
- A **destination** is a connector configured, with a name (`[A-Za-z0-9_-]+`),
  a label, its connector's settings, an optional **conversion target**, and an
  optional **on-completion rule**.
- A **send** is one download (or, later, one registered file) for one
  destination. It is a row in the transfers database with its state.

### The connector contract (`ISendConnector`)

```csharp
public interface ISendConnector
{
    string Kind { get; }                       // "folder", "rekordbox"
    SendCapabilities Capabilities(Destination d);
    Task<Readiness> CheckAsync(Destination d, CancellationToken ct);
    Task<IReadOnlyList<SendResult>> SendAsync(Destination d, IReadOnlyList<SendItem> batch,
                                              IProgress<SendProgress> progress, CancellationToken ct);
}
```

**Capabilities**: the formats it takes as they are (else the destination's
conversion target is required, or the file is refused); whether it takes a
batch in one go (Rekordbox: yes, one database swap per batch; folder: one file
at a time); the largest batch; whether it is available in this profile and on
this machine, with the reason when not ("Rekordbox is not on this machine";
"no rbx-send helper"); what it wants from cratedig's analysis.

**Readiness**: `ready`, or `waiting` with a reason a user can act on
("Rekordbox is open: sends when it closes", "The music folder's drive is not
connected", "The library is being synced"). Waiting is not a failure and
costs no attempt.

**A `SendItem`** carries:

| Field | From |
|---|---|
| `sendId`, `downloadId` | The send row |
| `path`, `size`, `mtime` | The file resolved as the player resolves it, checked again just before use |
| `audioChecksum` | The stored analysis id's checksum, where there is one |
| `tags` | Title, artist, album, album artist, genre, year, BPM tag, key tag, comment, whether there is a cover: read once with TagLib |
| `tempo` | The stored analysis's `tempo` block, where there is one |
| `converted` | When a conversion ran first: the copy's path and readings |
| `again` | The user asked to send again |

The peer's user name and the peer's file name are not sent: a destination
gets the file and its tags, not where it came from.

**A `SendResult`** per item:

| Result | Means | State |
|---|---|---|
| `sent` | Delivered. `ref` says where (a path, a Rekordbox content id), `name` the name it landed under | `sent` |
| `already` | The destination holds this file or this audio already. `ref` points at it | `sent`, marked `already` |
| `waiting` | Not ready after all (Rekordbox started meanwhile) | `waiting` |
| `refused` | Will never work as asked (format not taken and no conversion, path outside the destination). A reason in words | `refused` |
| `failed` | Might work later (disk full, a helper crashed, a timeout). A reason in words | `queued` again with a delay, then `failed` |

Unknown fields are ignored, as in every contract of this fork.

### Where connectors run

1. **Inside the server** (C#): `folder`; later `http`. No helper.
2. **As a separate helper program**, spawned by the server: `rekordbox`, through
   rbx-sdk's write helper (*The Rekordbox connector*). Same reasons as
   `rbx-analyze`: a GPL program kept apart from the AGPL server, a crash that
   stays in the child, and one code base with rbx-sdk's other users.
3. **The Mac shell** runs no connector. It helps: folder pickers in Settings,
   telling the server the moment Rekordbox quits (`NSWorkspace`
   `didTerminateApplicationNotification`, then `POST /api/v0/send/check`), and
   notifications. Under the desktop profile the server runs on the same Mac
   as Rekordbox, so it can reach the library itself.

### How a user sends

- **A row**: a Send icon (`paper plane`) among a finished download's actions.
  One destination: it sends at once. Several: a small menu of destinations.
- **A selection**: a Send button beside Convert and Compare, opening the Send
  dialog: the destinations as tick boxes, with each one's readiness and what
  will happen first ("converted to AIFF first", "Rekordbox is open: will be
  sent when it closes"), files already sent to it marked, and a "Send again"
  tick for those.
- **As downloads finish**: a destination's `on_completion`. Off by default
  everywhere, the desktop included.
- **Files that are not downloads** (dropped on the window, as Convert takes
  them): later, through `ConversionFiles`' registration.

### Ordering with conversion

- A destination with a conversion target sends the **converted copy**, made for
  that destination into Send's own staging folder (`send/staging/<sendId>/`
  under the application's data directory) by the conversion service, and
  deletes it once delivered. The download and its history are not touched.
- With conversion's own `on_completion` on and `original: replace`, a Send
  on completion waits until that conversion has ended (a new
  `DownloadConvertedEvent`), so it sends the file the download names by then.

### Queue, state, retries

- **A table, `Sends`**, in the transfers database (migration
  `Z2026_12_xx_SendsMigration`): `Id`, `TransferId`, `Destination`, `State`
  (`queued`, `waiting`, `sending`, `sent`, `refused`, `failed`, `cancelled`),
  `Already` (bool), `Automatic`, `Attempts`, `NextAttemptAt`, `Message`,
  `QueuedAt`, `EndedAt`, `AudioChecksum`, `Size`, `Mtime`, `Ref`, `Name`, and
  `Result` (JSON: the connector's own details, such as the Rekordbox backup
  made). Unlike conversion's in-memory status, the queue must outlive a
  restart: Rekordbox can stay open for days.
- **One worker per destination**, serial, at low priority. The `folder`
  connector sends one file at a time; `rekordbox` collects what is queued into
  one batch per database swap (up to its limit), so twenty finished downloads
  are one backup and one swap, not twenty.
- **Waiting**: a destination that is not ready is checked again every minute
  while anything waits for it, and at once on `POST /api/v0/send/check`.
- **Retries**: `failed` from the connector puts the send back with a delay of
  1, 5, 30 and 120 minutes; after the fourth it ends `failed`. A user can retry
  an ended send.
- **Cancel**: a `queued` or `waiting` send can be cancelled. A send in progress
  finishes or fails; a Rekordbox batch is never cut in the middle of a swap.
- **A restart** finds `sending` rows and puts them back to `queued`; each
  connector makes its own step idempotent (below), and the Rekordbox helper
  finishes or undoes an interrupted swap from its journal first.
- **Pruning**: a download's sends go when the download does, as its
  conversion history does. Nothing at a destination is touched.

### Idempotence: sending twice

> Phase 1: point 2's `number` is dropped; a different file is refused with the
> code `exists`, and the dialog offers Rename and Replace. Point 1's check
> across downloads by `AudioChecksum` waits (see *Phase 1*).

1. **cratedig's own record**: a send for (download, destination) that ended
   `sent` is not queued again unless `again` is set. The dialog and the API say
   so ("Sent to Rekordbox on 6 December"). The same audio from another download
   (same `AudioChecksum`) sent to the same destination is `already`, with the
   earlier send's `ref`.
2. **The connector's own check**, because the destination may have changed
   since: `folder` compares a same-named file by size and content hash
   (`already`), and names a different file with " (2)" only when the
   destination's `exists` says `number` (default `skip`: refused as "a
   different file has that name"). `rekordbox` looks the destination path up in
   `djmdContent` (upstream's importer refuses a file already in the library):
   found means `already`, with its content id.
3. **"Send again"** delivers again only what is missing: a file still at the
   destination is reused, a track still in the library is `already`.

### What the UI shows

- **The row's Send icon** follows the state, as Convert's does: `paper plane`,
  `hourglass half` while queued or waiting (its tooltip says why it waits),
  a spinner while sending, green when sent, orange `ban` when refused, red
  when failed.
- **The row's details popup**: a "Sent" part, one line per destination: when,
  where to (the landed name, or "in the Rekordbox collection, playlist
  cratedig"), Show in Finder for a file on this Mac, or the reason it failed
  with Retry.
- **The Transfers page header**: a small "Sending" indicator while anything is
  queued or waiting, opening a list of those sends with Cancel and Retry.
- **The Mac app**: a notification when a batch to Rekordbox ends ("12 tracks
  sent to Rekordbox"), and one, once, when sends start waiting for Rekordbox
  to close.

### API

Read/write role for all; 404 for all while `transfers.send.enabled` is off.

> Phase 1 (shipped; [`docs/send.md`](../send.md#api) is its home): `POST /send`
> takes `items` (`id` and an optional `name`) beside `ids`, and `mode`,
> `replace`, `removeRow`; `retry` takes an optional `name` and `replace`;
> destinations carry `capabilities` and `removeRow`. The `rekordbox/inspect`
> and `settings` routes wait for slice P.

| Route | What it does |
|---|---|
| `GET /api/v0/send/destinations` | Each destination: `name`, `label`, `connector`, `ready`, `reason`, `convert` (the target or null), `onCompletion`, `formats` it takes |
| `POST /api/v0/send` `{ "ids": [...], "destinations": [...], "again": false }` | 202 with `queued` (`sendId`, `id`, `destination`; also those already queued) and `refused` (`id`, `destination`, `reason`: no such download, not finished, file gone, not audio, unknown destination, already sent). 400 for no ids, more than 1000, or no destinations |
| `GET /api/v0/send` | The sends not ended, and those ended in the last hour |
| `POST /api/v0/send/{sendId}/retry` | An ended send queued again (`again` set) |
| `DELETE /api/v0/send/{sendId}` | Cancel a queued or waiting send |
| `POST /api/v0/send/check` | Check every waiting destination now (the Mac shell calls it when Rekordbox quits) |
| `POST /api/v0/send/rekordbox/inspect` | Check a chosen Rekordbox library and application support folder, read-only (*Checking a chosen folder*). Administrator; desktop profile only |
| `GET`, `PUT /api/v0/send/settings` | The connectors' settings as the settings page edits them. `PUT` only where the server keeps them itself (*Open questions*, 10); administrator |

Each row of the downloads list carries `sends`: `[{ destination, state,
already, message, at, name, ref, automatic }]`, read for the whole list in one
query, `[]` for a download never sent.

### Options

Under `transfers.send`. Each is read when used, like conversion's.

> **Phase 1 shape** (shipped; [`docs/config.md`](../config.md#send) is its
> home): folder destinations are not a `folders` map of their own but entries
> of a generic `destinations` map, each with `connector`, `label`, `convert`,
> `on_completion`, `remove_row` and a `settings` block the connector validates
> (`folder`: `directory`, `mode`). `exists` is gone: a different file is
> refused, and the send can be retried under another name or to replace it.
> `folders_line` / `SLSKD_SEND_FOLDERS` is as below without `exists`, plus
> `mode=`, `label=`, `on_completion=` and `remove_row=`. The `rekordbox`
> block below is unchanged, for its slice.

```yaml
transfers:
  send:
    enabled: false               # off: no Send control, API 404. CLI --send, env SLSKD_SEND
    folders:                     # folder destinations, YAML only
      usb:
        label: USB stick
        directory: /music/inbox  # absolute
        exists: skip             # skip or number
        convert: ~               # a device profile name, or unset: sent as it is
        on_completion: false
    rekordbox:                   # the one Rekordbox destination, named "rekordbox"
      enabled: false             # env SLSKD_SEND_REKORDBOX
      tool: ~                    # the rbx-send helper; env SLSKD_SEND_REKORDBOX_TOOL
      library: ~                 # the folder holding master.db and share/; unset: found as
                                 # *Where Rekordbox keeps its library* says;
                                 # env SLSKD_SEND_REKORDBOX_LIBRARY
      app_support: ~             # Rekordbox's application support folder (the one holding
                                 # rekordbox6/rekordbox3.settings and rekordboxAgent/);
                                 # unset: the platform's default; env SLSKD_SEND_REKORDBOX_APP_SUPPORT
      directory: ~               # the music folder files are copied into (absolute);
                                 # env SLSKD_SEND_REKORDBOX_DIR
      playlist: cratedig         # a playlist the tracks are added to; empty: none;
                                 # env SLSKD_SEND_REKORDBOX_PLAYLIST
      convert: alphatheta-rekordbox   # env SLSKD_SEND_REKORDBOX_CONVERT
      on_completion: false       # env SLSKD_SEND_REKORDBOX_ON_COMPLETION
      backups: 20                # library backups kept
```

- **Why folders are a map and Rekordbox a block**: the fork's options carry
  their own environment names, which a map cannot have. A machine has one
  Rekordbox library, so its destination is a fixed block the Mac app can set
  from the environment; folders are a server's business, set in `slskd.yml`.
  Inside the server both become destinations of one list.
- **Validation** refuses: a destination name outside `[A-Za-z0-9_-]+` or
  named `rekordbox` among the folders; a relative `directory`; an unknown
  `convert` profile; `exists` outside its values; `rekordbox.enabled` without
  `directory`. A missing helper or library is not an option error: the
  destination reports `ready: false` with the reason.
- **The desktop preset** sets `transfers.send.enabled: true` and nothing else.
  Rekordbox stays off until the user turns it on in Settings. Docker keeps
  `enabled: false`; `ProfilesTests` pins the defaults.

### The Send settings page

One place that lists every connector, each with an on/off switch, its own
fields and a **status line** (from `GET /api/v0/send/destinations`, refreshed
while the page is open): "Ready", "Waiting: Rekordbox is open", "Needs the
Rekordbox helper, not in this build", "The music folder's drive is not
connected", "Off".

- **The Mac app**: a new **Send** tab in the Settings window, beside
  Conversion. A section per connector:
  - **Rekordbox**: "Send to Rekordbox" on or off; **Rekordbox library** (the
    folder holding `master.db`), shown as found, with Choose and Use Default;
    **Rekordbox application support** (the folder holding its settings), the
    same; the **music folder** files are copied into; the **playlist**;
    **Convert for** (the device profiles, as the Conversion tab lists them);
    **Send each download as it finishes**; and a line under the library
    pickers with what the check found (*Checking a chosen folder*).
  - **Folders**: a list of folder destinations, each a label, a folder, "If
    a different file has the name" (skip, number), Convert for, and as
    downloads finish; Add and Remove. The app passes them as the server's
    folder destinations (the one-line form below), since a map has no
    environment name.
  - The app hands only the values that differ from the defaults to the server,
    as environment variables, and restarts the server when they change, as
    for the other tabs.
- **The web UI**: a **Send** section under System (the page that holds Data,
  Options and the rest), with the same sections, switches, fields and status
  lines. Under the desktop profile it shows the status and says "Change these
  in cratedig's Settings" (the Mac app owns them there). Under the server
  profile it can edit them when the operator allows it (*Open questions*, 10);
  otherwise it shows the status and the YAML to put in `slskd.yml`.
- **One-line folder form** for the environment and the command line, as
  conversion's `rules_line`: `transfers.send.folders_line`,
  `SLSKD_SEND_FOLDERS`, for example
  `usb: /Volumes/USB/inbox exists=skip convert=pioneer-xdj-rx2; ...`, read
  strictly; the YAML map wins over it.

### Checking a chosen folder

`POST /api/v0/send/rekordbox/inspect` `{ "library": "...", "appSupport": "..." }`
(either may be null: the defaults are used), administrator role, the desktop
profile only (the paths are on the server's own machine). It reads, never
writes, and answers:

| Field | What |
|---|---|
| `library` | The folder used and how it was found (`chosen`, `settings`, `options`, `default`) |
| `masterDb` | `master.db` is there, and is an encrypted database (its first bytes are not SQLite's plain header) |
| `datafileEdb` | A `datafile.edb` instead: a Rekordbox 5 library, refused ("Rekordbox 5 libraries are not supported") |
| `share` | `share/PIONEER/USBANLZ` is there, and how many analysis folders it holds |
| `settingsFile`, `optionsFile` | `rekordbox6/rekordbox3.settings` and `rekordboxAgent/storage/options.json` under the application support folder, found or not; the `masterDbDirectory` the settings name, and whether it agrees with the library chosen |
| `appVersion` | The installed Rekordbox's version, from its app bundle, where it can be found |
| `libraryVersion`, `tested` | From the helper's `check`, once the helper exists; before that, null |
| `running` | Rekordbox is running now |
| `verdict` | `ok`, `warn` or `bad`, with a line for the user: "A Rekordbox 7.2 library with 3,214 analysed tracks. Rekordbox is open." |

The Mac picker (`NSOpenPanel`, folders only, hidden folders shown, since
`~/Library` is hidden in Finder) opens at the current or default folder; on
Choose, the app calls inspect and shows the verdict under the field before
saving. A folder with no `master.db` cannot be saved; one where the settings
name another library warns ("Rekordbox is set to use another library").

### Profiles: who can send to Rekordbox

| | Desktop app (Mac) | Docker server |
|---|---|---|
| `folder` | Yes: any folder or a USB stick the user picks | Yes: any folder mounted into the container |
| `rekordbox` | Yes, when Rekordbox's library is on this Mac and the helper is bundled | **No.** No Rekordbox and no helper; the destination reports "Rekordbox is not on this machine". |
| Docker to Rekordbox on a Mac | | Through a folder: a `folder` destination into a folder that the Mac also sees (a share or a synced folder), and later an **inbox** on the Mac app that sends what arrives there to its own Rekordbox (*Later*). Writing a Mac's library from another machine over a network mount is not planned: the at-rest checks cannot be trusted across a mount. |

macOS asks once, in cratedig's name, before the server writes to a folder on
an external drive (a music folder on a USB SSD, say); the app's server is its
child, so the permission is the app's.

---

## The Rekordbox connector

### Two ways in, one goal

| Mode | How | Fully analysed on next open? | Needs |
|---|---|---|---|
| **`library`** (the goal) | The rbx-send helper adds the track to the library and writes its analysis and ANLZ files, on a staged copy swapped in while Rekordbox is closed | Yes | rbx-sdk's library-edit work (*rbx-sdk work items*); experiment *E2* passed |
| **`xml`** (a stepping stone, only if *E1* says it is worth it) | cratedig copies the file into the music folder and keeps its own Rekordbox XML file listing what it sent, with the BPM, beat grid (`TEMPO`) and key (`Tonality`) from `rbx-analyze --steps bpm,key`; the user points Rekordbox's "rekordbox xml" preference at it once and imports from that pane | No: an import by hand, and Rekordbox makes the waveforms itself on import. What it keeps from the XML is *E1*'s question | Nothing new in rbx-sdk: the helper cratedig already builds, and an XML writer in C# |

The option `transfers.send.rekordbox.mode` (`library` or `xml`) exists only if
the xml mode is built.

### Where Rekordbox keeps its library

Two folders, both settable (`library`, `app_support`), both with defaults.
From rbxport's `docs/reference/library-location.md` and pyrekordbox's
`config.py` (read 2026-12-06); rows marked *to confirm* are not stated by
either and are checked in *E3*.

| | macOS | Windows (for the Windows port) |
|---|---|---|
| Application support folder (`app_support`) | `~/Library/Application Support/Pioneer` | `%APPDATA%\Pioneer` |
| Settings file, Rekordbox 6 and 7 | `<app_support>/rekordbox6/rekordbox3.settings` (Rekordbox 7 keeps the `rekordbox6` folder name) | `<app_support>\rekordbox6\rekordbox3.settings` |
| Settings file, Rekordbox 5 | `<app_support>/rekordbox/rekordbox3.settings` | `<app_support>\rekordbox\rekordbox3.settings` |
| Agent options, Rekordbox 6 and 7 | `<app_support>/rekordboxAgent/storage/options.json` (`db-path`) | `<app_support>\rekordboxAgent\storage\options.json` |
| Default library folder (`library`) | `~/Library/Pioneer/rekordbox` | `%APPDATA%\Pioneer\rekordbox` (*to confirm*) |
| Database | `<library>/master.db` (Rekordbox 6 and 7; SQLCipher) | The same |
| Analysis files | `<library>/share/PIONEER/USBANLZ/<uuid[0..3]>/<uuid[3..]>/ANLZ0000.*` | The same |
| Artwork | `<library>/share/PIONEER/Artwork/` (*to confirm*) | The same |
| Rekordbox 5 | `<library>/datafile.edb`, another format: **refused** | The same |
| The installed app | `/Applications`, one app per major version (`rekordbox 6`, `rekordbox 7`; exact bundle names *to confirm*) | `%ProgramFiles%\Pioneer\rekordbox 6.x.x`, `%ProgramFiles%\rekordbox\rekordbox 7.x.x` (pyrekordbox's names) |

**The library actually used**, in rbxport's order: the folder chosen in
Settings (`library`); else `masterDbDirectory` in `rekordbox3.settings`, when
it is an absolute path; else `db-path` in `options.json` (read only); else the
default folder. Rekordbox writes its settings file when it quits, so the
settings are read while it is closed, and never written by cratedig or the
helper.

**How the paths reach the helper**: Settings (or `slskd.yml`) →
`transfers.send.rekordbox.library` and `.app_support`
(`SLSKD_SEND_REKORDBOX_LIBRARY`, `SLSKD_SEND_REKORDBOX_APP_SUPPORT`) → the
connector resolves the library by the order above → `rbx-send check|add
--library <dir> --app-support <dir>`, as arguments, every run. The helper
re-checks that `<dir>/master.db` is there and refuses rather than guessing;
it never searches for a library itself when given one.

**Is Rekordbox running**: the Mac app watches it with `NSWorkspace`; the
server and the helper each look for its process before every write (by the
installed app's bundle identifier and executable name, both *to confirm* in
E3). A running Rekordbox always means waiting.

### The helper: `rbx-send`

A second helper from rbx-sdk, beside `rbx-analyze`, built with the `rekordbox`
and `write` features (SQLCipher with vendored OpenSSL). It stays a separate
binary so the tempo helper keeps its small, SQL-free tree. GPL-3.0-or-later as
built (LAME, OpenSSL 3 under Apache-2.0), shipped exactly as `rbx-analyze`:
built by cratedig's CI from the same pinned rbx-sdk tag, `Contents/Resources/rbx/`,
signed innermost first, its notices, `SOURCE.txt`, a source archive attached
to every release that carries it, and **left out of releases until that
archive exists**, as the tempo helper is today.

Its contract is rbx-sdk's to write (in its `docs/`); what cratedig needs from
it, proposed:

```
rbx-send --version
rbx-send check  --library <dir> --app-support <dir> [--music <dir>]
rbx-send add    --library <dir> --app-support <dir> [--playlist <name>]
                [--backups <dir> --keep <n>] [--preset rekordbox] -- <file>...
rbx-send recover --library <dir> --journal <file>
```

- **`check`** prints one JSON line: `rekordbox_running`, `at_rest` (with what
  is not at rest), `library_version` and whether it is on the helper's list of
  tested versions, `analysed_tracks`, `music_writable`, `free_bytes`. The
  inspect route's `libraryVersion` and `tested` come from it. Exit 0 when the library can
  be written now, 4 when it must wait (running, not at rest), 5 when it never
  can (unknown version, no library).
- **`add`** takes files **already in their final place** (cratedig copies them
  first, so the stored path is the file's real path on this Mac; no path map is
  needed on the desktop). For each file one JSON line, in order: `added`
  (content id, UUID, the steps analysed, the ANLZ files written), `exists`
  (content id), or `failed` (`error.kind`, a message). Then one summary line:
  the backup made, the swap done or not. Exit codes as `rbx-analyze`'s, plus 4
  for "must wait". Nothing is written unless every check passes again at the
  moment of the swap.
- **`recover`** finishes or undoes a swap a crash interrupted, from the journal
  `add` keeps.

### What one batch does

In the helper unless said otherwise:

1. **cratedig** resolves each file, converts it where the destination asks
   (into `send/staging/<sendId>/`), and copies it into the music folder:
   under a hidden `.part` name, then renamed, never over another file;
   checked by size and audio checksum. Layout: flat in `directory` (see
   *Open questions*).
2. **Checks**: Rekordbox not running (its process, by bundle identifier); the
   library at rest (no `-wal`, `-shm`, `-journal`; nothing in its folder changed
   for 60 seconds; no partial file a sync tool is writing); the library version
   on the tested list; room on the disk. Any failure: exit 4 or 5, nothing
   touched.
3. **A lock**: an exclusive lock file beside the library (the one rbx-sdk's
   other writers take too), held to the end.
4. **The staged copy**: `master.db` copied to a work folder on the same volume,
   outside the library folder, with the original's inode, size and modification
   time recorded.
5. **Per file**: look the path up (`exists`); import it (tags, artist, album,
   genre, key rows, the content row, artwork); analyse it (`bpm` with the beat
   grid, `key`, `waveform` with the detail, preset `rekordbox`); build
   `ANLZ0000.DAT`, `.EXT` and `.2EX` and write them into the share folder under
   the row's UUID, each under a temporary name then renamed; register the
   analysis (BPM, key, `AnalysisDataPath`, `Analysed`); add it to the playlist.
   Every row gets the next `rb_local_usn`.
6. **Verify the copy** with a second, read-only reader: every new row is there
   and well formed, the playlist counts only live rows, `PRAGMA integrity_check`
   passes.
7. **Back up** the original `master.db` into the backups folder (outside the
   library folder and any synced folder; the newest `backups` kept).
8. **Swap**: check again that Rekordbox is closed and the library at rest, and
   that the original still has the inode, size and time of step 4; then rename
   the staged copy over `master.db` (atomic on one volume). If the original
   changed, nothing is swapped: the ANLZ folders just written are removed and
   the batch answers "must wait".
9. **Journal**: written before step 5 and updated at each step (the staged copy,
   the backup, the ANLZ folders made, the swap done); deleted at the end. On the
   next start, `recover` either removes the ANLZ folders of a swap that never
   happened or keeps a swap that did. ANLZ folders without a row are harmless to
   Rekordbox but are cleaned all the same.
10. **cratedig** records each item's result, and the backup's name in `Result`.

**Going back.** `rbx-send restore --library <dir> <backup>` (an rbx-sdk item)
puts a backup back under the same lock and checks; the docs say how, and the
Mac app can offer it later ("Undo the last send to Rekordbox").

### What rbx-sdk still lacks (its work items, not cratedig's slices)

| # | Item | Today |
|---|---|---|
| X1 | **Library edits on a staged copy**: write mode, the at-rest checks, Rekordbox-running detection, lock, backup, verify with a second reader, compare-and-swap, journal and recover, restore | Read-only only; the write feature is a stub; the TODO item is open |
| X2 | **Add a track** from a path: wrap upstream's importer at the pinned tag (or bump the pin to a tag that has it); on the desktop the stored path is the local path; elsewhere the strict reverse path map of its TODO item | Not wrapped |
| X3 | **ANLZ files**: map the SDK's beat grid and waveforms onto `PQTZ`, `PWAV`, `PWV2` to `PWV7`, `PVBR`; write `.DAT`, `.EXT` and **`.2EX`** (which the upstream builder does not mention) to disk safely | Not wrapped; `.2EX` missing upstream |
| X4 | **Register the analysis** (`Analysed`, BPM, key, path), and confirm what Rekordbox needs to call a track analysed | Not wrapped; semantics partly understood |
| X5 | **Playlists**: add tracks with track numbers counted over live rows only (soft-deleted rows excluded) | Not wrapped |
| X6 | **Phrases (`PSSI`)**: only if *E2* shows Rekordbox analyses again, or shows nothing, without them | Upstream placeholder |
| X7 | **The `rbx-send` tool**, its JSON contract and exit codes, its build in `scripts/build-helper.sh` for the Mac targets, its write-surface allowlist entry | None |
| X8 | **A tested-versions list** of Rekordbox library versions, kept with the canary | None |
| X9 | **Calibration** of key and beat grid against Rekordbox's own, as the BPM was calibrated (2026-12-03) | BPM only |
| X10 | **A test library**: a throwaway Rekordbox library (or upstream's fixtures) for the experiments and the helper's own tests; a snapshot diff of `master.db` before and after, never shown whole (`agentRegistry` holds account data) | None |

### Facts still to establish

These decide the design's details and are settled by experiment, never on a
real library:

- **E1, XML import** (owner, a few minutes, a throwaway library): a track
  imported from a Rekordbox XML with `TEMPO` and `Tonality`: are the grid and
  key kept, is it analysed again, are waveforms made at once? Decides whether
  the `xml` mode is worth a slice.
- **E2, direct add** (needs X1 to X4 on a test library): add files through the
  helper, open Rekordbox, and check: listed, not analysed again, waveforms and
  grid shown and right, key right, artwork shown, the playlist right; then an
  export to a deck USB and the deck shows the waveforms. Repeat without
  `PSSI`, and without `.2EX`.
- **Rekordbox's background processes**: whether anything of Rekordbox's (an
  agent process, cloud library sync) touches `master.db` while the app is
  closed, and so what "not running" must cover.
- **`agentRegistry` and `masterPlaylists6.xml`**: whether either must change
  when a track or a playlist entry is added.
- **Rekordbox 6**: whether its library differs enough to need refusing.
  Until checked, only the tested 7.x versions are written.
- **E3, the locations** (owner, read-only, on a Mac with Rekordbox 6 or 7, and
  later on Windows): the rows marked *to confirm* in *Where Rekordbox keeps its
  library*: the Windows default library folder, the artwork folder, the
  installed app's bundle name, bundle identifier and version key, and the
  process name while it runs. Only names and paths are recorded, never the
  contents of `options.json` (it holds the database key) or of
  `agentRegistry`.

---

## Slices

Each slice: a branch from `main`, its files, its checks, done. Checks for every
slice: `bin/test --unit`, `bin/test --web` where the web app changes,
`bin/lint`. New source files carry the fork's header. Docs name no machine,
home folder or drive.

### C0: contracts and docs (size S)

Branch `feat/send-c0`. On `main` before any other slice.

| Path | Content |
|---|---|
| `docs/send.md` | **The single home** for Send: the model, the connector contract, states, results, retries, idempotence, ordering with conversion, the API, the options, the profiles table, the UI. Other docs point here |
| `docs/send-rekordbox.md` | The Rekordbox connector: what "fully analysed" means, the batch steps, safety, recovery, the helper's contract as cratedig uses it, licence. Marks what waits on rbx-sdk |
| `src/slskd/Core/Options.cs` | `SendOptions` under `TransfersOptions`, with the folder map and the Rekordbox block and their attributes; validation; nothing reads them yet |
| `docs/config.md` | The rows and YAML, pointing at `docs/send.md` |
| `tests/slskd.Tests.Unit/Core/ProfilesTests.cs` | The new defaults pinned; the desktop preset's `enabled` |

Done when the checks pass and every option, state, route and field in this
plan has its one home in `docs/send.md` or `docs/send-rekordbox.md`.

### A: the server core and the `folder` connector (size L)

Branch `feat/send-core`. After C0.

| Path | Content |
|---|---|
| `src/slskd/Transfers/Send/SendService.cs` | The queue over the `Sends` table, one worker per destination, readiness checks, retries, cancel, restart recovery, pruning with downloads, on completion |
| `src/slskd/Transfers/Send/ISendConnector.cs`, `SendItem.cs`, `SendResult.cs`, `Destinations.cs` | The contract and the list of destinations built from the options |
| `src/slskd/Transfers/Send/FolderConnector.cs` | `.part` then rename, never over a file, `exists` rule, content hash for `already` |
| `src/slskd/Transfers/Send/Send.cs` (entity), `src/slskd/Transfers/TransfersDbContext.cs`, `src/slskd/Core/Data/Migrations/Z2026_12_xx_SendsMigration.cs` | The table |
| `src/slskd/Transfers/Send/API/SendController.cs` | The routes; decided in `Profiles` (both profiles) |
| The downloads list | `sends` per row, one query |
| `src/slskd/Events/Types/Events.cs` | `DownloadSentEvent`, so notifications, webhooks and scripts can act on it |
| `tests/slskd.Tests.Unit/Transfers/Send/*` | Below |

Tests: a fake connector drives every state (waiting then ready, failed four
times, refused, already); a restart with rows `sending`; cancel; `again`; the
same checksum from another download is `already`; the folder connector's
collisions, a same file, a different file under `skip` and `number`, a file
changed between queue and send (size or time moved: refused); a path that
leaves the folder through a link; pruning; API 404 while off; no path is ever
taken from a request.

Done when the tests pass and, by hand, a download sent to a folder lands once,
a second send says it is there, and a restart mid-queue resumes.

### K: conversion for Send (size M)

Branch `feat/send-convert`. Beside A.

| Path | Content |
|---|---|
| `src/slskd/Transfers/Conversion/ConversionService.cs` | A call that converts a download for a target into a given folder, outside the download's history, queued in the same single worker; `DownloadConvertedEvent` when a download's own conversion ends |
| `src/slskd/Transfers/Send/SendService.cs` | Uses it for a destination's `convert`; waits for a download's own conversion on completion; removes the staged copy after delivery |
| Tests | Conversion into staging leaves the download and `ConversionSteps` untouched; never upwards still holds; on completion with `replace` sends the replaced file |

### W: the web UI (size M)

Branch `feat/send-web`. After A's API has merged.

Files under `src/web/src/components/Transfers/` and `src/web/src/lib/send.js`:
the row icon and its states, the destination menu, the selection button, the
Send dialog (readiness, what happens first, already sent, Send again), the
"Sent" part of the details popup, the Sending indicator with Cancel and Retry;
state rules in `lib/send.js` with tests, as `lib/transfers.js` holds the row
rules. Done when the web tests pass and the dialog works against a server with
a folder destination.

### P: the Send settings page (size L: server M, Mac M, web S)

Branch `feat/send-settings`. After A. Its Rekordbox fields work before the
helper exists; what needs the helper says so.

**Goal.** *The Send settings page* and *Checking a chosen folder*: a Send tab
in the Mac app and a Send section in the web UI, listing each connector with
its switch, fields and status line; Rekordbox's library and application
support folders chosen with a picker that validates them; the paths carried
to the server and on to the helper.

| Path | Content |
|---|---|
| `src/slskd/Transfers/Send/RekordboxLocations.cs` | New. The defaults per platform (the table in *Where Rekordbox keeps its library*), the resolution order, reading `masterDbDirectory` from `rekordbox3.settings` (XML, read-only) and `db-path` from `options.json` (that one key only; the file is never logged or returned), the Rekordbox 5 refusal, the running check, the installed app's version. No database is opened |
| `src/slskd/Transfers/Send/API/SendController.cs` | `POST /send/rekordbox/inspect`; `GET /send/settings` (and `PUT`, if question 10 is answered that way) |
| `src/slskd/Core/Options.cs` | `app_support`, `folders_line` and their validation |
| `macos/Sources/cratedig/SettingsWindow.swift` and a new `SendSettings.swift` | The Send tab: the Rekordbox section (switch, the two folder pickers with Choose and Use Default, the music folder, playlist, Convert for, as downloads finish, the inspect verdict under the pickers, the status line) and the Folders section |
| `macos/Sources/cratedig/ServerController.swift` | `SLSKD_SEND_REKORDBOX_*` and `SLSKD_SEND_FOLDERS` when they differ from the defaults |
| `macos/Sources/cratedig/RekordboxWatch.swift` | New. `NSWorkspace` launch and quit of Rekordbox; on quit, `POST /api/v0/send/check` |
| `macos/Sources/cratedig/Notifications.swift` | A batch ended; sends waiting for Rekordbox to close (once) |
| `macos/Checks/main.swift` | The Send tab's settings round-trip to the environment |
| `src/web/src/components/System/Send/*`, `src/web/src/lib/sendSettings.js` | The web Send section: status lines always; fields read-only under the desktop profile; editable per question 10 |
| `docs/send.md`, `docs/send-rekordbox.md`, `docs/desktop-app-plan.md` | The page, the inspect answer, the locations table and the resolution order |
| `tests/slskd.Tests.Unit/Transfers/Send/RekordboxLocationsTests.cs` | Below |

**Tests** (fixture folders built in a temp folder, never a real library): a
library chosen; none chosen with `masterDbDirectory` set, with it relative
(ignored), with only `options.json`, with neither (the default); a folder with
no `master.db`; a `datafile.edb` (refused); a `master.db` that is plain SQLite
(not Rekordbox's: warned); settings naming another library (warned); a
`options.json` holding a fake key, which appears in no answer and no log line;
paths with spaces and non-ASCII; inspect under the server profile (404).

**Checks.** The unit and web tests; `macos/Checks`; by hand on a Mac with
Rekordbox installed: the defaults are found, Choose on another folder gives
the right verdict, the status line changes within seconds of Rekordbox
starting and quitting.

**Done when** the checks pass and nothing in the answer, the log or the tab
shows a value from `options.json` other than the folder it names.

### R1: the `xml` mode (size M, only if E1 says so)

Branch `feat/send-rekordbox-xml`. After A and K, and E1.

| Path | Content |
|---|---|
| `src/slskd/Transfers/Send/RekordboxXmlConnector.cs` | Copy into the music folder; `rbx-analyze --steps bpm,key --preset rekordbox -- <file>` (a second invocation, with its own mapping to `TEMPO` and `Tonality`); the XML rewritten whole under a temporary name and renamed; one playlist node, `cratedig` |
| `src/slskd/Player/Builtin/TempoTool.cs` | Untouched: the tempo invocation stays as it is; the shared process runner is reused |
| Tests | The XML against a fixture, with a fake helper; a file name with every awkward character as a `file://` URL |

### R2: the `library` mode (size L, blocked on rbx-sdk X1 to X5, X7, and E2)

Branch `feat/send-rekordbox`. Last.

| Path | Content |
|---|---|
| `bin/build-rbx-analyze` | Builds both helpers (`--helper rbx-analyze|rbx-send`), the same pin, checks and notices; or a sibling script if one grows unwieldy |
| `.github/workflows/tempo.yml` (or a new `rbx-send.yml`) | Builds `rbx-send` on `macos-15` with the deploy key in the checkout step only; runs its tests against a fixture library, never a real one |
| `bin/build-macos`, `bin/publish-macos`, `bin/release-macos` | Carry, sign and check `Resources/rbx/rbx-send`; `--no-send` leaves it out; releases leave it out until its source archive is attached |
| `src/slskd/Transfers/Send/RekordboxConnector.cs` | `check` for readiness, `add` per batch, `recover` at start; argument lists, never a command line; low priority; a timeout per batch scaled by its files; parsing as strict as `TempoTool`'s |
| `macos/Sources/cratedig/Settings.swift`, `ServerController.swift`, `AppDelegate.swift` | The helper's path as `SLSKD_SEND_REKORDBOX_TOOL`; the About line; the Send tab without the "not in this build" note |
| Tests | A fake helper for every exit and line; with `CRATEDIG_TEST_SEND_TOOL` and a fixture library, the real helper adds a fixture file and a second add is `exists` |

Done when E2's checks pass on a test library with a build of this branch, and
a crash injected after the ANLZ files and before the swap recovers cleanly on
the next start.

### Later

- **Inbox**: the Mac app watches a folder (one a Docker server's `folder`
  destination writes into) and sends what arrives to its own Rekordbox, with a
  sidecar JSON per file carrying the server's tags and tempo.
- **`http` connector**: a send-provider contract in the shape of the analysis
  contract (`POST {url}/v1/send` with `root`, `file`, `size`, `mtime`, the
  checksum, tags and tempo; 200, 202 with `Retry-After`, 409, 503), which a
  service with an ingress folder could implement.
- **Files that are not downloads** sent as Convert takes them.
- **Undo the last send to Rekordbox** in the Mac app, from the backup.
- **The FTP integration as a connector.**

## Order and parallelism

```
0. E1 (owner, any time)            rbx-sdk X1-X10 (its own plans, any time)
1. C0                               merges first
2. A  ║  K                          in parallel
3. W  ║  P                          after A (E3 any time before P's check by hand)
4. R1                               after A, K and E1, if E1 says so
5. E2                               after rbx-sdk X1-X5, X7
6. R2                               after E2 and P, last
```

- Disjoint paths: A owns `src/slskd/Transfers/Send/**` (but R's connectors and
  `RekordboxLocations.cs`), the migration and the controller (P adds its routes
  after A merges); K owns `src/slskd/Transfers/Conversion/**`; W owns
  `src/web/src/components/Transfers/**` and `lib/send.js`; P owns
  `src/web/src/components/System/Send/**`, `RekordboxLocations.cs` and
  `macos/**` until it merges; R2 owns `bin/*rbx*`, `bin/*-macos`, the workflow,
  and its few `macos/**` lines after P.
- One shared file: `SendService.cs`, created by A and touched by K. K merges
  after A, or K's change waits in its branch for A.
- `docs/send.md` and `docs/send-rekordbox.md` are C0's. A slice that finds them
  wrong says so in its pull request.

## Risks

1. **A damaged Rekordbox library** is the cost that matters. Answered by: off
   by default; a staged copy only; the at-rest checks before and at the swap;
   compare-and-swap; a backup per batch, kept outside the library folder; a
   journal and recover; tested library versions only; experiments on throwaway
   libraries only.
2. **Rekordbox updates** may change the schema or what counts as analysed. The
   tested-versions list refuses an untested library ("waiting: this Rekordbox
   version is not tested yet") rather than writing it.
3. **"Not running" is not the whole story**: a sync tool or a cloud library may
   write `master.db` with the app closed. The at-rest check catches most of it;
   the compare-and-swap catches the rest, at the cost of a batch done again.
4. **Analysis that differs from Rekordbox's own**: BPM is calibrated (38 of 39
   within 0.05 BPM, one octave choice); key and grid are not yet (X9). A wrong
   grid is worse than none, because Rekordbox will not analyse the track again.
5. **Missing phrases or `.2EX`** may leave newer decks without colour or phrase
   data; E2 decides.
6. **Licence and release**: `rbx-send` is GPL-3.0-or-later and brings OpenSSL;
   it ships only with its source archive, like the tempo helper, so the
   `library` mode reaches released apps only after that archive exists.
7. **An external music folder** that is not mounted, or macOS refusing the
   folder: the destination waits with the reason, never writes elsewhere.
8. **Two writers**: another tool writing the same library (a library manager,
   another sync tool) must take the same lock file, which is why the lock is
   rbx-sdk's, not cratedig's.
9. **The queue grows** while Rekordbox stays open for days: rows, not files;
   staged conversions are made only when the batch runs.

## Open questions for the operator, ranked

1. **A stepping stone while rbx-sdk cannot write?** (a) The `xml` mode
   (manual import, Rekordbox makes the waveforms); (b) nothing for Rekordbox
   yet: the core and the `folder` connector first, with Rekordbox's music
   folder as a plain folder destination; (c) both. **Recommended: (b), and run
   E1;** build (a) only if E1 shows the grid and key are kept, since a manual
   import is far from "fully analysed on next open".
2. **Where the library-writing code lives** (rbx-sdk's own open question):
   (a) in rbx-sdk, as the `rbx-send` tool beside `rbx-analyze`; (b) in rb-cli;
   (c) in cratedig. **Recommended: (a)**: one writer for every consumer, its
   safety reviewed once, its lock shared, and cratedig stays a caller of a
   helper as it is for the tempo.
3. **Copy into a music folder, or point Rekordbox at the download where it
   is?** **Recommended: copy**, into a folder the user picks. A download can be
   removed, retagged or replaced by a conversion; the library's copy should not
   move with it.
4. **Layout in the music folder**: flat, by artist, or the download's own
   folders. **Recommended: flat** in the chosen folder, numbered names never
   used (an existing different file is refused), to keep paths short and
   predictable; a layout option later if asked.
5. **Tracks without phrase analysis**: accept them if E2 shows Rekordbox does
   not analyse them again (**recommended**), or wait for X6.
6. **A playlist for what was sent**: one fixed playlist named `cratedig`
   (**recommended**, renamable in Settings), one per month, or none.
7. **Send as downloads finish, on the desktop**: off by default
   (**recommended**); the user turns it on in the Send tab.
8. **The same audio already in Rekordbox under another path**: cratedig knows
   only its own sends and the destination path. **Recommended: accept the
   duplicate risk in the first version** and record the audio checksum, so a
   later round can look for duplicates by checksum or by tags and length.
9. **Docker to Rekordbox**: **recommended: the inbox, later**; no writing of a
   library across a network mount.
10. **Editing the connectors from the web UI on a Docker server.** Today a
    server's options come from `slskd.yml`, the environment and the command
    line; the run-time overlay is lost at restart. (a) The web Send section
    shows status and the YAML to paste, and edits nothing; (b) it edits, and
    the server keeps the connectors' settings in a file of its own in the
    application directory (`send.yml`), read as a configuration source above
    `slskd.yml` for `transfers.send` only, written by `PUT /send/settings`
    with the options' own validation; (c) it edits `slskd.yml` through the
    existing remote configuration, where that is on. **Recommended: (a) in
    P, (b) as its own slice once a Docker user asks**: (b) is a new kind of
    configuration source, and the Docker image can reach only folder
    destinations, which change rarely.

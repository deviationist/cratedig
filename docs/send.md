# Send

Send hands finished downloads on to a named **destination**: a folder another program watches, a USB stick, and
later a DJ library. You tick downloads on the Downloads page, press **Send**, pick where they go, and the server
does the rest in the background. It is **off by default**.

This page is the home of the feature: what a user sees, how a send behaves, the API, and how a connector plugs in.
The options themselves are in [config.md](config.md#send); the plan behind it is
[plans/send.md](plans/send.md).

## What a user sees

- **A Send button** beside Convert and Compare when downloads are ticked (in the table view and on each card), and a
  **paper plane** among a finished download's row actions. Both appear only when Send is on and at least one
  destination is configured, and only for finished audio downloads whose file is still there.
- **The Send dialog**:
  - the destinations, each with a tick box. With one destination it is ticked already. A destination that is not
    ready says why ("the folder /ingress is not there: is its drive connected?"); files sent to it wait until it is;
  - one line per file with the **name it will have** at the destination, starting from its own name. The extension
    is shown beside the field and cannot be changed, so a rename never changes what the file is. Matching on file
    names is common for programs that watch a folder when the tags say little, so this is worth getting right
    before sending. A name can be **suggested from the file's tags** (see [Names from tags](#names-from-tags)).
    On a phone each file is stacked instead: its current name as a small line, then the field at full width;
  - **Copy** or **Move**, where the destination offers both. Copy keeps the download's file; move removes it once
    the destination holds a whole copy;
  - **Remove from the list once sent**, which takes each download's row off the Downloads list after a successful
    send (only the row: the record of the send is kept);
  - **Send again**, shown only when some of the files were sent to a ticked destination before.

  The dialog shows only what the ticked destinations offer: a destination that names nothing has no name fields, one
  that only copies has no copy or move choice.
- **After pressing Send**, the dialog lists each file and destination and how it stands: queued, waiting (with why),
  sending (with how far), sent (and the name it landed under), already there, not sent (with why) or failed. The
  request returns at once and the files go on the server, so the dialog can be closed at any time, and a large file
  does not depend on one long request.
- **A different file with the same name** at the destination is never overwritten and never saved as a second copy
  beside it. The send stops with "a different file named ... is in ... already", and the dialog offers **Rename**
  (send it under another name) and **Replace** (put it in place of that file).
- **The row's paper plane** follows the latest send: an hourglass while queued or waiting, a spinner while sending,
  green when sent, orange when refused, red when failed. Its tooltip says where and why.
- **A moved download** has no file any more: its row shows the usual "file moved away" mark, unless the row was
  removed.

## Names from tags

Where a ticked destination takes names, each file's name field has a **From tags** button beside it (under it on a
phone), and with several files there is **Suggest all from tags** above them. Either fills the field with a
name built from the file's own tags; the field stays editable, and the line under it says which tags the name came
from.

- **The format** is `Artist - Title`, with the mix in brackets (`Artist - Title (Extended Mix)`) where the file keeps
  the mix in a tag of its own (the subtitle tag) and the title does not already name it. The title is taken as it
  is: a mix, a remixer or a featured artist in it stays where the tagger put it, and so does the case. Several
  artists are joined with commas. An AIFF whose title and artist are in its own `NAME` and `AUTH` chunks rather than
  in an ID3 tag is read too.
- **Both the artist and the title are needed.** A file without them, or whose tags cannot be read, gets no
  suggestion: its name stays as it is, and the line under it says why ("it has no title tag").
- **Cleaned for every file system**, Windows included: `/ \ |` become `-`, a colon becomes `-` (` - ` before a
  space), `"` becomes `'`, `* ? < >` and control characters are dropped, spaces are tidied, a name never starts with
  a dot or ends with a dot or a space, a Windows device name (`CON`, `NUL`, `COM1`...) gets an underscore, and the
  name with its extension is cut to 200 bytes, between characters. The extension is never changed.
- **Read only**: the tags are read on the server from the download's own file, by the same rules a send uses (a
  finished audio download whose file is in the downloads folder). Nothing is written to the file.

## Destinations and connectors

A **connector** is a kind of destination, in code: `folder` is the one in this version. A **destination** is a
connector configured, with a name, a label, the connector's own settings, and what is done before or after a file
goes. Destinations are set in `slskd.yml`, or on one line in `SLSKD_SEND_FOLDERS` for folders (see
[config.md](config.md#send)).

| Setting | For | Meaning |
| --- | --- | --- |
| `connector` | every destination | The connector: `folder` |
| `label` | every destination | The name shown; the destination's own name when unset |
| `convert` | every destination | A device profile (as in [audio-conversion.md](audio-conversion.md)) to convert for before sending; unset sends the file as it is |
| `on_completion` | every destination | Send each download here as it finishes |
| `remove_row` | every destination | Remove the download's row once sent, unless a send says otherwise |
| `settings` | the connector | The connector's own settings, which it checks itself |

A destination whose connector is not in this build, or whose settings its connector refuses, is listed as not
usable with the connector's reason; nothing is queued for it.

### The `folder` connector

Copies (or moves) a file into a folder, inside the server, so it works in the Docker image as soon as the folder is
mounted into the container.

| Setting | Meaning |
| --- | --- |
| `directory` | The folder, an absolute path. Required |
| `mode` | `copy` (the default) or `move`: what the dialog starts from; a send can choose the other |

How it writes:

1. **Already there?** A file with the name is compared first: the same size and the same content (SHA-256) means the
   send ends as *already there*, and nothing is written. Anything else stops the send with "a different file has
   that name", unless the send asked to replace it.
2. **Safe landing.** The file is written under a hidden temporary name in the destination folder
   (`.<name>.<id>.partial`; a name starting with a dot is ignored by programs that watch a folder), flushed to the
   disk, and checked by size. Only then is it renamed to its name, in one step. A program watching the folder never
   sees half a file under the final name. The `<id>` is the send's, so a send cut short by a restart removes its own
   temporary file when it starts again. One that another send of the same name left is removed when that name is
   sent, once it has not been written to for 10 minutes (one written to more recently may still be in progress).
3. **Move** is that copy, then the download's file removed through the server's file service (which deletes only
   inside its own folders). The download's file is never removed before its copy is whole, and a move works across
   disks and mounts.
4. **Never through a link.** A name in the destination that is a link or a folder stops the send.

A folder that is not there (a drive not connected, a volume not mounted), or one the server cannot write to, makes
its sends **wait** rather than fail; nothing is written anywhere else. Whether it can write is found by trying: a
hidden probe file (`.cratedig-probe-<random>`, no audio extension) is written to the folder and removed at once,
because on network shares groups and ACLs decide what the mode bits do not say. The answer is kept for 30 seconds;
`POST /api/v0/send/check` probes again at once. A folder that cannot be written to is shown as not ready with the
reason ("cannot write to the folder /ingress: permission denied").

## How a send behaves

Each send is one download for one destination, kept in the transfers database, so the queue outlives a restart.

| State | Means |
| --- | --- |
| `queued` | Waiting for its turn, or for its next attempt after a failure |
| `waiting` | The destination is not ready; checked again every minute, at no cost |
| `sending` | Being converted (where the destination asks) and delivered |
| `sent` | Delivered, or found there already (`already`) |
| `refused` | Will not work as asked: a different file has the name, the file is gone, the destination does not take the format. Not retried by itself |
| `failed` | Failed after every attempt (a full disk, a permission problem). A retry starts again |
| `cancelled` | Cancelled before it started |

- **Retries**: a failure is tried again after 1, 5, 30 and 120 minutes; after the fifth attempt the send ends
  `failed`.
- **A restart** puts a send that was in progress back in the queue; delivering it again is safe (the safe landing
  and the "already there" check make it so).
- **Twice**: a download already sent to a destination is not sent there again unless *Send again* is ticked; one
  already queued or in progress is not queued twice.
- **One worker per destination**, one file at a time for a folder. A slow destination does not hold up another.
- **Conversion first**: a destination with `convert` gets a copy made for that device profile by the audio conversion
  service, in a staging folder of Send's own under the application directory, which is removed once the copy is
  delivered. A file the device plays as it is is sent as it is. The name keeps the stem the user chose, with the
  converted file's extension. The download and its conversion history are not touched.
- **The download's own conversion**: while a download is queued for, or being, converted, its sends wait for that to
  end, so a conversion that replaces the file is sent as the replaced file.
- **As downloads finish**: a destination with `on_completion: true` gets each finished audio download, as an
  automatic send.
- **Pruning**: the record of a send is kept with its download. Once the download is removed, its ended sends are
  dropped after an hour. Nothing at a destination is ever touched.

## API

Read/write role for all routes; every route answers 404 while `transfers.send.enabled` is off. Downloads are named by
id: no route takes a path.

| Route | What it does |
| --- | --- |
| `GET /api/v0/send/destinations` | Each destination: `name`, `label`, `connector`, `ready`, `reason`, `convert`, `onCompletion`, `removeRow`, and `capabilities` (`names`, `modes`, `replace`, `formats`, `maxBatch`) |
| `POST /api/v0/send` | `{ "items": [{ "id": "...", "name": "New name.flac" }], "destinations": ["ingress"], "mode": "copy", "replace": false, "removeRow": false, "again": false }` (or `"ids": [...]` for files under their own names). 202 with `queued` (`sendId`, `id`, `destination`) and `refused` (`id`, `destination`, `reason`, `code`). 400 for no downloads, more than 1000, no destinations, or a mode other than `copy` or `move` |
| `POST /api/v0/send/suggest` | `{ "ids": [...] }`: a name per download from its file's tags. 200 with, for each, `id`, `name` (extension included, or null), `tags` (`artist`, `title`, `mix`; null when unreadable) and `reason` when there is no name. 400 for no downloads or more than 1000 |
| `GET /api/v0/send` | The sends not ended, and those ended in the last hour |
| `POST /api/v0/send/{id}/retry` | `{ "name": "...", "replace": true }`, both optional: an ended send queued again from the start. 409 while it has not ended |
| `DELETE /api/v0/send/{id}` | Cancel a queued or waiting send. 409 once it has started |
| `POST /api/v0/send/check` | Check every waiting destination now, and afresh, rather than at the next minute |

A choice a destination does not offer (a name, `move`, `replace`) is left at the destination's own default, which is
never the riskier choice. The codes a page can act on: `exists` (a different file has the name: offer another name,
or replace), `gone`, `format`, `destination`, `sent` (sent before: send again only when asked).

Each row of the downloads list carries `sends`: the latest send to each destination, as `GET /send` lists them, `[]`
for a download never sent, and `null` while Send is off.

## In Docker

The `folder` connector writes wherever the container can: mount the folder another program watches into the
container and name the path inside it. See [config.md](config.md#send) for an example. The files are written as the
container's user, so the folder must be writable by it (`--user` or `PUID`/`PGID`, and `SLSKD_UMASK`; see
[docker.md](docker.md)).

## Connectors

For developers. The core (the queue, the states, retries, conversion first, `on_completion`, the API and the dialog)
knows no connector. A connector implements `ISendConnector` (`src/slskd/Transfers/Send/ISendConnector.cs`):

| Member | What it does |
| --- | --- |
| `Kind` | The name a destination's `connector` uses |
| `Validate(destination)` | Its own settings checked, problems in words |
| `Capabilities(destination)` | What it does: `Formats` it takes as they are (else refused unless the destination converts first), `MaxBatch` (a folder takes one at a time; a library can take many in one write), `Names` (a send may name the file), `Modes` (`copy`, `move`; the first is the default), `Replace` (a send may replace a different file), and `Available` with a reason |
| `CheckAsync(destination)` | Ready now, or waiting with a reason a user can act on |
| `ForgetReadiness(destination)` | Optional: forget what is kept of the last check, so the next one looks afresh (what `POST /send/check` asks) |
| `SendAsync(destination, batch, progress)` | Delivers a batch and answers per item: `sent` or `already` (with a reference and the name it landed under), `waiting`, `refused` (with a code) or `failed`. Each delivery must be safe to do twice |

It is registered in dependency injection as one more `ISendConnector` (`Program.cs`, beside `FolderConnector`), and
found by `SendConnectors`, the registry keyed by kind. An item (`SendItem`) carries the file to deliver (the
download's, or the copy converted for the destination), its size, the name it is to have, the mode, whether to
replace, and a callback that removes the download's own file for a connector that moves. Nothing in it assumes the
destination is a directory, and it never carries the peer or the peer's path.

The planned Rekordbox connector plugs in this way: kind `rekordbox`, `Names` off (Rekordbox keeps its own titles),
`Modes` copy only, `MaxBatch` above one (one library write per batch), readiness "Rekordbox is open: sends when it
closes", and a conversion target from the destination's `convert`. See [plans/send.md](plans/send.md).

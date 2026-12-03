# Player: audio preview

> **Status: set aside (December 2026), not merged.** A preview starts no sooner
> than a download (the wait is the other user accepting, connecting or queueing),
> and costs them cut-off uploads and queue entries left behind; what it saves is
> only the rest of the file. The shape preferred instead: the download is the
> preview, played while it downloads into a holding folder, then kept or
> discarded. This branch is kept for reference: the MP4 index check and a real
> download taking precedence over a listen are worth reusing.

Hearing the start of a file in a search result before deciding to download it: press a button on the row, hear the first
half minute, then download it or move on. This page is the case for it (is it possible, and at what cost to the other
user), the design, and what the server-side prototype does. Configuration is in [config.md](config.md#previews).

**Status:** the server side is built behind `player.preview.enabled`, off by default, with unit tests. The button in the
search results and the player's side are designed below and not built.

## Is it possible?

Yes, with one cost that cannot be designed away: **Soulseek has no preview.** There is no message that asks for part of a
file, or for a sample. Any byte of a remote file arrives by a transfer, requested, queued and sent exactly like a download,
and a transfer always runs from a start offset **to the end of the file**. So a preview is a real download that is stopped
on purpose once enough has arrived. Everything below follows from that.

### What the client library allows

The Soulseek client is Soulseek.NET 10.0.2 (`src/slskd/slskd.csproj`). References are to its source at the `10.0.2` tag.

- **Into a stream the caller owns.** `ISoulseekClient.DownloadAsync(username, remoteFilename, Func<Task<Stream>>
  outputStreamFactory, long? size, long startOffset, int? token, TransferOptions options, CancellationToken?
  cancellationToken)` (`SoulseekClient.cs:1161`) writes the file into whatever stream the factory returns. Nothing has to
  touch the downloads or incomplete directories. `TransferOptions(stateChanged: ..., disposeOutputStreamOnCompletion:
  false)` reports each state (requested, queued remotely, initializing, in progress, completed) and leaves the stream open
  for the caller.
- **From an offset, never to one.** After the transfer connection opens, the downloader sends the start offset as 8
  bytes (`SoulseekClient.cs:3424`) and reads `Size - StartOffset` bytes (`:3433`). There is no end offset. A preview from
  the start uses offset 0.
- **Stopped part-way, cleanly.** Cancelling the token closes the transfer connection
  (`Disconnect("Transfer cancelled")`, `:3497`), sets the state to `Completed | Cancelled` and throws
  `OperationCanceledException`. The handler reads the output stream's `Position` (`:3500`), so a stream used for this
  must answer `Position` even if it cannot seek. What was written stays in the caller's stream.
- **One transfer per user and file.** A second download of the same file from the same user is refused with
  `DuplicateTransferException` (`:1204`-`:1213`, and the unique key at `:3213`). A preview and a real download of one file
  cannot run at once; see *Downloads and previews* below.
- **Shared limits.** Every download, previews included, passes the client's global download slots
  (`transfers.download.slots`, `:3260`) and its download speed limit. With the defaults (unlimited slots) a preview never
  waits behind downloads.

How the server's own downloads use it today: `DownloadService.DownloadAsync` (`src/slskd/Transfers/Downloads/DownloadService.cs`)
calls the same overload with a stream factory that opens a file in the incomplete directory, records a `Transfer` row, and
moves the finished file into the downloads directory. A preview uses the overload and none of the rest.

### What the other user sees

Honestly, a download that was cancelled. In detail:

- **A request, then an upload that stops.** Their client receives an ordinary download request. If a slot is free it
  starts sending; once the preview has its bytes the connection is closed from this side. They see an upload that ended
  part-way. How it is labelled depends on their client: Soulseek.NET-based clients (slskd and its forks) end it as
  `Completed, Errored`; other clients show it as aborted, cancelled or failed in their own words. It is the same thing
  they see whenever anyone cancels a download or loses their connection, which on Soulseek is routine.
- **A little more than was kept.** Bytes already in flight when the connection closes are sent and dropped here, so the
  peer sends somewhat more than the preview keeps (typically up to a few hundred kilobytes more, depending on buffers).
- **A slot, briefly.** While it runs, the preview holds one of their upload slots, like any download, for the seconds it
  takes to send the first few megabytes.
- **A queued request stays queued.** The protocol has no message to withdraw a queued request. A preview that gives up
  while queued leaves the request in their queue; when they reach it, their client asks this one to start, and
  Soulseek.NET answers "Cancelled" because nothing is waiting for it (`PeerMessageHandler.cs:290`). No bytes move, but the
  entry occupies a place in their queue until then, and counts against any per-user queue limit they set.
- **A small file finishes normally.** When the file is no larger than the preview's budget it is left to finish, so the
  peer sees a completed upload rather than one stopped at its last byte.

What it does **not** do, as far as the protocol shows: the Soulseek server keeps no record of downloads per user, so there
is no network-wide standing that a cancelled download lowers. An uploader reports its speed to the server only after an
upload that **succeeds** (slskd's own handler in `Application.cs` does exactly that), so a stopped preview does not feed
anyone's speed statistic. What cannot be ruled out is a person noticing a stream of short, stopped uploads from one user
and banning them by hand. That is the real etiquette cost, and the reason the feature is off by default and fetches one
preview at a time.

### Which files can be played from their start

A cut-off file has to be playable from what arrived. This depends on where the format keeps what a decoder needs:

| Format | From its first bytes | Why |
| ------ | -------------------- | --- |
| MP3 | Yes | Self-contained frames; tags (ID3v2) come first, ID3v1 at the end is not needed. |
| FLAC | Yes | Header (STREAMINFO) first, then self-contained frames. The last frame is cut, and is dropped. |
| WAV, AIFF | Yes | Header first, then raw samples. Their header claims the full length; see below. |
| Ogg Vorbis, Opus | Yes | Pages with the codec headers first. |
| WavPack, APE, WMA | Expected yes | Header first. Not yet tried against real files; ffmpeg has the last word. |
| AAC in ADTS (`.aac`) | Yes | Self-contained frames. |
| MP4: M4A, ALAC, AAC in MP4 | **Only when the index comes first** | The index (`moov` box) may sit after the audio (`mdat`), which is how most encoders write unless told to put it first. Without it, nothing is playable. |

What the prototype does about MP4: it reads the first boxes as they arrive (`PreviewFormat.Inspect`). An index before the
audio is fine. Audio before the index means the start cannot be played, so the transfer is **stopped after its first few
kilobytes** rather than after the whole budget, and the preview fails with the reason "this file keeps its index at its
end, so its start cannot be played without the rest of it". The UI can say so on the row. Offering no preview for M4A at
all was the alternative; it would hide the button from the many M4A files that are laid out for streaming.

Two smaller points. Cover art and tags come first in most files and can be a megabyte or more, so the byte budget adds an
allowance for them. And a cut-off file's header still claims the whole track (FLAC's STREAMINFO, WAV's and AIFF's chunk
sizes, an MP3's Xing frame), so a browser given it as it is would show the full length and fail to reach it. The preview
is therefore **always transcoded** with the player's codec, whose header states what is really there.

## Design

### The flow

1. **Search results.** A preview button on each row whose file the player reads (by extension, `Codecs.Playable`), that is
   not locked, and that is not already downloading or downloaded (a downloaded row plays the download instead).
2. **`POST /api/v0/player/previews`** with what the search reported: user, file, size, and length, bitrate, sample rate
   and bit depth where known, plus the codec the browser plays (the player's own choice: Opus, or AAC on WebKit).
3. **The server** works out the bytes to fetch, starts the transfer into a capped stream in the preview directory, and
   answers at once with the preview's id and state.
4. **The transfer.** Requested, perhaps queued by the peer, then bytes arrive. The capped stream passes on exactly the
   budget and drops the rest; on reaching it, the transfer is cancelled. An MP4 with its index at the end is stopped early.
5. **Preparing.** ffmpeg transcodes what arrived (with the player's input guard: the bytes are a stranger's), ffprobe
   checks there is at least a second of audio, and the received part is deleted.
6. **Ready.** The browser plays `GET /api/v0/player/previews/{id}/audio?ticket=...` through the existing player, with the
   same stream ticket as a download's audio.

### API

All under `/api/v0/player/previews`. Starting and cancelling need read/write access, as a download does; reading a status
needs any access; the audio is admitted by a stream ticket, because an `<audio>` cannot send a header.

| Route | Does | Answers |
| ----- | ---- | ------- |
| `POST /` | Starts a preview, or returns the one already made or under way for the same file. | 202 with the status; 400 not a file the player reads or an unknown codec; 404 previews off; 409 the file is already downloading; 503 not connected, or the preview directory is refused. |
| `GET /{id}?wait=N` | The status; with `wait`, held up to N seconds (at most 25) until it settles. | 200; 404 unknown or expired. |
| `DELETE /{id}` | Stops it if still fetching, and deletes it. | 204; 404. |
| `GET /{id}/audio?ticket=T` | The ready preview, with byte ranges. | 200/206; 403 bad ticket; 404 unknown, failed, cancelled or expired; 409 not ready yet. |

The request:

```json
{ "username": "...", "filename": "C:\\Music\\Artist\\Album\\01 Track.flac", "size": 31457280,
  "length": 214, "bitRate": null, "sampleRate": 44100, "bitDepth": 16, "codec": "opus" }
```

The status:

```json
{ "id": "...", "username": "...", "filename": "...", "state": "Fetching",
  "size": 31457280, "wanted": 5893857, "received": 2097152, "seconds": null,
  "reason": null, "createdAt": "...", "expiresAt": null }
```

`state` is one of `Requested`, `Queued`, `Fetching`, `Preparing`, `Ready`, `Failed`, `Cancelled`. `reason` says why it failed
or was cancelled, in words fit to show, and on a `Ready` preview notes when it holds less than was asked for. The ticket
response (`POST /player/ticket`) gains `preview: true|false`, so the page knows whether to draw the button.

### How much is fetched

`PreviewBudget.Bytes`: the file's bytes per second times `seconds`, plus a tenth for variable bitrates, plus 1 MiB for
tags and cover art, never more than the file or than `max_size`. Bytes per second come from size over length (any
encoding), else the bitrate, else sample rate times bit depth for two channels, else the cap. At the defaults (30 s,
16 MiB cap) that is about 2.3 MiB of a 320 kbps MP3, 4.5 to 5 MiB of a CD-quality FLAC, 6.6 MiB of a CD-quality WAV or
AIFF, and the 16 MiB cap for a 24-bit/96 kHz WAV, which then holds about 29 s.

### Queues, timeouts and limits

- **Queued by the peer.** Most clients answer every request with "queued" and start the upload a moment later when a slot
  is free, so being queued is not failure. The preview waits up to `queue_timeout` (30 s) for the upload to start, showing
  `Queued`, then gives up with "queued it, and no upload slot came free within 30 s". A peer whose search result already
  says it has no free slot is likely to end this way, and the button can say so in advance from the row's slot and queue
  columns.
- **The whole transfer** has `timeout` (120 s), queue included. A slow peer that has sent something by then is not
  wasted: whatever arrived (at least 64 KiB) is played, with a note. The same holds when the peer disconnects part-way.
- **One at a time.** `concurrency` (1) previews are fetched at once, across the whole server. Starting another stops the
  oldest still fetching: someone who presses the next row has moved on from the last. Pressing the same row again, or
  from another tab, joins the preview already there.
- **Kept briefly.** A ready preview stays playable for `keep` (15) minutes; at most 20 are kept, each a few hundred
  kilobytes.

### Where the bytes live

In `player.preview.directory`, by default `player-previews` under the application's data directory, which is never the
downloads, incomplete or a shared directory: the service refuses every preview, and logs why, if the configured directory
is one of those or inside one. Files there are named by the preview's id, never by the remote name, and nothing a caller
sends names a path. The received part is deleted as soon as it is transcoded (or the preview fails); the transcode when it
expires, when it is cancelled, and at the next start, which clears whatever an earlier run left and touches only files
named the way this service names them. A preview creates no transfer record, so it is never listed with the downloads,
and nothing in it can be shared.

### Downloads and previews

The client allows one transfer per user and file, so:

- **Previewing a file that is downloading** is refused (409); a downloaded row plays the download instead.
- **Downloading a file that is being previewed** works: `DownloadService.EnqueueAsync` first asks previews to give way
  (`IYieldsToDownloads.YieldAsync`), which stops the preview's transfer and waits for the client to let go of it, so the
  download is not refused as "already in progress". This covers every way a download is started, search watches
  included.
- **A folder finishing.** The download service raises "directory complete" when the last download from a remote folder
  ends, judged from the client's list of transfers. A preview from the same folder is left out of that list
  (`IYieldsToDownloads.Holds`), so it cannot hold the event back.
- Otherwise previews are visible only in the log (the client logs every transfer's states) and, while they run, in the
  download metrics, which count every transfer the client holds.

### The UI (not built)

- **The button.** In the table view's action cell, beside Download: a headphones icon, shown where the ticket response
  says previews are on and the row is previewable. It is the row's own control: its icon and tooltip carry the state, so
  nothing else on the page re-renders while a preview is fetched.
- **States on the row.** Requested and Queued: a spinner, "Asking user" / "Queued by user". Fetching: a spinner with the
  share received, "Fetching 40%". Ready: the player starts it. Failed: a struck-out icon, the reason as its tooltip, and a
  toast. Cancelled: back to the plain button, quietly when it was superseded.
- **Playing.** When ready, the page hands the player a track marked as a preview: the audio comes from the preview route,
  with no cover, tags, analysis or "remember where I was", and the length from the status's `seconds` (or a waveform the
  server could draw from the transcode, as it does for downloads). Its title says it is a preview.
- **iOS.** Safari starts sound only inside the tap that asked for it, and a preview takes seconds to arrive. So playing it
  when ready is an attempt: desktop browsers allow it after the press, and where it is refused the bar holds the preview
  paused and says "press play". Holding the audio request open until the preview is ready would keep the tap, but a
  reverse proxy in front may cut a request held longer than its read timeout, and a preview can take longer than that.
- **Card view.** The same button in a response's file list can follow once the table view's is settled.

### Configuration

Off by default, as every change in this fork is: with the option unset nothing changes, and nothing extra is asked of the
network. It should stay off by default for a second reason: it acts on other users, starting uploads that are then cut
short, and an operator should choose that knowingly. Turning it on for one's own instance is reasonable; the defaults
(one at a time, 30 s, give up after 30 s in a queue) keep the cost to each peer to one short upload.

```yaml
player:
  preview:
    enabled: false
    seconds: 30
    max_size: 16
    queue_timeout: 30
    timeout: 120
    concurrency: 1
    keep: 15
    directory: ~
```

### Out of scope

- **A preview from the middle of a track.** Possible in principle, since a transfer can start at any offset: an MP3 or
  ADTS stream resynchronises on the next frame, and a WAV, AIFF or FLAC could be rebuilt from a header plus a chunk from
  the middle. But that is a second transfer for the header, twice the cost to the peer, and per-format splicing. The
  start first; the middle later if the start proves too often to be a silent or drum-only intro.
- **Playing while it arrives.** The preview plays once its bytes are in. Streaming the growing file to the browser would
  start sound sooner on a slow peer, at the cost of serving a file whose length is unknown, and of transcoding on the fly.
- **Keeping a preview as the start of the download.** Its bytes are a prefix of the file, and a download could resume
  from them. But the preview's bytes never touch the incomplete directory by design, and a resume into a file the user
  did not ask to download is the kind of side effect this design avoids.
- **Previews in browse results**, a user's shared folders, would work the same way; the search results come first.
- **Quality checks on a preview.** The analysis features judge whole files; a 30-second transcode is not a fair input.

## The prototype

| File | What it is |
| ---- | ---------- |
| `src/slskd/Player/Previews/PreviewService.cs` | Starts, tracks, stops and deletes previews; the transfer, the timers, the transcode, the clean-up. |
| `src/slskd/Player/Previews/CappedStream.cs` | The stream a transfer writes into: passes on the budget, drops the rest, keeps the head for `Inspect`. |
| `src/slskd/Player/Previews/PreviewBudget.cs` | How many bytes to ask for. |
| `src/slskd/Player/Previews/PreviewFormat.cs` | Which files are offered, and the MP4 index check. |
| `src/slskd/Player/Previews/Preview.cs` | The request, the status, the states and the refusals. |
| `src/slskd/Player/API/PreviewsController.cs` | The four routes. |
| `src/slskd/Transfers/Downloads/IYieldsToDownloads.cs` | How a download asks a preview to give way, and leaves it out of "directory complete". |
| `src/slskd/Core/Options.cs` | `player.preview.*`. |

Unit tests are in `tests/slskd.Tests.Unit/Player/Previews/` and `tests/slskd.Tests.Unit/Transfers/Downloads/DownloadService/YieldTests.cs`,
against a fake peer that queues, sends in chunks and honours cancellation the way the client does, and a stand-in for ffmpeg.

## Trying it against the network

Not run: it needs a signed-in client. With previews enabled on a test instance:

1. Search for a common lossless album. Preview a FLAC from a peer with a free slot. Expect `Requested`, then `Fetching`,
   then `Ready` within seconds, about 30 s of audio, and in the log the transfer ending `Completed, Cancelled` after about
   the budget's bytes.
2. Preview an M4A. Expect either `Ready` (index first) or `Failed` with the index reason after a few kilobytes, never after
   the whole budget.
3. Preview from a peer with no free slot. Expect `Queued`, then `Failed` after 30 s.
4. Start a preview from a slow peer and press Download on the same row while it fetches. Expect the preview `Cancelled`
   ("a download of this file took its place") and the download to queue normally rather than "already in progress".
5. Check the downloads and incomplete directories are untouched, and the preview directory is empty again after `keep`
   minutes and after a restart.
6. With a second instance, as the peer, watch what a preview looks like from the uploading side.

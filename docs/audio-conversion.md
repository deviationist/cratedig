# Audio conversion

A finished download converted with ffmpeg on the server: on demand from its row
or a selection, or automatically as it finishes. Either to a format of the
operator's choosing (FLAC to AIFF for DJ software, say), or **for a device**:
the operator names what the files must play on, and only what that device
cannot play is converted, to the best it can use.

Off by default. With the defaults a server converts nothing, draws no control,
and answers the API with 404. The Mac app's desktop preset turns `enabled` on
(on demand only; `on_completion` stays off), and its Settings has a Conversion
tab for the rest: whether Convert is offered, converting each download as it
finishes, what for (a DJ player or a format, with its bitrate), where copies
go, what becomes of the original, tags and cover. The app hands only the
choices that differ from the defaults to the server, as environment variables.

Status: built -- options, profiles, decision rule, service, API with a target
per request, the Convert dialog with choices remembered per file extension, and
the on-completion rule. What is left is under *Later*.

The configured `target` is what the automatic rule converts for, and where the
dialog starts when nothing is remembered; the dialog itself lets each
conversion choose its own.

## Options

Under `transfers.conversion`. Every option is read when it is used, so a change
applies to the next conversion without a restart.

| Option | Default | Values | What it does |
|---|---|---|---|
| `enabled` | `false` | bool | Offer conversion. Off: no control, API 404. CLI `--conversion`, env `SLSKD_CONVERSION`. |
| `on_completion` | `false` | bool | Also queue each download as it finishes. Needs `enabled`. CLI `--conversion-on-completion`, env `SLSKD_CONVERSION_ON_COMPLETION`. |
| `target` | `custom` | `custom` or a profile name | What files are converted for. CLI `--conversion-target`, env `SLSKD_CONVERSION_TARGET`. |
| `custom.format` | `aiff` | `aiff`, `wav`, `flac`, `alac`, `mp3`, `aac` | The format a copy is written in, for `custom`. CLI `--conversion-format`, env `SLSKD_CONVERSION_FORMAT`. |
| `custom.from` | `[flac]` | any of `aiff wav flac alac mp3 aac ogg opus wma ape wv` | The source formats `custom` applies to; anything else is left alone. |
| `custom.sample_rate` | unset | 32000, 44100, 48000, 88200, 96000, 176400, 192000 (MP3: up to 48000) | A ceiling: a source above it comes down to it, one at or below it keeps its own. Unset keeps the source's. Never raises anything (see *Never upwards*). |
| `custom.bit_depth` | unset | 16, 24, 32 (FLAC, ALAC: 16, 24); lossless formats only | A ceiling, as `sample_rate`: a deeper source comes down to it, a shallower one keeps its own. Unset keeps the source's. |
| `bitrate` | `320` | 96 to 320 | The highest bitrate of an MP3 or AAC copy, in kbps. For a lossy source, also never above the source's own. CLI `--conversion-bitrate`, env `SLSKD_CONVERSION_BITRATE`. |
| `tags` | `true` | bool | Carry the source's tags over. CLI `--conversion-tags`, env `SLSKD_CONVERSION_TAGS`. |
| `artwork` | `true` | bool | Carry the cover over, where the copy's format holds one (WAV does not). CLI `--conversion-artwork`, env `SLSKD_CONVERSION_ARTWORK`. |
| `destination` | `beside` | `beside`, `folder` | Write the copy beside the original, or under `directory` in the same subfolders the original has under the downloads directory. CLI `--conversion-destination`, env `SLSKD_CONVERSION_DESTINATION`. |
| `directory` | unset | absolute path | Where copies go with `destination: folder`. Required then. CLI `--conversion-dir`, env `SLSKD_CONVERSION_DIR`. |
| `original` | `keep` | `keep`, `replace`, `remove` | Once the copy is checked: keep the original; `replace` it (delete it, give the copy its name where only the extension differed, and record the copy as the download's file); or `remove` it (delete it, leave the download's record as it was). `replace` needs `destination: beside`, because slskd serves, plays and deletes only files inside its downloads directory. CLI `--conversion-original`, env `SLSKD_CONVERSION_ORIGINAL`. |

Validation refuses: an unknown `target`; `on_completion` without `enabled`; a
`destination` or `original` outside its values; `folder` without an absolute
`directory`; `replace` with `folder`; a `custom.format` outside the list, an empty
or unknown `custom.from`; a `sample_rate` or `bit_depth` the format does not take,
or a `bit_depth` for MP3 or AAC.

```yaml
transfers:
  conversion:
    enabled: true
    on_completion: false
    target: pioneer-xdj-rx2   # or custom
    custom:
      format: aiff
      from: [flac]
      sample_rate: ~
      bit_depth: ~
    bitrate: 320
    tags: true
    artwork: true
    destination: beside       # or folder
    directory: ~
    original: keep            # keep, replace or remove
```

Converted files land in the downloads directory (or the folder named) as
ordinary files, and are shared like any other file there. Nothing about shares is
special-cased.

## Device profiles

A profile is code (`src/slskd/Transfers/Conversion/DeviceProfile.cs`), not
configuration: each one's limits are a maker's statement, and a profile is
changed by checking that statement again, not by an operator's guess.

A profile holds:

- `name` (as `target` names it), `label`, `covers` (the model and firmware or
  software version the limits are for) and `source` (the maker's document);
- `plays`: one entry per format, with the sample rates, bit depths and highest
  bitrate the maker lists for it; an entry with no rates or depths listed means
  the maker states no limit;
- `lossless_target`: what a lossless file it cannot play becomes (lossless);
- `lossy_target`: what a lossy file it cannot play becomes (lossy, never lossless);
- `max_channels` (2), the ID3v2 version written into MP3 and AIFF (3), the
  largest cover it shows and whether it shows JPEG only.

| Name | Plays (as the maker lists it) | Converts to | Cover | Source |
|---|---|---|---|---|
| `pioneer-xdj-rx2` | MP3 32/44.1/48 kHz, 32-320 kbps; AAC (.m4a, .aac, .mp4) 32/44.1/48 kHz, 16-320 kbps; WAV and AIFF 16/24-bit at 44.1/48 kHz. No FLAC, no ALAC. Tags: ID3 v1 to v2.4. | AIFF; MP3 | JPEG only, up to 800 x 800 | XDJ-RX2 Operating Instructions, DRI1479-A (2017), "Playable music files", printed page 5. [docs.pioneerdj.com/Manuals/XDJ_RX2_DRI1479A_manual](https://docs.pioneerdj.com/Manuals/XDJ_RX2_DRI1479A_manual/) |
| `pioneer-cdj-3000` | MP3 and AAC 44.1/48 kHz (32-320 and 16-320 kbps); WAV, AIFF, ALAC and FLAC 16/24-bit at 44.1/48/88.2/96 kHz | AIFF; MP3 | no limit stated (a rekordbox export carries the artwork in its own database) | CDJ-3000 Instruction Manual (2020), "Supported file formats", printed page 13; product page [pioneerdj.com/.../cdj-3000/specifications](https://www.pioneerdj.com/en-us/product/player/cdj-3000/white/specifications/) |
| `serato-dj-pro` | MP3, Ogg, ALAC, FLAC, AIFF, WAV, MP4/M4A (AAC); .aac on macOS only. No rate, depth or bitrate limits stated. | AIFF; MP3 | no limit stated | Serato support, "Supported File Types", article 228119608, updated 2026-08-03, which names no version. [support.serato.com](https://support.serato.com/hc/en-us/articles/228119608-Supported-File-Types) |

How each was checked (2026-12-03): the Pioneer tables were read from the
manuals' text as reproduced on ManualsLib, because the maker's manual host now
redirects to a download server that refuses automated requests; the official
manual URL above is the citation, and the printed page numbers are the manuals'
own. The CDJ-3000 product page itself lists no formats and points to the
manual. The Serato list was read from Serato's own help-centre article.

Not added, and why:

- **"Rekordbox on a USB stick"** is the player that reads the stick, so it is
  the player's profile (`pioneer-cdj-3000`, `pioneer-xdj-rx2`), not one of its own.
- **iPhone.** Apple's spec page (for example the iPhone 18 Pro's) lists "AAC,
  APAC, MP3, Apple Lossless, FLAC, Dolby Digital, Dolby Digital Plus, and Dolby
  Atmos" with no rates or depths, and no Apple document found says whether the
  Music app syncs FLAC from a computer; secondary sources say it does not. A
  profile that left FLAC alone could then deliver files the sync refuses. Next,
  once that is settled from an Apple source.

## The decision

`ConversionRule.Decide(source, target)` is pure: the file's probed properties
(format, lossless or lossy, rate, depth, bitrate, channels, length, cover) and the
target in, one of three outcomes out:

- **convert**, with the copy's format, rate, depth or bitrate, channels, and the
  ffmpeg arguments (`ConversionRule.Arguments`);
- **leave**, with why: the device plays it as it is, the custom rule does not
  apply to its format, or it is already what was asked;
- **refuse**, with why: the target cannot play it, and the only copy it could
  play would claim more than the source has.

For a device:

1. The device plays the file's format at its rate, depth (integer, not float),
   bitrate and channel count: **leave**.
2. Otherwise the copy keeps the file's format where the device plays that
   format (only the rate, depth, bitrate or channels change), and is otherwise
   the profile's `lossless_target` for a lossless file or `lossy_target` for a
   lossy one.
3. Rate: the highest the device takes for that format at or below the
   source's. Depth: the highest it takes at or below the source's (a 32-bit
   float source counts as 24). Bitrate: the highest standard step at or below
   `bitrate`, the device's maximum and, for a lossy source, the source's own.
   Channels: down to two.

So a 24-bit/96 kHz FLAC for the XDJ-RX2 becomes a 24-bit/48 kHz AIFF; an 88.2
kHz one becomes 48 kHz, not 44.1 (nothing is made up, and nothing it could use
is thrown away); an MP3 it plays is left alone; a FLAC above 96 kHz for the
CDJ-3000 stays FLAC at 96 kHz.

For `custom`: a file whose format is not in `from` is left. Otherwise the copy is
`format`. `sample_rate` and `bit_depth`, where set, are **ceilings**, as `bitrate`
is for a lossy copy: a source above one comes down to it, and a source at or
below it keeps its own; unset, the source's own is kept. Either way the copy is
held to what the format takes (MP3: 32/44.1/48 kHz), taking the highest of those
at or below both the source's and the ceiling. So a selection of 96 kHz and 44.1
kHz files converted at "48 kHz" becomes 48 kHz and 44.1 kHz copies. A file
already what that makes is left.

### Never upwards

No outcome, from a profile or from a custom choice, may claim more than the
source has. Enforced in `Decide` (and held again over the plan it returns, by
`ConversionRule.Upscale`), and checked once more on the finished copy, which is
refused if its rate or depth is above its source's or it is lossless and its
source is not:

- **No higher sample rate or bit depth than the source.** A 16-bit/44.1 kHz
  file never becomes 24-bit or 48 kHz. A custom `sample_rate` or `bit_depth` is a
  ceiling, so asking for more than a file has leaves it at its own. Refused only
  where lowering cannot meet the target: a device or format that takes only
  rates or depths above the file's (a 22.05 kHz MP3 for the XDJ-RX2, which takes
  32/44.1/48 kHz; a 22.05 kHz file as MP3) refuses it, with the reason ("... all
  above its own 22.05 kHz; a copy is never raised").
- **No lossy source into a lossless format.** MP3, AAC, Ogg, Opus and WMA never
  become FLAC, AIFF, WAV or ALAC: the file would look lossless and is not, to the
  operator and to this fork's own analyser, which flags exactly that. A custom
  lossless `format` for a lossy source is refused ("MP3 is lossy, and a FLAC
  made from it would pass for lossless").
- **No lossy-to-lossy re-encode at a higher bitrate than the source's.** A 192
  kbps MP3 never becomes a 320 kbps one; the copy is at the highest standard
  step at or below the source's (150 kbps Vorbis: 128). A lossy file whose
  bitrate cannot be read is refused rather than guessed at. (The stream's own
  bitrate is used; failing that the container's, but only when the file carries
  no cover, whose bytes would read the bitrate high.)
- **No lossy-to-lossy where it is not needed.** A lossy file the device plays as
  it is, is left; a custom rule does not re-encode a lossy file already in its
  format within its bitrate.
- **A lossy file a device cannot play at all** (Opus or WMA for the XDJ-RX2)
  becomes the profile's lossy target, MP3, at no higher bitrate than its own. It
  is refused only where that cannot be done without raising something.

## Lossless or lossy, shown

Every summary of audio the server sends -- of a source, and of a copy --
carries `lossless` and a description that names it ("FLAC, lossless, 24-bit, 96
kHz"; "MP3, lossy, 192 kbps, 44.1 kHz"). A copy is lossless only in a lossless
format, which the rule only chooses for a lossless source; the page holds itself
to the same rule (`copyQualityOf`): a copy of a lossy source is labelled lossy
whatever it is sent. A lossy line shows a bitrate, never a depth.

- **Before converting**: the Convert dialog (see *UI*) lists each file under its
  extension's choice: its format with a `lossless`/`lossy` label and its depth or
  bitrate and rate, an arrow, the copy with its own label, and the outcome in
  words (or why it is left or refused). It is asked again of the server each time
  the choice changes. Only the files the preview says will be converted are sent.
- **On the result**: the row's control shows the state (waiting, converting,
  done, left, refused, failed), and its tooltip carries the same source and copy
  lines with their labels.

## API

| Route | Role | What it does |
|---|---|---|
| `POST /api/v0/conversions` `{ "ids": [...], "target": {...} }` | read/write | Queue downloads by id, for `target` or, without one, the configured target. 202 with `queued` (queued now, or already queued or converting) and `refused` (`id`, `reason`: no such download, not finished, file gone, not an audio file in the downloads directory). 400 for a body that is not ids, more than 1000, or a target that cannot be met (below). 404 while conversion is off. |
| `POST /api/v0/conversions/preview` `{ "ids": [...], "target": {...} }` | read/write | What converting each would do for `target` (or the configured one), without converting: `outcome` (`convert`, `leave`, `refuse`, or null where it cannot be converted at all), `reason`, `source` and `copy` summaries. A probe per file, so at most 100 per request. 400 as above. |
| `GET /api/v0/conversions/profiles` | any | The device profiles: `name`, `label`, `covers`, `source`, and the formats each plays with their limits. |

A target is either a device, `{ "profile": "pioneer-xdj-rx2" }`, or an exact
format, `{ "format": "aiff", "sampleRate": null, "bitDepth": 16, "bitrate": null }`
(null rate or depth: the source's; `bitrate`, 96 to 320, caps a lossy copy and
defaults to the configured `bitrate`). It is checked as the options are, and a
400 says what is wrong in words: "There is no device profile 'x'; the profiles
are ...", "Name either a device profile or a format in the target, not both and
not neither", "The target's sample rate must be one of 32000, 44100, 48000 for
mp3, or unset", "The target's bit depth must be one of 16, 24 for flac, or
unset", "The target's bitrate must be from 96 to 320 kbps". An exact format
applies to every file sent with it, whatever its format (the files were chosen
for it); tags and covers follow the options. **Never upwards holds per file
exactly as for the configured target**: the rate, depth and bitrate asked for
are ceilings (a file below one keeps its own), a lossy copy is held to the
file's own bitrate, and what lowering cannot meet -- a lossless format for a
lossy file, a lossy file whose bitrate cannot be read, a rate the format has
only above the file's -- is refused for that file with its reason. A queued file keeps the target it
was asked for; one queued without a target is converted for the configured target
as it is when its turn comes.

Where a download's conversion stands travels with the downloads list, as each
row's `conversion`: `state` (`queued`, `converting`, `done`, `left`,
`refused`, `failed`), `message`, `output` (the copy's path), `automatic`, `at`,
`source` and `copy`. Null for a row nothing has been asked of. A download is
named by its id and its file is the one it recorded, resolved and contained the
way the player resolves it (`PlayableFile`), so no caller ever names a path.

## UI

Both views of the Downloads page, only while `enabled` is on (the options reach
the page over the hub; until they do, nothing is drawn):

- each convertible row (finished, its file still there, audio) gets a Convert
  icon among its actions: `exchange`, then `hourglass half` while waiting, a
  spinner while converting, green when done, `ban` (orange) when refused, red
  when failed;
- a selection gets a Convert button beside Compare, offered when something in
  it can be converted;
- both open the Convert dialog.

The dialog groups the files by extension (`.flac`, `.wav`, `.mp3` ...), up to
100 files, and each group gets its own choice, made one of two ways:

- **Exact format**: the format (AIFF, WAV, FLAC, ALAC: lossless; MP3, AAC:
  lossy), the sample rate ("Same rate as the source", or a rate the format takes),
  and for a lossless format the bit depth ("Same depth as the source", 16, 24) or
  for a lossy one the bitrate (320 down to 96 kbps). Each value reads "or the
  source's if lower", because the server will not raise a file to meet it.
- **Compatible with**: a device, from `GET /conversions/profiles` (so a profile
  added later appears with no change here).

Each group's previews are asked again whenever its choice changes; an answer to
a choice no longer made is dropped. Convert sends, per group, only the files its
preview says will be converted, with that group's target, and names the total.

### Choices remembered per extension

Each group starts from the choice last used for its extension in this browser,
or else the configured target. On Convert, every group's choice is remembered for
its extension. They are kept in `localStorage` under `slskd-conversion-choices`,
one entry per lower-case extension, as the player keeps its volume, and the
dialog says "Each file type's choice is remembered in this browser". Everything
that reads or writes them is `src/web/src/lib/conversionChoices.js` (`choiceFor`,
`rememberChoice`), so they could move to the server without the dialog changing.
Every read is checked for shape: an entry written by an older version, by hand,
or naming a profile that no longer exists reads as nothing, and the group starts
from the configured target.

## On completion

`ConversionService` subscribes to `DownloadFileCompleteEvent`, raised once the
file has been moved into place and its path recorded. With `enabled` and
`on_completion` both on, at the time each download finishes, it queues that
download (`automatic: true`); a file that is not audio (a cover, a cue sheet) is
skipped without a status. With either off the handler returns at once; the only
difference a default server has is that subscriber existing.

## Concurrency and priority

One conversion at a time: a single queue, one worker, started on the first
download queued. A download already queued or converting is not queued again.
Each ffmpeg runs:

- under `nice -n 19` where `/usr/bin/nice` or `/bin/nice` exists, so every
  thread it starts inherits the lowest priority; otherwise (Windows) its
  priority class is set to idle once started;
- with `-threads 1` for decoding and encoding, so a laptop's other cores, fans
  and battery are left alone;
- with a 30-minute timeout, and no `-t` cap: the player's one-hour transcode
  limit would cut a two-hour set in half.

Previews and the probes are ffprobe header reads at normal priority.

## Checking, the original, failure

The copy is written under a hidden name (`.name.<guid>.part.ext`) beside where
it will go, then probed. It is kept only if it is the planned format, rate and
depth, not lossless when its source is lossy, and within one second of the
source's length; then it is renamed into place, never over an existing file
(a taken name gets " (converted)", " (converted 2)" ...; the original itself
always counts as taken). Only after that is the original kept, replaced or
removed, through the file service, which deletes only inside slskd's own
directories; the player's cached waveform and transcodes of it are dropped first.

Any failure before the rename leaves the original untouched and deletes the
hidden file; the row says `failed` with ffmpeg's last line or the check's reason.
A failure to delete the original afterwards keeps the good copy and says so on the
row. The download permissions configured under
`transfers.download.destination.permissions` are given to the copy.

## ffmpeg builds

The decision needs these encoders and muxers: `pcm_s16be`, `pcm_s24be`,
`pcm_s32be` and the `aiff` muxer; `pcm_s16le`, `pcm_s24le`, `pcm_s32le` and `wav`;
`flac` (encoder and muxer); `alac`, `aac` and `ipod`; `libmp3lame` and `mp3`;
for covers `mjpeg` and the `scale` filter (swscale); and `aresample`.

- **Docker image**: Ubuntu 24.04's `ffmpeg` (6.1.1, the distribution's full
  build, which Debian and Ubuntu build with LAME) has all of them: checked in
  the built image, with `ffmpeg -hide_banner -encoders` (`libmp3lame`, `aac`,
  `alac`, `flac`, the `pcm_` ones) and `ffmpeg -hide_banner -muxers` (`aiff`,
  `ipod`, `mp4`, `wav`, `flac`, `mp3`).
- **Mac app**: its bundled ffmpeg is built by `bin/build-ffmpeg-macos`,
  audio-only and LGPL. It builds LAME 4.0 (from lame.sourceforge.io, LGPL, linked
  statically) and enables the `pcm_s16be`, `pcm_s24be`, `pcm_s32be`, `pcm_s24le`,
  `flac`, `alac`, `mjpeg` and `libmp3lame` encoders, the `aiff`, `wav`, `flac`,
  `ipod` and `mp3` muxers, and swscale with the `scale` filter, besides what the
  player already needed. Tried there with the XDJ-RX2 profile: the preview was
  right for four finished downloads (two FLACs to AIFF at their own depth and
  rate; a 24-bit AIFF and a 320 kbps MP3 left), and a 45-minute 16-bit FLAC
  became an AIFF in about 6 s, the same length, title, artist and album kept, its
  600 x 603 cover kept as a JPEG, the original untouched, and the row saying so.
- **Any other build** missing an encoder or muxer fails cleanly: ffmpeg's
  "Unknown encoder" or "format not known" on the row, and the original
  untouched.

## Later

- A capability check at start-up (`-encoders`, `-muxers`) so the dialog leaves
  out what this build's ffmpeg cannot write.
- Conversion state kept across restarts (today it is in memory; the copies
  stay).
- The remembered choices kept on the server, per user, rather than per browser.
- An iPhone profile, once Apple's own pages settle FLAC and the Music app; more
  players (CDJ-2000NXS2, XDJ-RX3, Denon) from their manuals.
- Dither when reducing bit depth (today ffmpeg truncates 24 to 16 bits).
- Removing folders `remove` leaves empty, as removal already does.
- A cap on the in-memory status table, and a way to cancel what is queued.

# Audio conversion

A finished download converted with ffmpeg on the server: on demand from its row
or a selection, or automatically as it finishes. Either by **rules of the
operator's own**, one per group of file types (FLAC and WAV to AIFF, M4A of
AAC to MP3, say), or **for a device**: the operator names what the files must
play on, and only what that device cannot play is converted, to the best it can
use.

Off by default. With the defaults a server converts nothing, draws no control,
and answers the API with 404. The desktop preset, which the Mac and Windows
apps run, turns `enabled` and `files` on (on demand only; `on_completion` stays
off; see [config.md](config.md#profiles)), and each app's Settings has a
Conversion tab for the rest: whether Convert is offered, converting each
download as it finishes, what for (a DJ player, or the rules), where copies go,
what becomes of the original, tags and cover. The app hands only the choices
that differ from the defaults to the server, as environment variables.

Status: built -- options, profiles, rules, decision rule, service, API with a
target per request, the Convert dialog starting each file type from its rule,
and the on-completion rule. What is left is under *Later*.

The configured `target` is what the automatic rule converts for: a device, or
`custom`, the rules. The dialog starts each file from it and lets each
conversion choose its own.

## Options

Under `transfers.conversion`. Every option is read when it is used, so a change
applies to the next conversion without a restart.

| Option | Default | Values | What it does |
|---|---|---|---|
| `enabled` | `false` | bool | Offer conversion. Off: no control, API 404. CLI `--conversion`, env `SLSKD_CONVERSION`. |
| `on_completion` | `false` | bool | Also queue each download as it finishes. Needs `enabled`. CLI `--conversion-on-completion`, env `SLSKD_CONVERSION_ON_COMPLETION`. |
| `files` | `false` (desktop: `true`) | bool | Also convert files that are not downloads, registered by path (see *Files that are not downloads*). Always as copies: `original` applies to downloads only. Has no effect without `enabled`. CLI `--conversion-files`, env `SLSKD_CONVERSION_FILES`. |
| `target` | `custom` | `custom` or a profile name | What files are converted for: `custom` is the rules below. CLI `--conversion-target`, env `SLSKD_CONVERSION_TARGET`. |
| `custom.rules` | unset | a list of rules (below) | The rules, in slskd.yml. Each converts the source formats it names; a format in no rule is left as it is. Where it names any, `custom.rules_line` and the single rule's keys are not used. |
| `custom.rules_line` | unset | the rules on one line (see *Rules on one line*), or `none` | The same rules, for the environment and the command line. Used where `custom.rules` names none. CLI `--conversion-rules`, env `SLSKD_CONVERSION_RULES`. |
| `custom.format` | `aiff` | `aiff`, `wav`, `flac`, `alac`, `mp3`, `aac` | The single rule, used where no rules are set (how `custom` was configured before rules): the format a copy is written in. CLI `--conversion-format`, env `SLSKD_CONVERSION_FORMAT`. |
| `custom.from` | `[flac]` | any of `aiff wav flac alac mp3 aac ogg opus wma ape wv` | The single rule's source formats; anything else is left alone. |
| `custom.sample_rate` | unset | as a rule's `sample_rate` | The single rule's sample rate ceiling. |
| `custom.bit_depth` | unset | as a rule's `bit_depth` | The single rule's bit depth ceiling. |
| `bitrate` | `320` | 96 to 320 | The single rule's highest bitrate of an MP3 or AAC copy, in kbps, and that of a lossy rule that names none. For a lossy source, also never above the source's own. CLI `--conversion-bitrate`, env `SLSKD_CONVERSION_BITRATE`. |
| `tags` | `true` | bool | Carry the source's tags over. CLI `--conversion-tags`, env `SLSKD_CONVERSION_TAGS`. |
| `artwork` | `true` | bool | Carry the cover over, where the copy's format holds one (WAV does not). CLI `--conversion-artwork`, env `SLSKD_CONVERSION_ARTWORK`. |
| `destination` | `beside` | `beside`, `folder` | Write the copy beside the original, or under `directory` in the same subfolders the original has under the downloads directory. CLI `--conversion-destination`, env `SLSKD_CONVERSION_DESTINATION`. |
| `directory` | unset | absolute path | Where copies go with `destination: folder`. Required then. CLI `--conversion-dir`, env `SLSKD_CONVERSION_DIR`. |
| `original` | `keep` | `keep`, `replace`, `remove` | Once the copy is checked: keep the original; `replace` it (delete it, give the copy its name where only the extension differed, and record the copy as the download's file); or `remove` it (delete it, leave the download's record as it was). `replace` needs `destination: beside`, because slskd serves, plays and deletes only files inside its downloads directory. CLI `--conversion-original`, env `SLSKD_CONVERSION_ORIGINAL`. |

Validation refuses: an unknown `target`; `on_completion` without `enabled`; a
`destination` or `original` outside its values; `folder` without an absolute
`directory`; `replace` with `folder`; and, in a rule or the single rule, a
`format` outside the list, an empty or unknown `from`, a `sample_rate` or
`bit_depth` the format does not take, a `bit_depth` for MP3 or AAC, a `bitrate`
for a lossless format or outside 96 to 320, and **a source format in two
rules**, named with both rules ("The Rules field puts 'flac' in rule 1 (flac, wav
to aiff) and in rule 3 (flac to mp3); a source format may be in one rule only");
a rule that sends a lossy type (`mp3`, `aac`, `ogg`, `opus`, `wma`) to a lossless
format, which could only ever leave its files as they are. In the Mac and Windows
apps' Settings a rule with a lossy type ticked offers only MP3 and AAC as its format (ticking one
in a rule to AIFF turns it to MP3), and the Convert dialog offers lossy files only
the lossy formats.
A `rules_line` that cannot be read is refused with where it went wrong.

### Rules

Each rule names:

| Key | Values | What it does |
|---|---|---|
| `from` | one or more of `flac wav aiff alac aac mp3 ogg opus wma ape wv` | The source formats it converts. Each may be in one rule only. An M4A is `alac` or `aac`, by what it holds, so the two can have rules of their own. |
| `format` | `aiff`, `wav`, `flac`, `alac`, `mp3`, `aac` | The format a copy is written in. |
| `sample_rate` | 32000, 44100, 48000, 88200, 96000, 176400, 192000 (MP3: up to 48000); unset by default | A ceiling: a source above it comes down to it, one at or below it keeps its own. Unset keeps the source's. Never raises anything (see *Never upwards*). |
| `bit_depth` | 16, 24, 32 (FLAC, ALAC: 16, 24); lossless formats only; unset by default | A ceiling, as `sample_rate`: a deeper source comes down to it, a shallower one keeps its own. Unset keeps the source's. |
| `bitrate` | 96 to 320; MP3 and AAC only; unset by default | A ceiling for the copy, in kbps, and never above a lossy source's own. Unset takes the conversion's `bitrate` (320). |

The rules in effect are `custom.rules` where it names any, else
`custom.rules_line` where it is set, else the single rule the older keys make
(`custom.format`, `custom.from`, `custom.sample_rate`, `custom.bit_depth` and
`bitrate`), so a configuration written before rules works as it did, as one
rule. With nothing set, that is one rule: FLAC to AIFF. The server lists the
rules in effect, as the options' `transfers.conversion.rulesInEffect`, for the
Convert dialog and the Mac app.

The Docker image has no rules editor in the browser: they are set in
`slskd.yml`. For example, FLAC and WAV to AIFF at no more than 24 bits, and an
M4A of AAC to MP3 at no more than 256 kbps; everything else, an M4A of ALAC
included, is left as it is:

```yaml
transfers:
  conversion:
    enabled: true
    on_completion: false
    target: custom            # or a profile, e.g. pioneer-xdj-rx2
    custom:
      rules:
        - from: [flac, wav]
          format: aiff
          bit_depth: 24       # at most; unset keeps the source's
        - from: [aac]         # an M4A holding AAC
          format: mp3
          bitrate: 256        # at most, and never above the source's own
    tags: true
    artwork: true
    destination: beside       # or folder
    directory: ~
    original: keep            # keep, replace or remove
```

### Rules on one line

`SLSKD_CONVERSION_RULES` and `--conversion-rules` (the option
`custom.rules_line`) take the same rules written on one line:

```
flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256
```

- Rules are separated by `;`. Each is `<formats> to <format>`, then any of
  `sample_rate=<Hz>`, `bit_depth=<bits>` and `bitrate=<kbps>`, separated by
  spaces. The source formats are separated by commas. Spaces around `,`, `;` and
  `=` do not matter, nor does case.
- `none` alone is no rules at all: every file is left as it is, and only the
  Convert dialog converts, with a choice made there.
- It is read strictly: an empty rule (a `;` at the end, say), a missing `to`,
  source formats separated by spaces, a setting that is not one of the three or
  is given twice, or a value that is not a whole number refuses the
  configuration, with the rule and what is wrong. What is read is then checked
  as a list in slskd.yml is.
- A list in slskd.yml wins over this line, from the environment and from the
  command line alike; the line wins over the single rule's keys.

Converted files land in the downloads directory (or the folder named) as
ordinary files, and are shared like any other file there. Nothing about shares is
special-cased.

## Device profiles

The profiles are data, in `src/slskd/Transfers/Conversion/device-profiles.json`,
built into the server as an embedded resource (so the Docker image and the Mac
app carry it, with no path to set), and not configuration: each one's limits are
a maker's statement, and a profile is changed by checking that statement again,
not by an operator's guess. `DeviceProfile.cs` holds only the model and the
loading. Loading is strict: a field it does not know, a required field missing,
a format it does not know, a name used twice, or a limit conversion could not
keep to (a depth on a lossy format, a target the device does not play, a lossy
target whose highest bitrate is below the lowest a copy is made at ...) is
refused when the file is read, by the tests and by the server the first time it
needs the profiles, with a message naming the profile and the field, for example
"Device profile 'pioneer-xdj-rx2': field 'plays[2]': field 'format' is 'wave',
which is not a format conversion knows (aiff, wav, ...)".

A profile holds:

- `name` (as `target` names it), `label`, `brand` and `model` (the heading a
  device menu lists it under, and the name under that heading: see below),
  `maker` (the company: AlphaTheta for its Pioneer DJ and AlphaTheta products),
  `kind` (`hardware` or `software`),
  `covers` (the model and firmware or software version the limits are for) and
  `sources` (the maker's documents, each with the day it was last read; the
  first is `source`);
- `plays`: one entry per format, with the sample rates, bit depths and lowest
  and highest bitrate the maker lists for it; an entry with no rates or depths
  listed means the maker states no limit, and an entry whose limit is not the
  maker's own statement carries a `note` saying what was chosen and why;
- `lossless_target`: what a lossless file it cannot play becomes (lossless);
- `lossy_target`: what a lossy file it cannot play becomes (lossy, never lossless);
- `max_channels` (2), the ID3v2 version written into MP3 and AIFF (3), the
  largest cover it shows and whether it shows JPEG only.

Every profile converts a lossless file it cannot play to **AIFF** and a lossy
one to **MP3**: every device below plays both, AIFF carries the tags and cover
a WAV loses, and MP3 is the one lossy format every one of them lists. A file in
a format the device plays but outside its limits keeps its format and comes down
to the limit (see *The decision*).

The server lists the profiles sorted by label, case ignored; the order in the
file does not matter, and the tables below are in the same order. The Convert
dialog's "Compatible with" menu and the Mac app's "Convert for" picker group
them: a heading per `brand`, brands A to Z with Software last, and under each
its devices by `model`, A to Z, case ignored. `brand` is the brand on the
product, not the company: "Pioneer DJ" for a Pioneer DJ player, though
AlphaTheta makes it, so `maker` cannot stand in for it. For hardware the label
is the brand and the model ("Pioneer DJ" and "CDJ-3000" make "Pioneer DJ
CDJ-3000"); every software profile has the brand "Software" and its full
product name as the model ("Serato DJ Pro"). The loader refuses a software
profile under any other brand, and hardware under "Software".

### Profiles

Rates in kHz. "MP3 (MPEG-1 and -2)" means MPEG-1 Layer III at 32 to 320 kbps
and 32/44.1/48 kHz, and MPEG-2 Layer III at 8 to 160 kbps and 16/22.05/24 kHz.
Every Pioneer DJ and AlphaTheta table lists 16-bit MP3 and AAC, CBR and VBR, and
those that name tags read ID3 v1 to v2.4.

| Name | Label | Plays (as the maker lists it) | Cover |
|---|---|---|---|
| `alphatheta-cdj-3000x` | AlphaTheta CDJ-3000X | as the XDJ-AZ | none stated for a track (its 800 x 800 is for the custom jog image) |
| `alphatheta-omnis-duo` | AlphaTheta OMNIS-DUO | MP3 32-320 kbps and AAC 16-320 kbps, both 44.1/48; WAV, AIFF, ALAC, FLAC 16/24-bit at 44.1/48 | JPEG, up to 800 x 800 |
| `alphatheta-xdj-az` | AlphaTheta XDJ-AZ | MP3 32-320 kbps and AAC 16-320 kbps, both 44.1/48; WAV, AIFF, ALAC, FLAC 16/24-bit at 44.1/48/88.2/96 | JPEG, up to 800 x 800 |
| `denon-engine-os` | Denon DJ SC6000, SC LIVE, PRIME (Engine OS) | MP3 32-320 kbps; WAV, AIFF 44.1-192, 16-32-bit; AAC/M4A, MP4, ALAC, FLAC, Ogg Vorbis with no limits stated (see the choices below) | none stated |
| `algoriddim-djay-pro-mac` | djay Pro (Mac) | MP3, AAC (.m4a, .mp4), ALAC, WAV, AIFF/AIFF-C, FLAC, Ogg Vorbis; no limits stated | none stated |
| `algoriddim-djay-pro-windows` | djay Pro (Windows) | MP3, AAC (.m4a, .mp4), WAV, AIFF/AIFF-C, FLAC, Ogg Vorbis, WMA; no ALAC; no limits stated | none stated |
| `engine-dj-desktop` | Engine DJ (desktop) | as the Engine OS hardware | none stated |
| `pioneer-cdj-2000` | Pioneer DJ CDJ-2000 | MP3 MPEG-1 Layer III 32-320 kbps at 32/44.1/48 and MPEG-2 Layer III 16-160 kbps at 16/22.05/24; AAC (MPEG-4 AAC LC) 16-320 kbps at 16/22.05/24/32/44.1/48; WAV, AIFF 16/24-bit at 44.1/48. No FLAC, no ALAC | JPEG, up to 800 x 800 |
| `pioneer-cdj-2000nxs` | Pioneer DJ CDJ-2000NXS | as the XDJ-700 | JPEG, up to 800 x 800 |
| `pioneer-cdj-2000nxs2` | Pioneer DJ CDJ-2000NXS2 | as the XDJ-1000MK2, but WAV, AIFF, ALAC, FLAC at 44.1/48/88.2/96 from USB or SD (from a disc: no 88.2/96 WAV or AIFF, no ALAC or FLAC) | JPEG, up to 800 x 800 |
| `pioneer-cdj-3000` | Pioneer DJ CDJ-3000 | as the XDJ-AZ | none stated |
| `pioneer-cdj-850` | Pioneer DJ CDJ-850 | as the XDJ-RR | none stated |
| `pioneer-cdj-900nxs` | Pioneer DJ CDJ-900NXS | as the XDJ-700 | JPEG, up to 800 x 800 |
| `pioneer-opus-quad` | Pioneer DJ OPUS-QUAD | as the XDJ-AZ | JPEG, up to 800 x 800 |
| `pioneer-xdj-1000` | Pioneer DJ XDJ-1000 | as the XDJ-700 | JPEG, up to 800 x 800 |
| `pioneer-xdj-1000mk2` | Pioneer DJ XDJ-1000MK2 | MP3 (MPEG-1 and -2); AAC 16-320 kbps at 16/22.05/24/32/44.1/48; WAV, AIFF, ALAC, FLAC 16/24-bit at 44.1/48 | JPEG, up to 800 x 800 |
| `pioneer-xdj-700` | Pioneer DJ XDJ-700 | MP3 (MPEG-1 and -2); AAC as the XDJ-1000MK2; WAV, AIFF 16/24-bit at 44.1/48. No FLAC, no ALAC | JPEG, up to 800 x 800 |
| `pioneer-xdj-r1` | Pioneer DJ XDJ-R1 | MP3 MPEG-1 Layer III 32-320 kbps at 32/44.1/48 and MPEG-2 Layer III 32-160 kbps at 16/22.05/24; AAC 16-320 kbps at 32/44.1/48; WAV, AIFF 16/24-bit at 44.1/48. No FLAC, no ALAC | none stated |
| `pioneer-xdj-rr` | Pioneer DJ XDJ-RR | MP3 32-320 kbps and AAC 16-320 kbps, both 32/44.1/48; WAV, AIFF 16/24-bit at 44.1/48. No FLAC, no ALAC | JPEG, up to 800 x 800 |
| `pioneer-xdj-rx` | Pioneer DJ XDJ-RX | as the XDJ-RR | JPEG, up to 800 x 800 |
| `pioneer-xdj-rx2` | Pioneer DJ XDJ-RX2 | as the XDJ-RR | JPEG, up to 800 x 800 |
| `pioneer-xdj-rx3` | Pioneer DJ XDJ-RX3 | MP3 32-320 kbps and AAC 16-320 kbps, both 32/44.1/48; WAV, AIFF, FLAC 16/24-bit at 44.1/48. No ALAC | JPEG, up to 800 x 800 |
| `pioneer-xdj-xz` | Pioneer DJ XDJ-XZ | as the XDJ-RX3 (FLAC from firmware 1.10) | JPEG, up to 800 x 800 |
| `alphatheta-rekordbox` | rekordbox | MP3 MPEG-1 Layer III 32-320 kbps at 32/44.1/48 and MPEG-2 Layer III 16-160 kbps at 16/22.05/24; AAC (.m4a, .mp4) 8-320 kbps at 16/22.05/24/32/44.1/48; WAV, AIFF, ALAC, FLAC 16/24-bit at 44.1/48/88.2/96/192 (no 176.4) | none stated |
| `serato-dj-pro` | Serato DJ Pro | MP3, Ogg, ALAC, FLAC, AIFF, WAV, MP4/M4A (AAC); a raw .aac on macOS only; no limits stated | none stated |
| `native-instruments-traktor-pro` | Traktor Pro | MP3, M4A (AAC), WAV, AIFF, FLAC, Ogg Vorbis; no ALAC, no WMA; no limits stated. AAC on Windows needs Apple QuickTime | none stated |

What each converts, so: a **FLAC** becomes an AIFF for the CDJ-850, CDJ-900NXS,
CDJ-2000, CDJ-2000NXS, XDJ-700, XDJ-1000, XDJ-R1, XDJ-RR, XDJ-RX and XDJ-RX2; an
**ALAC** becomes an AIFF for those, the
XDJ-RX3, XDJ-XZ, djay Pro (Windows) and Traktor Pro; **Opus, WMA (except djay
Pro on Windows), Monkey's Audio and WavPack** become MP3 or AIFF for every
profile; **Ogg Vorbis** becomes an MP3 for every Pioneer DJ and AlphaTheta
profile; a lossless file **above 48 kHz** comes down to 48 kHz on the 44.1/48
devices and to 96 kHz on the 96 kHz ones (and on rekordbox for 176.4 kHz); a
**32-bit** file comes down to 24 bits everywhere a depth list is stated except
Engine, which lists 32; and an MP3 or AAC **below 32 or 44.1 kHz** is left
where the table lists that rate and refused where every rate listed is above
it, since a copy is never raised.

### Sources

All checked 2026-12-05, from the maker's own documents. Pioneer DJ and
AlphaTheta manuals were downloaded from the maker's manual host,
`downloads.support.alphatheta.com/manuals/` (the old `docs.pioneerdj.com/Manuals/`
links redirect there; adding `.pdf` to the redirect serves the file), and read in
the PDF itself. Page numbers are the PDF's page (printed and PDF pages agree in
most of these manuals).

| Name | Source (and what was taken) |
|---|---|
| `alphatheta-cdj-3000x` | CDJ-3000X Instruction Manual DRI1956A, "Supported file formats", PDF page 12; the 800 x 800 limit (PDF page 112) is for [CUSTOM IMAGE] only. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-3000X/CDJ-3000X_DRI1956A_manual.pdf) |
| `alphatheta-omnis-duo` | OMNIS-DUO Instruction Manual DRI1882A, "Supported file formats", PDF page 14; artwork page 15. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/OMNIS-DUO/OMNIS-DUO_DRI1882A_manual.pdf) |
| `alphatheta-xdj-az` | XDJ-AZ Instruction Manual DRI1936B, "Supported file formats", PDF page 11; artwork page 12. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-AZ/XDJ-AZ_DRI1936B_manual.pdf) |
| `denon-engine-os` | Engine OS User Guides v5.3.0: "PRIME 4, PRIME 4+, PRIME 2, PRIME GO, PRIME GO+, SC LIVE 4, SC LIVE 2", PDF page 5 ([PDF](https://cdn.inmusicbrands.com/engine/53/PRIME%204%2C%20PRIME%204%2B%2C%20PRIME%202%2C%20PRIME%20GO%2C%20PRIME%20GO%2B%2C%20SC%20LIVE%204%2C%20SC%20LIVE%202%20-%20User%20Guide%20-%20v5.3.0.pdf)), and "SC6000 PRIME, SC6000M PRIME, SC5000 PRIME, SC5000M PRIME", PDF page 9 ([PDF](https://cdn.inmusicbrands.com/engine/53/SC6000%20PRIME%2C%20SC6000M%20PRIME%2C%20SC5000%20PRIME%2C%20SC5000M%20PRIME%20-%20User%20Guide%20-%20v5.3.0.pdf)): the same "Supported file formats" line in both. |
| `algoriddim-djay-pro-mac` | djay Pro for Mac user manual, "My Collection". [help.algoriddim.com](https://help.algoriddim.com/user-manual/djay-pro-mac/preparing-your-music/your-collection/my-collection) |
| `algoriddim-djay-pro-windows` | djay Pro for Windows user manual, "My Collection". [help.algoriddim.com](https://help.algoriddim.com/user-manual/djay-pro-windows/preparing-your-music/your-collection/my-collection) |
| `engine-dj-desktop` | Engine DJ User Guide v5.3.0, page 14 and Specifications. [PDF](https://cdn.inmusicbrands.com/engine/53/Engine%20DJ%20-%20User%20Guide%20-%20v5.3.0.pdf) |
| `pioneer-cdj-2000` | CDJ-2000 Operating Instructions DRB1475, "About MP3 files" to "About AIFF files", PDF page 7 (artwork: "Files larger than 800 x 800 dots cannot be displayed"). [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-2000/CDJ-2000_DRB1475_manual.pdf) |
| `pioneer-cdj-2000nxs` | CDJ-2000NXS Operating Instructions DRI1052, "Playable music file formats", PDF page 7. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-2000NXS/CDJ-2000NXS_DRI1052_manual.pdf) |
| `pioneer-cdj-2000nxs2` | CDJ-2000NXS2 Operating Instructions DRI1290A, "Playable music file formats", PDF page 7. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-2000NXS2/CDJ-2000NXS2_DRI1290A_manual.pdf) |
| `pioneer-cdj-3000` | CDJ-3000 Instruction Manual DRI1586A, "Supported file formats", page 13. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-3000/CDJ-3000_DRI1586A_manual.pdf) |
| `pioneer-cdj-850` | CDJ-850 Operating Instructions DRB1645A, "Playable music file formats", PDF page 8; no artwork limit stated. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-850/CDJ-850_DRB1645A_manual.pdf) |
| `pioneer-cdj-900nxs` | CDJ-900NXS Operating Instructions DRI1168, "Playable music file formats", PDF page 6. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-900NXS/CDJ-900NXS_DRI1168_manual.pdf) |
| `pioneer-opus-quad` | OPUS-QUAD Instruction Manual DRI1795D, "Supported file formats", PDF page 10; artwork page 11. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/OPUS-QUAD/OPUS-QUAD_DRI1795D_manual.pdf) |
| `pioneer-xdj-1000` | XDJ-1000 Operating Instructions DRI238A, "Playable music file formats", PDF pages 5-6; artwork page 5. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/XDJ-1000/XDJ-1000_DRI238A_manual.pdf) |
| `pioneer-xdj-1000mk2` | XDJ-1000MK2 Operating Instructions DRI1396B, "Playable music file formats", PDF page 6; artwork page 7. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/XDJ-1000MK2/XDJ-1000MK2_DRI1396B_manual.pdf). The product page agrees: "FLAC and ALAC ... up to 48kHz/24-bit". |
| `pioneer-xdj-700` | XDJ-700 Operating Instructions DRI1271B, "Playable music file formats", PDF page 5; artwork page 6. [PDF](https://downloads.support.alphatheta.com/manuals/dj-players/XDJ-700/XDJ-700_DRI1271B_manual.pdf) |
| `pioneer-xdj-r1` | XDJ-R1 Operating Instructions DRI1083, "Playable music file formats", PDF page 5; no artwork limit stated. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-R1/XDJ-R1_DRI1083_manual.pdf) |
| `pioneer-xdj-rr` | XDJ-RR Operating Instructions DRI1568B, "Supported music file formats", PDF page 3. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-RR/XDJ-RR_DRI1568B_manual.pdf) |
| `pioneer-xdj-rx` | XDJ-RX Operating Instructions DRI1257, "Playable music file formats" and artwork, PDF page 4. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-RX/XDJ-RX_DRI1257_manual.pdf) |
| `pioneer-xdj-rx2` | XDJ-RX2 Operating Instructions DRI1479A, "Supported music file formats", page 5. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-RX2/XDJ-RX2_DRI1479A_manual.pdf) |
| `pioneer-xdj-rx3` | XDJ-RX3 Instruction Manual DRI1702C, "Supported file formats", PDF page 10; artwork page 11. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-RX3/XDJ-RX3_DRI1702C_manual.pdf) |
| `pioneer-xdj-xz` | XDJ-XZ Operating Instructions DRI1625B, "Supported music file formats", PDF pages 7-8; artwork page 9. [PDF](https://downloads.support.alphatheta.com/manuals/all-in-one-dj-systems/XDJ-XZ/XDJ-XZ_DRI1625B_manual.pdf). FLAC from firmware 1.10: the XDJ-XZ product page's news, "XDJ-XZ now supports Serato DJ Pro and FLAC file playback" (2020-03-10). |
| `alphatheta-rekordbox` | rekordbox 7.2.14 Introduction, "File formats that can be loaded and played", pages 21-22. [PDF](https://cdn.rekordbox.com/files/20260409151246/rekordbox7.2.14_introduction_EN.pdf) |
| `serato-dj-pro` | Serato support, "Supported File Types", article 228119608, updated 2026-08-03. [support.serato.com](https://support.serato.com/hc/en-us/articles/228119608-Supported-File-Types) (read through the help centre's own article API, as the page refuses automated requests) |
| `native-instruments-traktor-pro` | Traktor Pro manual, "Managing Your Track Collection" ([docs.native-instruments.com](https://docs.native-instruments.com/online-guides/traktor-pro-manual/en/managing-your-track-collection)), and Native Instruments support, "Which audio file formats does Traktor support?" ([support.native-instruments.com](https://support.native-instruments.com/support/solutions/articles/69000879465-which-audio-file-formats-does-traktor-support-)). |

The rekordbox FAQ "Which music file formats are supported by the DJ
equipment?" ([rekordbox.com](https://rekordbox.com/en/support/faq/v7/#faq-q700035))
cross-checks the players by format and rate class, and agrees with every manual
above: FLAC, ALAC, WAV and AIFF at 88.2/96 kHz on the CDJ-3000X, CDJ-3000,
CDJ-2000NXS2, OPUS-QUAD and XDJ-AZ; all four at 44.1/48 kHz only on the
XDJ-1000MK2 and OMNIS-DUO; FLAC, WAV and AIFF (no ALAC) on the XDJ-XZ and
XDJ-RX3; WAV, AIFF, MP3 and AAC only on every other unit. It says nothing of
32 kHz, so it is not read as ruling 32 kHz out where a manual lists it.

### Choices where the maker states nothing

- **Engine OS and Engine DJ: ALAC and FLAC.** No rate or depth is stated; they
  are held to the 44.1-192 kHz, 16/24/32-bit stated for WAV and AIFF beside
  them. "44.1-192 kHz" is read as the standard rates in that range (44.1, 48,
  88.2, 96, 176.4, 192) and "16-32-bit" as 16, 24 and 32-bit integer; a
  floating-point file is converted, as no list names floating point.
- **Engine OS and Engine DJ: AAC and Ogg Vorbis.** No rate or bitrate is stated;
  they are held to the 320 kbps stated for MP3. MP3 rates are not stated either;
  a copy made as MP3 uses MP3's own 32/44.1/48 kHz.
- **The software with no limits** (djay Pro, Traktor Pro, Serato DJ Pro) converts
  only what its maker does not list at all.
- **AAC as a raw .aac file.** The code knows AAC as one format, in an M4A or MP4
  or as a raw stream. rekordbox lists only .m4a and .mp4, Serato's .aac is macOS
  only and the players list .aac; a raw .aac is rare in downloads, so this is
  not modelled, and an AAC file is taken as playable wherever AAC is listed.
- **MPEG-2 Layer III.** Where a manual lists it (the CDJ-900NXS, CDJ-2000,
  CDJ-2000NXS, CDJ-2000NXS2, XDJ-700, XDJ-1000, XDJ-1000MK2, XDJ-R1, rekordbox),
  its 16/22.05/24 kHz are among the MP3 rates the profile takes, and the lowest
  MP3 bitrate is the MPEG-2 one (8 kbps; 16 for rekordbox and the CDJ-2000; the
  XDJ-R1 lists 32 for both). A copy made as MP3 below 32 kHz is held to 160 kbps,
  MPEG-2 Layer III's ceiling, whatever the device.
- **Discs.** The CDJ-850, CDJ-900NXS, CDJ-2000, CDJ-2000NXS, CDJ-2000NXS2 and
  XDJ-R1 also play discs (the CDJ-2000NXS2's manual names narrower limits there,
  and the XDJ-R1's says AAC on a CD-ROM does not play); the profiles are for USB
  and SD, which is what cratedig fills.

### Adding or changing a device

1. Find the maker's own statement of what the device plays: the operating
   instructions or instruction manual (Pioneer DJ and AlphaTheta manuals are at
   `downloads.support.alphatheta.com/manuals/`), the product's specification
   page, or the maker's FAQ or support article. Not a forum, a retailer or a
   manual mirror.
2. Edit `src/slskd/Transfers/Conversion/device-profiles.json`: one object per
   device, every profile field written out (`name`, `label`, `brand`, `model`,
   `maker`, `kind`, `covers`, `sources`, `plays`, `losslessTarget`,
   `lossyTarget`, `maxChannels`, `id3Version`, `maxArtwork`, `jpegArtworkOnly`).
   `brand` is the brand printed on the device as the label starts with it
   ("Pioneer DJ", "AlphaTheta", "Denon DJ"), or "Software" for DJ software;
   `model` is the label without that brand ("XDJ-RX3"), or for software the
   full product name, as the label. A new brand gets its own heading in the
   device menus with no other change. In `plays`, one entry per
   format the maker lists, with only the limits it states: `sampleRates` (Hz),
   `bitDepths` for a lossless format, `minBitrate` and `maxBitrate` (kbps) for a
   lossy one; leave a limit out where none is stated, or hold it to one stated
   beside it and say so in `note`. Where the maker's documents disagree, take the
   more restrictive.
3. In `sources`, cite each document with its `url`, a `title` naming the section
   and page, and `checked`, the day you read it (`yyyy-MM-dd`). Add the device
   to the tables above with the same facts.
4. Add the profile's rows to the table-driven tests in
   `tests/slskd.Tests.Unit/Transfers/Conversion/DeviceProfilesTests.cs` (a test
   fails until every profile has one), and run
   `dotnet test tests/slskd.Tests.Unit`. The file is checked when it loads, and
   a mistake names the profile and field.

Not added, and why:

- **"Rekordbox on a USB stick"** is the player that reads the stick, so it is
  the player's profile, not rekordbox's. `alphatheta-rekordbox` is for files
  played in rekordbox on the computer; the rekordbox manual itself says to check
  the DJ equipment's manual for what the equipment plays.
- **VirtualDJ.** Its manual's File List page names the extensions the browser
  shows (mp3, wav, cda, wma, asf, ogg, ogm, m4a, aac, aif, aiff, flac, mpc, ape),
  not what plays or with what limits, and nothing else from VirtualDJ states a
  format list. Not a real list, so no profile.
- **Denon DJ SC5000 and SC5000M, PRIME 4 G2, MIXSTREAM PRO/PRO+/PRO GO** share the
  Engine OS list in their own guides or FAQ articles; the Engine OS profile's
  `covers` names the SC5000 pair, and the others are not named in the menu.
- **iPhone.** Apple's spec page (for example the iPhone 18 Pro's) lists "AAC,
  APAC, MP3, Apple Lossless, FLAC, Dolby Digital, Dolby Digital Plus, and Dolby
  Atmos" with no rates or depths, and no Apple document found says whether the
  Music app syncs FLAC from a computer; secondary sources say it does not. A
  profile that left FLAC alone could then deliver files the sync refuses. Next,
  once that is settled from an Apple source. (Not re-checked on 2026-12-05.)

## The decision

`ConversionRule.Decide(source, target)` is pure: the file's probed properties
(format, lossless or lossy, rate, depth, bitrate, channels, length, cover) and the
target in, one of three outcomes out:

- **convert**, with the copy's format, rate, depth or bitrate, channels, and the
  ffmpeg arguments (`ConversionRule.Arguments`);
- **leave**, with why: the device plays it as it is, no rule applies to its
  format, or it is already what was asked;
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

For `custom`: each file goes by the rule whose `from` has its format, and a file
whose format is in no rule is left. The copy is that rule's `format`. Its
`sample_rate` and `bit_depth`, where set, are **ceilings**, as `bitrate` is for
a lossy copy: a source above one comes down to it, and a source at or below it
keeps its own; unset, the source's own is kept. Either way the copy is held to
what the format takes (MP3: 32/44.1/48 kHz), taking the highest of those at or
below both the source's and the ceiling. So a selection of 96 kHz and 44.1 kHz
files converted at "48 kHz" becomes 48 kHz and 44.1 kHz copies. A file already
what that makes is left. With the rules above, a 24-bit/96 kHz FLAC becomes a
24-bit/96 kHz AIFF, a 16-bit WAV a 16-bit AIFF, a 320 kbps M4A of AAC a 256 kbps
MP3 and a 192 kbps one a 192 kbps MP3, and an M4A of ALAC or an MP3 is left.

### Never upwards

No outcome, from a profile, a rule or a choice made in the dialog, may claim
more than the source has. Enforced in `Decide` (and held again over the plan it
returns, by `ConversionRule.Upscale`), and checked once more on the finished
copy, which is refused if its rate or depth is above its source's or it is
lossless and its source is not. The UI says so once, at the top of the Mac and
Windows apps' Conversion tab, rather than beside every setting:

- **No higher sample rate or bit depth than the source.** A 16-bit/44.1 kHz
  file never becomes 24-bit or 48 kHz. A rule's `sample_rate` or `bit_depth` is a
  ceiling, so asking for more than a file has leaves it at its own. Refused only
  where lowering cannot meet the target: a device or format that takes only
  rates or depths above the file's (a 22.05 kHz MP3 for the XDJ-RX2, which takes
  32/44.1/48 kHz; a 22.05 kHz file as MP3) refuses it, with the reason ("... all
  above its own 22.05 kHz; a copy is never raised").
- **No lossy source into a lossless format.** MP3, AAC, Ogg, Opus and WMA never
  become FLAC, AIFF, WAV or ALAC: the file would look lossless and is not, to the
  operator and to this fork's own analyser, which flags exactly that. A rule's
  lossless `format` for a lossy source is refused ("MP3 is lossy, and a FLAC
  made from it would pass for lossless").
- **No lossy-to-lossy re-encode at a higher bitrate than the source's.** A 192
  kbps MP3 never becomes a 320 kbps one; the copy is at the highest standard
  step at or below the source's (150 kbps Vorbis: 128). A lossy file whose
  bitrate cannot be read is refused rather than guessed at. (The stream's own
  bitrate is used; failing that the container's, but only when the file carries
  no cover, whose bytes would read the bitrate high.)
- **No lossy-to-lossy where it is not needed.** A lossy file the device plays as
  it is, is left; a rule does not re-encode a lossy file already in its format
  within its bitrate.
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
  extension's choice as a before and after: its format with a `lossless`/`lossy`
  label and its depth or bitrate and rate, an arrow, and the copy with its own
  label, the values it changes marked; or, in the copy's place, "Left as it is"
  or "Not converted". The server's reason is beneath. A screen reader is given
  each pair as one sentence ("FLAC, lossless, 24-bit, 96 kHz, becomes AIFF,
  lossless, 24-bit, 48 kHz"; `spokenPreview`). It is asked again of the server
  each time the choice changes. Only the files the preview says will be
  converted are sent.
- **On the result**: the row's control shows the state (waiting, converting,
  done, left, refused, failed), and its tooltip carries the same source and copy
  lines with their labels.

## Sizes

Wherever the page lists a file to convert or being converted, it shows the
file's size, and beside it the copy's: an estimate, marked as one ("about 9.8
MB"), until the copy is made, and its real size after. A copy whose size
cannot be worked out beforehand (see the table below) shows no estimate: the
file's own size stands alone until the copy is made, then the real size joins
it.

- **The Convert dialog**: each before box ends with the source's size, each
  after box with the estimate for the choice made. It is worked out again
  whenever the choice changes, with the preview. A screen reader hears both
  ("..., 31.42 MB, becomes ..., about 11.4 MB"). With no estimate, the after
  box has no size line and the sentence ends at the copy's audio.
- **The Convert page's list**: each file's size, at the right of its line.
- **A batch's progress and History**: under each file, its size, an arrow, and
  the copy's: the estimate while it waits or converts, the real size once it is
  done. A file left, refused or failed shows its own size only, with no
  arrow, and so does one with no estimate until its copy is made.
- **A download's Convert control**: its tooltip's source and copy lines end
  with the same sizes, the copy's line with none where there is no estimate.
  The details popup's history and copies already list
  each file's real size.

The server sends what this needs on the summaries it already sent (see *API*):
a source's `size`, `duration`, `channels` and whether it has a cover
(`artwork`); a planned copy's `duration`, `channels` and whether the cover is
carried (`artwork`); and a finished copy's real `size`, from the probe that
checked it. A registered file carries its `size` from when it was registered.
No new route, and no probe that was not already made.

The page estimates (`lib/conversionSize.js`), following what the server's
ffmpeg arguments do (`ConversionRule.Arguments`):

| Copy | Estimate |
|---|---|
| MP3, AAC | Length x bitrate. Both are written at a set bitrate (`-b:a`), never by a quality setting, so there is no variable-bitrate case. An AAC adds the M4A's index, 4 bytes for each frame of 1024 samples. |
| WAV, AIFF | Length x sample rate x channels x bit depth: plain PCM (`pcm_s16le`, `pcm_s24be` ...), 16 bits where the plan names no depth. |
| FLAC, ALAC from a FLAC or an ALAC | The source's own size, scaled by the sample rate; where the depth comes down, the bits dropped come off each sample whole (they are mostly noise, which does not pack). The copy is taken to be no less than 0.4 of its PCM size and no more than all of it. The source's size already holds its tags and cover. An ALAC adds its index, 4 bytes for each frame of 4096 samples. |
| FLAC, ALAC from anything else (a WAV, an AIFF, a lossy file, or a FLAC or an ALAC whose size or figures are not known) | None. The copy shows its size once it is made. |

To an MP3, AAC, WAV or AIFF estimate: 2 KB for a header and tags, and 150 KB
where a cover is carried, a typical one, since a cover's size is not known
before the copy is made. No estimate is shown where the length is not known.

A FLAC or an ALAC made from a file that is not itself packed gets no estimate
because how small lossless packing makes a file depends on the music, and
nothing in a file's summary says how well it will pack. A fixed typical share
(0.6 of the PCM size at 16 bits, 0.7 at 24) was tried first: on 42 real
tracks it was out by about 10% typically and by up to 41%, so it was removed
rather than shown as if it were known.

Measured on 2026-12-07 with three minutes of generated stereo (pink noise
under a tone, swelling, each channel its own), converted with the server's
arguments, tags carried and no cover:

| Source | Copy | Estimated | Real | Error |
|---|---|---|---|---|
| FLAC 16-bit 44.1 kHz | MP3 320 kbps | 6.87 MB | 6.87 MB | 0.0% |
| FLAC 16-bit 44.1 kHz | MP3 192 kbps | 4.12 MB | 4.12 MB | 0.0% |
| AAC 256 kbps 44.1 kHz | MP3 256 kbps | 5.50 MB | 5.50 MB | 0.0% |
| FLAC 16-bit 44.1 kHz | AAC 256 kbps | 5.52 MB | 5.52 MB | 0.1% |
| FLAC 16-bit 44.1 kHz | AAC 128 kbps | 2.78 MB | 2.78 MB | 0.0% |
| FLAC 16-bit 44.1 kHz | WAV 16-bit 44.1 kHz | 30.28 MB | 30.28 MB | 0.0% |
| FLAC 16-bit 44.1 kHz | AIFF 16-bit 44.1 kHz | 30.28 MB | 30.28 MB | 0.0% |
| FLAC 24-bit 96 kHz | AIFF 24-bit 48 kHz | 49.44 MB | 49.44 MB | 0.0% |
| FLAC 24-bit 96 kHz | WAV 24-bit 96 kHz | 98.88 MB | 98.88 MB | 0.0% |
| ALAC 16-bit 44.1 kHz | FLAC 16-bit 44.1 kHz | 19.44 MB | 19.38 MB | 0.3% |
| FLAC 24-bit 96 kHz | FLAC 24-bit 48 kHz | 38.01 MB | 38.35 MB | -0.9% |
| FLAC 24-bit 96 kHz | FLAC 16-bit 44.1 kHz | 19.78 MB | 20.18 MB | -2.0% |
| FLAC 16-bit 44.1 kHz | ALAC 16-bit 44.1 kHz | 19.39 MB | 19.44 MB | -0.3% |
| FLAC 24-bit 96 kHz | ALAC 24-bit 96 kHz | 76.03 MB | 75.64 MB | 0.5% |

The same signal showed the fixed share's error before the real tracks did: a
FLAC or an ALAC made from a WAV or an AIFF came out 6 to 10% larger than the
share said (for example WAV 16-bit 44.1 kHz to FLAC, 18.17 MB estimated and
19.38 MB real). Those copies now show no estimate. A cover much larger or
smaller than 150 KB moves a small lossy copy's estimate by a few percent.

## Tests

Conversion is covered at every layer, and CI (`.github/workflows/ci.yml`) runs
the server and web suites on every pull request to `main`. A change to
conversion comes with tests for what it changes, in the file for its layer:

| Layer | File | What it holds |
|---|---|---|
| Server | `tests/slskd.Tests.Unit/Transfers/Conversion/ConversionRuleTests.cs` | The decision: convert, leave or refuse, never upwards (rate, depth, bitrate, lossy to lossless), each format's limits |
| Server | `.../CustomRulesTests.cs` | Rules from `slskd.yml` and from the line grammar, one type in one rule, no lossy type to a lossless format, the old single rule read as one |
| Server | `.../DeviceProfilesTests.cs` | Each device profile's formats and limits |
| Server | `.../ConversionServiceEndToEndTests.cs`, `ConversionOwnersRulesTests.cs` | On completion, original kept, replaced or removed, folders, every failure leaving the original intact, cancelling, the queue, the copy's name; two rules end to end on real files |
| Server | `.../ConversionsApiTests.cs`, `ConversionOptionsBindingTests.cs` | Every route's answers; every option from YAML, the environment and the command line, which wins, and validation |
| Server | `.../ConversionServiceTests.cs` | Real files made with ffmpeg: preview, convert, the copy read back with ffprobe, its name, where it goes, the original kept, replaced or removed |
| Server | `.../ConversionOptionsTests.cs`, `ConversionTargetRequestTests.cs`, `SourceAudioTests.cs` | Validation of the options, of a target asked for per request, and reading ffprobe's answer |
| Server | `.../ConversionHistoryTests.cs` | A replace's step on real files (a profile's target, both files' readings), FLAC to ALAC to AIFF as two steps in order listed by the API, then removed with its file, record and history; a kept copy recorded with its path and readings, its `exists` as the file comes and goes; a copy in the conversion folder served by its entry and refused for anything else (another download, a replacement, a path outside, a gone file, retrieval off); removing a download keeps its copies' files; remove records nothing; the migration; the list's histories in one query; removing and pruning drop a download's history and no other |
| Web | `src/web/src/lib/conversion.test.js` | Words and parts shown: before and after, what changed, the sentence a screen reader hears |
| Web | `src/web/src/lib/conversionSize.test.js` | The copy's estimated size, for each kind of copy: MP3, AAC, WAV, AIFF, FLAC and ALAC from a packed source, none for a FLAC or an ALAC from plain PCM or from a source with no size, a lower rate or depth, a cover, too little to go on |
| Web | `src/web/src/lib/conversionChoices.test.js` | Where each group starts (rule, saved choice, leave), what is offered (no lossless for lossy files, nothing above the files' own), saving and forgetting a choice |
| Web | `src/web/src/components/Conversion/Conversion.test.jsx` | The dialog's parts, and the dialog mounted with the API mocked |
| Web | `src/web/src/components/Conversion/ConvertDialog.test.jsx` | The dialog driven as a user would: where each group starts, switching ways, the selects' limits, Skip, Choose for each file, saving choices, what Convert sends, errors |
| Web | `src/web/src/components/Conversion/ConvertButton.test.jsx`, `src/web/src/components/Transfers/TransferListConvert.test.jsx` | The selection's Convert button, and a row's Convert control and status in the Downloads table |
| Web | `src/web/src/lib/conversionHistory.test.js`, `src/web/src/components/Transfers/ConvertedMark.test.jsx`, `TransferDetailsHistory.test.jsx`, `TransferDetailsCopies.test.jsx` | A replaced row's name, type, sort and filter from the file now, its mark and tooltip, unconverted rows unchanged, the player's track and the dialog's groups; the details popup's history in order, only what changed repeated; the copies mark, the popup's Copies with Show in Finder in the app and Download in a browser, a copy gone |
| Mac app | `macos/Checks/main.swift` (`bin/check-macos`) | The Conversion tab's model: rules, one type in one rule, formats offered by what is ticked, what is sent to the server, settings saved before rules existed |
| Windows app | `windows/Tests/SettingsChoicesTests.cs` | The Conversion tab's choices as the variables sent to the server, the rules on one line |

Run them with `dotnet test tests/slskd.Tests.Unit --filter "FullyQualifiedName~Conversion"`,
`CI=true npx craco test --watchAll=false src/lib/conversion src/components/Conversion src/components/Transfers/TransferListConvert src/components/Transfers/ConvertedMark src/components/Transfers/TransferDetailsHistory src/components/Transfers/TransferDetailsCopies`
(in `src/web`), `bin/check-macos` and `dotnet test windows/Tests`. The tests on real files need `ffmpeg` and
`ffprobe` on the `PATH` and return early without them; CI installs both, so they
always run there.

## API

| Route | Role | What it does |
|---|---|---|
| `POST /api/v0/conversions` `{ "ids": [...], "target": {...}, "directory": "..." }` | read/write | Queue downloads, and registered files that are not downloads, by id (`directory`: see *Files that are not downloads*), for `target` or, without one, the configured target. 202 with `queued` (queued now, or already queued or converting) and `refused` (`id`, `reason`: no such download, not finished, file gone, not an audio file in the downloads directory). 400 for a body that is not ids, more than 1000, or a target that cannot be met (below). 404 while conversion is off. |
| `POST /api/v0/conversions/preview` `{ "ids": [...], "target": {...} }` | read/write | What converting each would do for `target` (or the configured one), without converting: `outcome` (`convert`, `leave`, `refuse`, or null where it cannot be converted at all), `reason`, `source` and `copy` summaries (each with what a size is estimated from: see *Sizes*). A probe per file, so at most 100 per request. 400 as above. |
| `POST /api/v0/conversions/files` `{ "paths": [...] }` | administrator | Register files that are not downloads, and the audio files under folders, to convert by id. 200 with `files` (`id`, `path`, `name`; a folder's in name order, at most 1000 in all) and `refused` (`path`, `reason`: not an absolute path, no such file or folder, not an audio file conversion reads, no audio files in it, more than 1000 files). 400 for a body with no paths. 403 on a server started with the app's key, for a request without the app header (*Files that are not downloads*). 404 unless `enabled` and `files` are on. |
| `POST /api/v0/conversions/folders` `{ "path": "..." }` | administrator | Register a folder chosen in the desktop app for the copies of files that are not downloads. 204 when registered; 400 unless an absolute path to a folder that exists; 403 on a server started with the app's key, for a request without the app header (*Files that are not downloads*); 404 unless `enabled` and `files` are on. |
| `GET /api/v0/conversions/files` | read/write | The registered files, each with `conversion`, where its conversion stands (null before one is asked for), with `progress` (0 to 1) while it converts, and `startedAt` (when it began converting) and `endedAt` (when it became done or failed), both UTC and null until they happen, kept through later changes. Each file carries its `size` in bytes, as it was when it was registered. Each file also says whether it is still there, checked with `File.Exists` when the list is answered: `originalExists` for the file at `path`, and `copyExists` for the copy at `conversion.output` (null while there is no copy). The same `startedAt` and `endedAt` are on the `conversion` of a download's row. 404 as above. |
| `DELETE /api/v0/conversions/files` | read/write | Forget the registered files whose conversion has ended, and their statuses: Convert's History, cleared. Those waiting or converting stay; the copies are never touched. 200 with how many. 404 as above. |
| `GET /api/v0/conversions/profiles` | any | The device profiles, sorted by label (case ignored), each in full (shape below). Answered whether conversion is on or not. |

The profiles list is one shape for every profile, every field always present
(null where it does not apply or the maker states no limit), so a page can lay
the devices side by side by format. `name`, `label`, `brand`, `model`,
`covers`, `source` and `plays` are what the Convert dialog and the Mac app read;
the rest was added beside them. The list stays sorted by label; each client
groups it by brand.

```json
{
  "name": "pioneer-cdj-3000",
  "label": "Pioneer DJ CDJ-3000",
  "brand": "Pioneer DJ",
  "model": "CDJ-3000",
  "maker": "AlphaTheta",
  "kind": "hardware",
  "covers": "CDJ-3000 playing from USB or SD, per its Instruction Manual (DRI1586A)",
  "source": "https://downloads.support.alphatheta.com/manuals/dj-players/CDJ-3000/CDJ-3000_DRI1586A_manual.pdf",
  "sources": [
    { "url": "https://downloads.support.alphatheta.com/manuals/...", "title": "CDJ-3000 Instruction Manual DRI1586A, \"Supported file formats\", printed page 13", "checked": "2026-12-05" }
  ],
  "plays": [
    { "format": "mp3", "lossless": false, "sampleRates": [44100, 48000], "bitDepths": null, "minBitrate": 32, "maxBitrate": 320, "note": null },
    { "format": "flac", "lossless": true, "sampleRates": [44100, 48000, 88200, 96000], "bitDepths": [16, 24], "minBitrate": null, "maxBitrate": null, "note": null }
  ],
  "losslessTarget": "aiff",
  "lossyTarget": "mp3",
  "maxChannels": 2,
  "id3Version": 3,
  "maxArtwork": null,
  "jpegArtworkOnly": false
}
```

- `brand`: the heading a device menu lists it under, the brand on the product
  ("Pioneer DJ"), or "Software" for every software profile. `model`: the name
  shown under that heading ("CDJ-3000"; for software, its full name).
- `kind`: `hardware` or `software`. `maker`: the company (AlphaTheta for its
  Pioneer DJ products).
- `sources`: every maker's document the limits came from, `checked` the day it
  was last read (`yyyy-MM-dd`); `source` is the first one's `url`.
- `plays`, one entry per format the device plays, in the maker's order:
  `format` (as `AudioFormats.Readable` names it: `aiff`, `wav`, `flac`, `alac`,
  `mp3`, `aac`, `ogg`, `opus`, `wma`, `ape`, `wv`); `lossless`; `sampleRates` in
  Hz; for a lossless format `bitDepths`, for a lossy one `minBitrate` and
  `maxBitrate` in kbps (the other pair is null); `note` where a limit is a
  choice rather than the maker's statement. A null list means the maker states
  no limit.
- `losslessTarget` and `lossyTarget`: what a lossless or lossy file the device
  cannot play becomes. `maxArtwork` (pixels, longer side) and `jpegArtworkOnly`:
  the cover it shows.

A target is either a device, `{ "profile": "pioneer-xdj-rx2" }`, or an exact
format, `{ "format": "aiff", "sampleRate": null, "bitDepth": 16, "bitrate": null }`
(null rate or depth: the source's; `bitrate`, 96 to 320, caps a lossy copy and
defaults to the configured `bitrate`). It is checked as the options are, and a
400 says what is wrong in words: "There is no device profile 'x'; the profiles
are ...", "Name either a device profile or a format in the target, not both and
not neither", "The target's sample rate must be one of 32000, 44100, 48000 for
mp3, or unset", "The target's bit depth must be one of 16, 24 for flac, or
unset", "The target's bitrate must be from 96 to 320 kbps". An exact format
applies to every file sent with it, whatever its format and whatever the rules
(the files were chosen for it); tags and covers follow the options. Without a
target, the configured one applies: with `custom`, each file by the rule for its
format. **Never upwards holds per file
exactly as for the configured target**: the rate, depth and bitrate asked for
are ceilings (a file below one keeps its own), a lossy copy is held to the
file's own bitrate, and what lowering cannot meet -- a lossless format for a
lossy file, a lossy file whose bitrate cannot be read, a rate the format has
only above the file's -- is refused for that file with its reason. A queued file keeps the target it
was asked for; one queued without a target is converted for the configured target
as it is when its turn comes.

Each row of the downloads list also carries `conversionHistory`: every
conversion of its file, replacements and copies, oldest first, read for the
whole list in one query, and `[]` for a download never converted (see *The
history: replacements and copies*). A copy also says whether its file is
still there (`exists`), looked for on disk when the list is built, once per
copy. A step, with values absent where null:

```json
{
  "id": 12,
  "kind": "copy",
  "path": "/music/converted/Album/Track.aiff",
  "exists": true,
  "at": "2026-12-05T10:00:00Z",
  "target": { "chosen": "format", "format": "aiff", "sampleRate": 48000, "tags": true, "artwork": true },
  "from": { "name": "Track.flac", "size": 115000000, "container": "flac", "codec": "flac", "format": "flac", "lossless": true, "sampleRate": 96000, "bitDepth": 24, "floatingPoint": false, "bitrate": 2950, "channels": 2, "duration": 312.5 },
  "to": { "name": "Track.aiff", "size": 90000000, "container": "aiff", "codec": "pcm_s24be", "format": "aiff", "lossless": true, "sampleRate": 48000, "bitDepth": 24, "floatingPoint": false, "bitrate": 2304, "channels": 2, "duration": 312.5 }
}
```

A replacement has `"kind": "replace"` and no `path` or `exists`.

A copy is fetched by its step's id, `GET
/api/v0/transfers/downloads/{username}/{id}/copies/{copyId}/file` (read/write,
and only while `remote_file_retrieval` is on, as the download's own file is):
the server serves the path it recorded and nothing from the request, and only
from inside the downloads directory or the configured conversion directory
(`FileService.OpenFileWithin`, with the same checks as a downloaded file:
absolute, no traversal, contained before and after links are resolved). 404
for another download's step, a replacement, or a copy since moved or deleted;
403 for a recorded path outside those directories, or with retrieval off.

Where a download's conversion stands travels with the downloads list, as each
row's `conversion`: `state` (`queued`, `converting`, `done`, `left`,
`refused`, `failed`), `message`, `output` (the copy's path), `automatic`, `at`,
`source` and `copy`. Null for a row nothing has been asked of. A summary
(`source` or `copy`, here and in a preview) holds `format`, `lossless`,
`sampleRate`, `bitDepth` or `bitrate`, `description`, and for sizes: `size`
(bytes; a source's own, and a copy's once it is made, null while it is only
planned), `duration` (seconds; a planned copy's is its source's), `channels`,
and `artwork` (a source has a cover; a copy carries it). A download is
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

A download with converted copies kept beside it gets a muted `copy outline`
icon beside its name, its tooltip counting them and naming their formats ("2
converted copies: AIFF, MP3"); the row is otherwise the original's. Its details
popup has a Copies part, one block per copy: its date, what it was made for,
its settings, its file name and readings, and an action: **Show in Finder** in
the Mac app, **Download** in a browser where remote file retrieval is on. A copy
the list found gone says "moved or deleted" and offers nothing.

A download whose file a conversion replaced is shown as the file it is now, in
both views: its name (from `localFilename`), its Ext column, and sorting and
filtering by name or type use the converted file, while the Path column and the
filter's folder are still the peer's. A muted `history` icon beside the name
says so, its tooltip naming what was downloaded ("Converted from FLAC
(downloaded as Track.flac)"). The row's details popup lists the history, one
block per step: Downloaded (the peer's name, then the file as downloaded with
every reading), then each conversion with its date, what it was made for, its
settings, its file and, of that file's readings, those that changed; the last
is marked as the file now. The player plays it under its new name and type.
Rows never converted are as they were.

The dialog groups the files by extension (`.flac`, `.wav`, `.mp3` ...), up to
100 files, a replaced file by the type it is now. A file converted before says
so under its before box ("Converted before; the original download is gone"):
a new copy is made from it, and can be no better. Where the server converts by rules (`target: custom`), it first asks
the server what each file is (one preview with no target, which probes them),
and an extension holding two types is split: an M4A of ALAC and one of AAC are
two groups, `.m4a M4A (ALAC)` and `.m4a M4A (AAC)`, since each type has its own
rule. Each group gets its own choice, made one of three ways:

- **Exact format**: three labelled selects side by side: Format (AIFF, WAV,
  FLAC, ALAC: lossless; MP3, AAC: lossy; a lossy group is offered only MP3 and
  AAC), Sample rate ("Same as the source", or a rate the format takes), and for
  a lossless format Bit depth ("Same as the source", 16, 24, and 32 for AIFF and
  WAV) or for a lossy one Bitrate (320 down to 96 kbps). That the server never
  raises a file to meet a value is said once, in the apps' Conversion tab.
- **Compatible with**: a device, from `GET /conversions/profiles` (so a profile
  added later appears with no change here). The Device menu has a heading per
  brand (AlphaTheta, Denon DJ, Pioneer DJ, then Software) and that brand's
  devices under it, indented, by model; closed, it shows the chosen device's
  full label ("Pioneer DJ XDJ-RX"). A heading cannot be chosen, the arrow keys
  pass over it, and a screen reader hears each device with its brand ("Pioneer
  DJ, XDJ-RX") instead of the heading (`groupProfiles` in
  `lib/conversionChoices.js`).

The ways sit in one row under a "Convert to" label, as the selects sit under
theirs: **Your rule** (only where a rule covers the group's type), **Exact
format**, **Compatible with**, and, where the dialog has more than one group,
**Skip this file** or **Skip these 3 files** (with one group, skipping it leaves
nothing to convert, which is Cancel). Under Your rule the selects show the
rule's values, and changing one makes it a one-off Exact format. A skipped
group's settings stay as they were, greyed out; it asks the server nothing,
converts nothing and changes no saved choice, and pressing its way again brings
it back.

Each group's previews are asked again whenever its choice changes; an answer to
a choice no longer made is dropped. Convert sends, per group, only the files its
preview says will be converted, with that group's target. Its button names the
total ("Convert 3 files"), says "Nothing to convert" (disabled) where no file
would be, and "Checking files" while a group's answer is awaited.

An open menu draws past the dialog's edges as a native select does, on the
side of the window with more room, and may grow to all of that room, less a
small margin, so a long menu such as Device shows as much as fits. How depends
on the browser (`anchorsMenus` in `Conversion.jsx`, and the `@supports` rules
in `Conversion.css`, which ask the same question):

- **With CSS anchor positioning** (Chromium, and WebKit from Safari 26, so the
  Mac app): the browser places each menu against its select and the window
  (`position: fixed`, `position-area`, `position-try-fallbacks: flip-block`),
  and moves it to the other side as the dialog scrolls or the window changes.
  A menu may not shrink below its entries' height or a little under half the
  window, so it moves once the side it is on has less room than the other.
  The dialog grows with its content up to the window, 1rem from its top and
  bottom (Semantic's scrolling-modal margin), and only the content between the
  header and the buttons scrolls; a menu, placed against the window, is not
  clipped by it. The modal's `will-change` and the page dimmer's
  `perspective`, which would make a fixed menu fixed to them instead, are
  turned off for this dialog.
- **Without it**: the room is measured once, as a menu opens, and it opens
  toward the side with more. The dialog's content does not scroll, so no menu
  is clipped: a group's file list scrolls within the group past about a dozen
  files, and a dialog taller than the window scrolls with the page.

### Where each group starts

Where the server converts by rules, a group starts from the rule for its type,
as the exact format that rule writes (its format, rate, depth and bitrate), with
Your rule pressed; changed, it is a one-off, not remembered, so the next
conversion starts from the rule again. A type in no rule starts from the choice saved
for its extension, or else is left as it is ("no rule converts M4A (ALAC)"), and
its head says nothing, or "Your saved choice" where it started from one. Where
the server converts for a device, a group starts from the choice saved for its
extension, or else that device. Compatible with, pressed, starts from the device
last picked there, in any group and on any visit (kept apart from the saved
choices), else the configured device, else the first. A choice is saved only when "Remember this
choice for .m4a files" is ticked, under a group with no rule; the box starts
ticked where a choice is already saved, and unticked it forgets it when Convert
is pressed. (Saved in the page's own storage, in a browser or the Mac app
alike, so the words name neither.) There is no explanation above the groups. The
rules are read from the options (`transfers.conversion.rulesInEffect`), never
kept in the browser.

### Choices remembered per extension

On Convert, the choice of each group whose type has no rule is remembered for
its extension (every group's, where the server converts for a device). They are
kept in `localStorage` under `slskd-conversion-choices`, one entry per
lower-case extension, as the player keeps its volume, and the dialog says where
each type starts. Everything that reads or writes them is
`src/web/src/lib/conversionChoices.js` (`choiceFor`, `rememberChoice`), so they
could move to the server without the dialog changing. Every read is checked for
shape: an entry written by an older version, by hand, or naming a profile that
no longer exists reads as nothing, and the group starts as if none were there.

### The Mac app's Conversion tab

Settings, Conversion, in the Mac app:

- At the top, "Offer to convert finished downloads", and the one place the
  never-upwards rule is stated: a copy is never at a higher sample rate, bit
  depth or bitrate than its source, a lossy file never becomes a lossless one,
  and every limit on the tab is a ceiling a file already under keeps its own.
- **Convert for**: a DJ player (from the server's profiles, under a heading per
  brand and by model, as the web Device menu; closed, the picker names the whole
  device where macOS 15 or later lets it, and the model alone on macOS 14), or
  "A format of my choosing", which shows the rules. Each rule is a section,
  "Rule 1", "Rule 2"
  ...: "When a file is" with a tick box per type (FLAC, WAV, AIFF, M4A (ALAC),
  M4A (AAC), MP3, OGG, Opus, WMA, APE, WavPack), "Convert to" the format, then
  that format's ceilings: "Bit depth, at most" (keep the file's own, 16, 24, and
  32 for AIFF and WAV) for a lossless format, "Sample rate, at most" (keep the
  file's own, or 44.1 to 192 kHz; MP3 up to 48, AAC up to 96), and "Bitrate, at
  most" (320 down to 96 kbps) for MP3 and AAC; and Remove Rule. A type another
  rule has is greyed out and reads "FLAC, in rule 1". Add Rule adds one with the
  first type no rule has ticked, or none when every type has a rule.
- **As downloads finish**: converting each download as it finishes, by its rule
  or for the player.
- **Copies**: where they go, the original, tags and cover.

The app sends the rules as `SLSKD_CONVERSION_RULES` (`none` when there are
none), only when they differ from the server's default rule, FLAC to AIFF.
Settings saved by an older app, with one format and a bitrate, are read as the
one rule it always sent: FLAC to that format, at that bitrate. Where
`slskd.yml` sets rules of its own (`transfers.conversion.custom.rules`), which
win, the tab says so under "Convert for", with the rules the server has.

The Windows app's Settings has the same Conversion tab, and sends the same
variables the same way (`windows/App/SettingsConversion.cs`,
`windows/Core/Conversion.cs`).

## On completion

`ConversionService` subscribes to `DownloadFileCompleteEvent`, raised once the
file has been moved into place and its path recorded. With `enabled` and
`on_completion` both on, at the time each download finishes, it queues that
download (`automatic: true`) for the configured target: with `custom`, by the
rule for its format, and a format in no rule is left as it is. A file that is
not audio (a cover, a cue sheet) is skipped without a status. With either off the handler returns at once; the only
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

### The history: replacements and copies

Every conversion that writes a file is recorded as a step in the download's
history, in the transfers database (table `ConversionSteps`, migration
`Z2026_12_05_ConversionStepsMigration`), so it outlives a restart; the status a
row shows while converting is held in memory only. A step holds its kind, when
it happened, what the file was made for, and both files as ffprobe read them.
Two kinds:

- **`replace`** (`original: replace`): the copy takes the download's place. Its
  record (`LocalFilename`) names the copy, and the original is gone. The step's
  two files are the one replaced and the one it became; the first replacement's
  file replaced is what was downloaded. The peer's own name for the file
  (`Filename`) is never changed. Converting again converts the file the
  download names now, so FLAC to ALAC, then ALAC to AIFF, is two steps, the
  second starting from the first one's result.
- **`copy`** (`original: keep`, beside the original or in the folder of its
  own; or a `replace` or `remove` whose original could not be deleted): the
  download's file is untouched, and the step records the copy's absolute path
  on the server (`Path`), with the original's readings and the copy's. Without
  it, nothing would know where the copy went once the status in memory is
  forgotten.

A successful `remove` records nothing: the record still names the deleted
original, which its row already marks as missing. A failure to write a step is
logged and does not fail the conversion.

A download's history goes when the download does: removing or pruning it
deletes its steps, copies included, with those of any other download no longer
listed, such as one a new download of the same file replaced
(`ConversionHistory.DropRemoved`). **The copies' files are never deleted**, not
even when a removal deletes the download's own file: they are the user's own
files, made at their asking, outside the download. Once the download is
removed, cratedig no longer lists them.

Each row is one step: `Id` (orders a download's steps, and names a copy to the
API), `TransferId`, `ConvertedAt` (UTC), `Kind` (`replace` or `copy`), `Path`
(a copy's; null for a replacement), and three JSON documents in columns of their
own, in the API's shape below: `Target`, `FromFile` and `ToFile`. Documents rather than a
column per reading, so a reading added later needs no migration.

- **The target**: `chosen` (`profile`, `rule`, or `format` for an exact format
  chosen in the dialog); `name` (the profile's label, or the rule in words,
  "FLAC to ALAC"); `profile` (the profile's name); `format` written; the
  ceilings in force for this file, `sampleRate` (Hz), `bitDepth` (lossless
  formats) and `bitrate` (kbps, lossy formats), each absent where there was
  none; and `tags` and `artwork`, whether they were carried over. A profile's
  ceilings are its own limits in the format written.
- **Each file**: `name`, `size` (bytes), `container` and `codec` as ffprobe
  names them, `format` as conversion names it, `lossless`, `sampleRate`,
  `bitDepth` (lossless) and `floatingPoint`, `bitrate` (kbps: the audio
  stream's, or the container's where the stream gives none, so a FLAC's is
  recorded too), `channels`, `duration` (seconds). The copy's readings are
  the probe that checked it, so they are the file as it is, not the plan.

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
- **Windows app**: its bundled ffmpeg is built by `bin/build-ffmpeg-windows`,
  also with LAME 4.0 linked statically, and enables the same encoders and
  muxers for conversion.
- **Any other build** missing an encoder or muxer fails cleanly: ffmpeg's
  "Unknown encoder" or "format not known" on the row, and the original
  untouched.

## Files that are not downloads

Converting any audio file on the Mac, not only downloads, in the Mac app. Built
in slices (below): the server, the shell and the dialog are built; the list of
converted files is planned. The Windows app does the same with its own shell
(drops on the window and its file pickers; "Show in folder" where the Mac says
"Show in Finder"): see [plans/windows-app.md](plans/windows-app.md).

### What the user does

- **Drops files or folders on the app's window.** While a drag from Finder is
  over the window, the page shows a drop target ("Drop to convert"). On the
  drop, the Convert dialog opens with the files, grouped by format as for
  downloads. A folder brings the audio files inside it, including in its
  subfolders. A file the app cannot read is listed as skipped, with the reason.
- **Or chooses them:** File > Convert Files (⌘O) or the convert button at the
  left of the Downloads header opens the macOS file picker. Both, and the drop,
  only while conversion is on.
- **Or goes to Convert,** in the menu and the Go menu (`ConvertPage.jsx`): a
  place to drop files or choose them, in two tabs. **Convert**: while it is
  open, each drop or choice adds to its list instead of opening the dialog, so
  files can be gathered one at a time, from several folders; each can be taken
  off again. Clear and "Convert N files" sit in a bar kept at the bottom of
  the page while there are files (nothing shows when the list is empty);
  "Convert N files" opens the dialog with the whole list. Below the list, the
  batch converting now. **History** (`/convert/history`): what was
  converted since the app started, until Clear
  (`DELETE /conversions/files`) forgets those that have ended; their copies
  stay. Each finished row shows when it ended and how long it took ("15:42 ·
  took 3.2 s"; under 10 s one decimal, then whole seconds, then "1 min 12 s"),
  with the exact start and end, with seconds, in its tooltip; a failed row
  shows the time it failed. Each row has Show in Finder for the copy and Show
  original in Finder for the file it was made from. A file that was moved or
  deleted since (`copyExists` or `originalExists` false) has its button off,
  with the tooltip "This file was moved or deleted"; Finder is never opened on
  a missing path. The same holds for Show in Finder in the progress dialog.
  A file's bar fills to 100% and stays about a second (`HOLD_MS`) before the
  row shows it done, and the batch bar likewise before its final colour and
  words; this is display only and delays nothing. A failure shows at once.
  For downloads, the persisted history does not store the elapsed time (that
  would need a new column); the live status carries `startedAt` and `endedAt`. The Downloads header's convert button opens this page.
- Then everything is as it is for downloads: your rule, an exact format, or a
  device; never upwards; tags and cover carried over.
- Dropping files on the Dock icon, or "Open With" cratedig in Finder
  (`CFBundleDocumentTypes`), could come later and would use the same path.

### How the paths reach the server

A page never sees the path of a dropped file: the browser gives it the bytes
and a name, nothing more. The path has to come from the app itself, and that is
also what keeps this safe.

1. `PageWebView` (`macos/Sources/cratedig/FileDrag.swift`) accepts file drags
   from outside the app, alongside the drags out it starts already. Its own
   drags, dropped back on the page, still do nothing.
2. The shell sends the paths to a new route, `POST /conversions/files`,
   authorized with its own sign-in (`ServerController`, as at start-up).
3. The server expands folders, keeps the formats it can read, probes each file
   once, and returns an id for each file, held in memory for an hour.
4. The shell hands the ids to the page (`window.cratedig...`, as other shell
   events are), which opens the dialog with them.
5. `POST /conversions` and `POST /conversions/preview` take these file ids
   beside download ids.

The server converts only files registered this way (`ConversionFiles`), and
only while `transfers.conversion.files` is on: off by default, on in the
desktop preset. Registering takes the administrator role, which on the desktop
is the app's own sign-in. A folder brings the audio files under it, in name
order, leaving out hidden files and folders and links (which could lead out of
the folder, or round in a loop); at most 1000 files at once. A file is held for
an hour after it was last used, and registered again it keeps its id. The
option keeps all of this out of the Docker image, where the server is shared
and the paths are inside a container anyway.

A server started by an app that gave it a key (`CRATEDIG_HEALTH_KEY`, as the
Windows app does) takes these paths only from the app itself: the app's own
requests carry `X-Cratedig-App`, made with that key, and the page never sees
it (`DesktopApp`). Without the header, `POST /conversions/files` answers 403.
A server started without a key, as the Docker image and the Mac app start it,
takes them as before.

### Where the results go

- **Always a copy.** Never `replace` or `remove`: these are the user's own
  files, often in a music library, and cratedig did not make them.
- **Beside the original** by default, named as the original with the new
  extension; a name already taken gets " (converted)", as for downloads.
- **Or into a folder chosen in the dialog** ("Save to"), flat, for a batch
  bound for a USB stick: `directory` in `POST /conversions` and the preview, an
  absolute path to a folder that exists. It is used for these files only, never
  for downloads, and refused where `files` is off. On a server started with the
  app's key, it must also be a folder the app registered when the user chose it
  in its folder picker (`POST /conversions/folders`, with the app header).

### The record

- **While converting and right after:** the batch's progress, in the dialog
  that follows a drop and on the Convert tab: "Converting 3 of 10" over a bar
  for the whole, and a bar per file while it converts, from ffmpeg's own
  progress (`-progress pipe:1`, its time reached against the source's length,
  `progress` on the file's status, 0 to 1). Then each result, with "Show in
  Finder", or the reason a file failed (ffmpeg's words, three lines and the
  rest on hover). One watcher for the page (`lib/conversionWatch.js`) asks
  `GET /conversions/files` every half second until every file has ended, and a
  batch sent meanwhile joins it. Closing the dialog leaves the batch running
  and watched.
- **When the batch ends:** the page says so ("Converted 9 of 10, 1 failed"),
  and the Mac app sends a notification unless its window is being looked at
  ("4 files converted", or "3 converted, 1 failed" with "Open Convert to see
  why one failed"); clicking it opens Convert. When the notification goes out,
  the page shows no toast as well (`docs/desktop-app-plan.md`, "The page's
  toasts as notifications").
- **Afterwards:** each conversion is recorded as a step, as copies of downloads
  are, with no download. A "Converted files" list shows them, with both files'
  readings and Show in Finder, and the same "moved or deleted" mark when a copy
  is gone. Until then (slice 4), only the status held in memory knows where a
  copy went (`GET /conversions/files`).

### Decided

1. **The default destination** is beside the original; the dialog can name a
   folder instead.
2. **The "Converted files" list** is a tab on the Downloads page.
3. **The Docker image** does not get this in the first version. An upload (the
   browser sends the file, the copy comes back as a download) could come later.

### Slices

1. **Server** (built): the option, `POST` and `GET /conversions/files`, file
   ids and `directory` in `POST /conversions` and the preview, copies only;
   tests in `ConversionFilesTests.cs`.
2. **Mac shell** (built): drops on the window (`PageWebView` in
   `FileDrag.swift`), the file picker and File > Convert Files, the folder
   picker for "Save the copies", and handing the server's answer to the page
   (`window.cratedigConvertFiles`, `window.cratedigFilesOver`,
   `window.cratedigFolderChosen`).
3. **Web** (built): `ConvertFiles.jsx`, the drop target, the dialog with files
   (`ConvertDialog` with `standalone`, and "Save the copies"), the progress and
   results; tests in `ConvertFiles.test.jsx` and `conversion.test.js`.
4. **The "Converted files" list,** with the steps it lists (the history table
   keyed by download today, and pruned with them, so these need their own key).

## Later

- **Tags carried over in full** (parked 2026-12-06; measured then with the
  app's ffmpeg and these arguments). Today `-map_metadata 0` copies the file's
  tags and ffmpeg names them for the target, which leaves four gaps:
  - Ogg Vorbis and Opus keep their tags on the audio stream, so a copy of one
    has almost none (Opus to AIFF: 2 of 24); `-map_metadata 0:s:a:0` as well
    carries them.
  - DJ fields land as `TXXX` frames in ID3 (`TXXX:BPM`, `TXXX:INITIALKEY`,
    `TXXX:ISRC`, `TXXX:REMIXER`, `TXXX:GROUPING`, and `TRACKTOTAL` apart from
    `TRCK`) instead of `TBPM`, `TKEY`, `TSRC`, `TPE4`, `TIT1` and `TRCK` as
    `3/12`; the other way, an AIFF's `TBPM` and `TKEY` become Vorbis comments
    named `TBPM` and `TKEY` rather than `BPM` and `INITIALKEY`.
  - M4A keeps title to lyrics and the cover, but not BPM (`tmpo`), the track
    and disc totals, key, ISRC, label or remixer.
  - A cover from an AIFF or MP3 lands in FLAC as type "Other", not "Front
    cover".

  The planned fix reads every tag (file and stream), maps each to its
  standard name in the target format, passes them as `-metadata`, and sets
  the cover's type; a .NET tag library after ffmpeg would also cover M4A's
  free-form fields and ID3 in WAV, at the cost of a dependency.
- A capability check at start-up (`-encoders`, `-muxers`) so the dialog leaves
  out what this build's ffmpeg cannot write.
- Conversion state kept across restarts (today it is in memory; the copies
  stay).
- The remembered choices kept on the server, per user, rather than per browser.
- A rules editor in the browser, for the Docker image; today its rules are set in
  `slskd.yml`.
- An iPhone profile, once Apple's own pages settle FLAC and the Music app.
- A compatibility map in the web UI: every profile by format, with each format's
  limits, from `GET /conversions/profiles` (the shape above carries all of it).
- Dither when reducing bit depth (today ffmpeg truncates 24 to 16 bits).
- Removing folders `remove` leaves empty, as removal already does.
- A cap on the in-memory status table, and a way to cancel what is queued.

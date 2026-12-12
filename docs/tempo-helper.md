# Tempo: the `rbx-analyze` helper

cratedig's built-in analyser can put a track's tempo into its answer. The
measuring is done by a small executable, `rbx-analyze`, built from rbx-sdk at a
pinned tag and run as a child process, one file at a time. This page is the
single home for how that works: names, setting, pin, invocation, mapping,
build script, bundle, CI, fixtures, guard and licence. Other docs point here.

The answer's `tempo` block itself is part of the analysis contract:
[player-analysis-provider.md](player-analysis-provider.md#tempo). The setting
is in [config.md](config.md#audio-analysis).

The Mac app, the Windows app and the Docker image carry the helper when they
are built with it: see *Targets*. The Docker image builds it from rbx-sdk
itself, for Linux, when the build is given an rbx-sdk checkout (*In the Docker
image*).

## What is built so far

| Part | State |
|---|---|
| Server: the version check, the invocation, the mapping, the label, the store | Done (`src/slskd/Player/Builtin/TempoTool.cs`) |
| The web player: the tempo line in the findings | Done (`src/web/src/lib/player/tempo.js`) |
| The Downloads table: a BPM column, sortable, read from the stored analysis when the list is served (`AnalysisStore.TempoOf`; it never runs the helper) | Done |
| The file's own BPM tag: read, and shown before the measured tempo; the measured BPM written into files with none, behind `write_bpm` (*The BPM tag*) | Done |
| `bin/build-rbx-analyze`: `--print-tag`, `--print-repo`, `--prebuilt`, a build from source, `--verify`, `--target`, `--run-on-ssh` | Done |
| The Mac app: bundled, signed, checked, handed to the server, About line with the source link | Done, releases included (from 0.1.0) |
| The Windows app: laid out by `bin/build-windows --rbx-analyze`, or on a Linux build host by `bin/build-rbx-analyze --run-on-ssh` and `bin/build-windows --rbx`; handed to the server | Done, for builds of one's own |
| The Docker image: built from source in the image's build for `linux/amd64` and `linux/arm64`, checked, set as the image's default | Done, for builds of one's own |
| `THIRD-PARTY.txt` | Not yet |
| The source archive and `--check-source` | Not built: the source is offered through rbx-sdk's public repository instead (*The source archive*) |
| CI: `tempo.yml`, the helper built from rbx-sdk and the tempo tests run against it | Done |
| CI: `ci.yml`, every unit test (the player's among them, what `player.yml` was planned for) and the web app's on each pull request | Done |
| CI: the helper built for both Mac targets in `macos.yml`'s build job | Done |
| CI: `rbx-analyze.yml`, a helper job of its own in `macos.yml` | Not yet (parked) |
| Fixtures, `expected-tempo.json`, `bin/tempo-expectations`, the guard | Not yet |

A GPL-3.0 binary has to come with its complete source. The Mac app's releases
carry the helper from 0.1.0, and its source is offered through rbx-sdk's
public repository at the pinned tag: `SOURCE.txt`, the About window and the
release notes link to it. `bin/release-macos --publish` checks, without
credentials, that the tag's source archive can be downloaded from GitHub, and
refuses a published release that carries the helper otherwise; a draft, seen
only by the repo's owners, goes ahead with a note (*CI*). The Windows app's
workflow, `windows.yml`, builds without `--rbx-analyze` and publishes nothing.
No Docker image of cratedig is published, and one built with the helper is for
the person who built it, who has the source it came from.

## What the user sees

The player's findings (the sheet a quality badge opens) carry a line under the
summary: `Tempo: 128.00 BPM`, or for a tempo that changes
`Tempo: 120.00 BPM at the start, changing between 120.00 and 126.00 BPM`. An
answer under a `+t` label with no tempo (the helper failed, timed out, met an
unknown schema version, or found no beat) says `Tempo: not measured`. An
answer from an analyser that does not measure tempo has no line. The value is
shown as measured: half or double time is not corrected.

Where the file has a BPM tag of its own, that is the tempo shown instead, in
the findings, the Downloads table's BPM column and the row's details:
`Tempo: 124 BPM, from the file's tag`. See *The BPM tag*.

## Names and the version label

- `provider.name` is `cratedig`.
- `provider.version` is `cratedig-v<Q>` without a working helper and
  `cratedig-v<Q>+t<T>` with one. `Q` is the version of the quality rules
  (`BuiltinAnalyser.QualityVersion`, starting at 1). `T` is the version of the
  tempo expectations (`TempoTool.Version`, starting at 1). The answer's id stays
  `<audio checksum>-<label>`.
- The label is fixed once the check passes. It is not recomputed if the helper
  later disappears: that file just gets no tempo, until the next startup or
  setting change. A setting change re-runs the check, and analyses already in
  flight finish under the label they started with.
- The analysis id (`<checksum>-cratedig-v1+t1`) is never used in a URL or a file
  name.
- A **working helper**: the setting names an executable, and
  `<helper> --version` exits 0 within 10 seconds with one line matching
  `^rbx-analyze \S+ \(rbx-sdk \S+, upstream \S+\)$`. This is checked once while
  the server starts, and again when the setting changes. The line is logged. A
  helper that fails the check is no helper: one warning in the log, and the
  label has no `+t`.
- A new quality rule raises `Q`. A changed `expected-tempo.json` raises `T` (see
  *The guard*). An SDK bump that moves no number and keeps the upstream tag
  raises nothing.
- There is no alias for the old `slskd-v1`. On the first start with this change
  the store drops every `slskd-v1` answer, and downloads are analysed again as
  their rows are shown, as after any version change.

## The setting

`player.analysis.builtin.tempo_tool`, `--player-analysis-tempo-tool`,
`SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL`: the `rbx-analyze` executable, by name on the
`PATH` or by absolute path.

- **Default empty: no tempo, label `cratedig-v<Q>`.** Null, empty and
  whitespace all mean no helper. The Docker image sets it to its own helper
  (*In the Docker image*), and the Mac and Windows apps to theirs.
- Read only when `player.analysis.source` is `builtin`.
- Not validated as an option. The check above decides whether it is a helper.
- There is no switch that turns tempo on or off apart from this path. The tempo
  is measured only as part of the quality analysis.

## The pin

`rbx-sdk.env`, at the repository root, holds the rbx-sdk release the helper is
built from:

```
RBX_SDK_TAG=v0.4.2
```

- Exactly one line contains the marker `RBX_SDK_TAG=`, holding exactly one tag
  `v<N>.<N>.<N>[-<pre>]`. Comments never contain the marker.
- The file is **never sourced by a shell**. `bin/build-rbx-analyze` reads it
  with the fixed pattern `^RBX_SDK_TAG=(v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.]+)?)$`
  and fails unless exactly one line matches. Workflows ask the script
  (`--print-tag`) rather than parse the file themselves.
- The pinned tag must contain `tools/rbx-analyze` and `scripts/build-helper.sh`.
  `v0.4.2` does, and builds for Apple Silicon, Intel Mac and Windows x64 (see *Targets*).

`rbx-sdk.consumer`, also at the root, declares the pin to rbx-sdk's consumer
bump (`scripts/bump-consumers.sh`, format version 1):

```
version 1
pin rbx-sdk.env 1 RBX_SDK_TAG=
gate none
```

`gate none`: the gate needs an Apple Silicon Mac, so the bump's pull request
runs the `tempo.yml` workflow, which is the gate. There are no `lock` or `copy`
lines: cratedig has no Cargo manifest, and the toolchain comes with the rbx-sdk
checkout.

The pin moves by the consumer bump, or by hand in a pull request of its own
that changes `rbx-sdk.env` and nothing else.

## The invocation

The one definition, used by the server and by the expectations script:

```
<helper> --steps bpm --preset rekordbox -- <absolute path>
```

- One file per run, at the lowest CPU priority, started **after** the ffmpeg
  decode has finished.
- The step and the preset are named even though they are the defaults, so a
  later SDK default cannot move the numbers unnoticed. `--` keeps a path that
  starts with `-` a path.
- Kept from the answer: the BPM, whether the tempo is constant, the confidence
  and the segments. No beat grid, no key.
- **Timeout: a fixed 60 seconds from the helper's start.** It starts after the
  decode, so the file has just been read and is warm in the page cache. The
  helper decodes it again itself and analyses the head: well under a second for
  a track and a few seconds for a long mix, even at idle priority. Sixty
  seconds leaves a wide margin and caps what a stuck helper can add to an
  answer at one minute.

| Exit | Means | `tempo` | Logged |
|---|---|---|---|
| 0 | analysed | from the line, if it passes the mapping below | a rejected line: warning |
| 1 | the file could not be decoded (a `failed` line) | none | debug, with `error.kind` |
| 2 | usage error (a bug on cratedig's side) | none | warning |
| 3 | output failure | none | warning |
| other, killed, timeout, cannot start | | none | warning |

If the helper is missing, times out or fails, `tempo` is left out and the rest
of the answer stands. A tempo that failed on one file leaves an answer that is
stored like any other.

## From the helper's line to the `tempo` block

The same rule in C# and in the expectations script. The block is filled **only**
from exit 0 with exactly one line, `schema_version` 1, `status` `analyzed` and
`bpm.status` `ok`. Any missing or out-of-range field means no tempo. The echoed
`path` is not compared: one file per run makes it redundant, and it is lossy
UTF-8, so a file name that is not valid UTF-8 would lose its tempo for nothing.

| Contract field | From the helper's `bpm` step |
|---|---|
| `bpm` | `bpm_x100 / 100` (Rekordbox's own precision); `bpm_x100` must be above 0 |
| `constant` | `constant_tempo` |
| `confidence` | `round(confidence * 100) / 100`; must be within 0 to 1 |
| `segments[].from`, `.to` | `round(from_ms) / 1000`, `round(to_ms) / 1000`; `from <= to` |
| `segments[].bpm` | `round(bpm * 100) / 100`; above 0 |
| `segments` | At least one. An empty array means no tempo. The segments must be in order, each `from >= 0`; a violation means no tempo |

The confidence range is checked on the raw value, before rounding. The top-level
`bpm` (from `bpm_x100 / 100`) is authoritative; a segment's `bpm` may differ
from it by rounding.

`round` is round-half-to-even on the scaled value (Python's `round`, C#'s
`Math.Round(x, MidpointRounding.ToEven)`), then one division. Results are
compared as numbers (parsed doubles), never as text. `first_beat_ms` and `beats`
are not carried. There is no octave correction: a track Rekordbox shows at 86
may be measured at 172, and both are recorded as measured.

## The BPM tag

A downloaded file's own BPM tag is read and shown first; the measured BPM is
written into a file that has none, when the setting below is on. Code:
`src/slskd/Player/BpmTags.cs` (reading and writing a tag),
`src/slskd/Transfers/DownloadFileBpm.cs` (what the list knows of each file's
tag), `src/slskd/Player/BpmTagWriter.cs` (the writer and its safety).

### Reading

| Format | Field |
|---|---|
| MP3, AIFF, WAV (and any file with an ID3v2 tag) | ID3v2 `TBPM` |
| FLAC, Ogg Vorbis, Opus | Vorbis comment `BPM`, or `TEMPO`, which some taggers use |
| M4A (AAC or ALAC) | `tmpo` |
| APE, WavPack, Musepack | APE `BPM` |
| WMA | `WM/BeatsPerMinute` |
| Matroska and the rest | whatever TagLib reads as the BPM |

- A decimal point or a comma; up to two decimals are shown. A field that holds
  no tempo (blank, `0`, words, above 999) shows nothing, and still counts as a
  field: a measurement is never written over it.
- Read in the background, two files at a time, when the list first shows a
  finished download whose file is there, and kept in memory. After ten minutes
  an answer is looked at again by the file's size and modification time alone,
  and the tags are read again only where one of them has moved. The list never
  waits for a read.
- The list carries `bpmTag` (the tag's value), `bpmTagMeasured` (its marker
  agrees with it) and `bpmFrom` (`tag` or `measured`: the one shown) beside the
  measured `bpm`, `bpmLow` and `bpmHigh`. The analysis response carries
  `fileTag: { bpm, measured }` beside the document, not in it.

### What is shown

- **The tag where the file has one, and the measured tempo only where it has
  none.** A tag that is the measurement itself (its marker agrees with it) gives
  way to the measured tempo it was rounded from, which has the hundredths. The
  BPM column sorts on the tempo it shows.
- A tag is shown with the digits it holds: `128`, `127.50`. A measured tempo
  keeps its two decimals and its tilde where it changes.
- **Where the tag and the measured tempo clearly disagree, both are shown.**
  They agree where the tag is within one beat of the measured tempo, of twice it,
  or of half it. One beat, because a tag holds whole beats and a tagger may round
  or cut (127.98 is tagged 128 or 127); twice and half, because half and double
  time are one tempo counted two ways. The details popup then says
  `124 BPM, from the file's tag. Measured: 98.40 BPM, which does not match it`,
  and the findings `Tempo: 124 BPM, from the file's tag; measured 98.40 BPM,
  which does not match it`.
- The player's tempo control still starts from the measured tempo.

### Writing

`player.analysis.builtin.write_bpm`, `--player-analysis-write-bpm`,
`SLSKD_PLAYER_ANALYSIS_WRITE_BPM`. **Off by default**: a server writes nothing
to anyone's files unless asked. **On in the desktop preset**, where the files are
the user's own. Read only when `player.analysis.source` is `builtin`.

| Format | BPM | Marker |
|---|---|---|
| MP3, AIFF, WAV | ID3v2 `TBPM` | `TXXX:BPM_MEASURED` |
| FLAC, Ogg Vorbis, Opus | Vorbis comment `BPM` | Vorbis comment `BPM_MEASURED` |
| M4A | `tmpo` | `----:com.apple.iTunes:BPM_MEASURED` (the freeform field MP4 taggers keep their own fields in) |

The other formats are read and never written. An ID3v2 tag the file gets is
version 2.3, which DJ software reads; one it has keeps its version, except 2.2,
which is lifted to 2.3.

The rules, which any BPM writer on the same files can share:

- **Only where the file has no BPM field and no marker.** A marker with no BPM
  beside it is a measured tag someone removed, and is left so.
- **Only from the helper's measurement**: the built-in analyser's answer under a
  `+t` label (the helper reported `ok`), whose id is the checksum of the audio.
  The file is written only while its audio still has that checksum, so a file
  another download put at the same path since is not.
- **Whole beats**, rounded to the nearest, a half up. The marker holds the
  measured tempo with up to two decimals (`127.98`). A marker agrees with a tag
  where the two are no more than half a beat apart; once anything writes another
  BPM they no longer agree, and nothing has to clear the marker.
- **A tempo that changes is not written**, with one exception: the helper calls
  any drift between its segments a change, so where every segment rounds to the
  same whole beat as the tempo at the start, that whole beat is true of the whole
  track and is written. Anything more is a tempo one number cannot hold, and a
  library reading it would match the wrong part of the track.
- **Once per download, ever**, recorded in the `BpmTagWrites` table of the
  transfers database. A tag another tool writes over it later, or removes, is
  never touched again.

How it is written, and what keeps the file safe:

1. **Not while the file is in use**: while it is being uploaded (from the moment
   the upload finds it on disk to the moment the upload ends), while its
   conversion is queued or running, and for 30 minutes after the player last
   served it, its audio or its waveform. A file in use is tried again a minute
   later, for as long as the server runs; the list offers it again after a
   restart.
2. **Two copies** in `bpm-tags` under the application's data directory: one is
   tagged with TagLib, read back, and its audio checksummed with ffmpeg
   (`-c copy -f hash`: the coded packets, which a tag is not part of) against the
   analysis's; the other is the file as it was.
3. **In place**: the file is opened exclusively, never copied over and renamed,
   so its inode stays and a hard link another tool made sees the tag too. On
   macOS and Linux the open takes an advisory lock that the upload's stream and
   the player's take shared, so a file one of them has open is tried later. The
   file must still be the size and time it was copied at. Only the bytes that
   differ are written (for a tag that fits the room it had, a few hundred), and
   the whole file is then compared with the tagged copy.
4. **A write that fails leaves the file as it was**: the bytes are put back from
   the copy, and a warning says why. A note beside the copies, kept until the
   end, lets the next start put back a file whose write a crash interrupted;
   one written by something else since is left, and its copy kept and named in
   the log.
5. TagLib 2.3.0 adds an AIFF's or WAV's `ID3 ` chunk without growing the `FORM`
   or `RIFF` chunk around it, which leaves the tag outside the file for every
   other reader. The container's size is fitted to its chunks after it saves.

What a write changes for the rest of cratedig:

- **The analysis**: kept by download, and its id is a checksum of the coded
  audio, which a tag does not change. Nothing is analysed again, and an analysis
  made again (after *Clear Audio Analysis*) has the same id and is not written
  again.
- **The player's cache** (the waveform and transcodes, keyed by path, size and
  modification time): moved to the file's new identity, since the audio is the
  same.
- **Durations** (keyed by path and the download's recorded size): unchanged.
- **Compare** and the analysis's few-minute cache (by path, size and time):
  asked again on their next use; the stored analysis comes first.
- **Shares**: the share index keeps the old size until the next scan. An upload
  of the file finds the new size on disk and asks for a scan, as it does for any
  file retagged by hand.
- The modification time moves, so a library that watches it reads the new tag.

## The build script

`bin/build-rbx-analyze`, one script for a person and for CI.

| Mode | What it does |
|---|---|
| `--print-tag` | Prints the pinned tag and nothing else. |
| `--print-repo` | Prints rbx-sdk's public repository, `https://github.com/deviationist/rbx-sdk`, where the helper's source is offered, and nothing else. `SOURCE.txt` and `bin/release-macos` take it from here. |
| `--prebuilt FILE [--source DIR] [--output OUT]` | Takes a helper built elsewhere by rbx-sdk's `scripts/build-helper.sh` (its CI artifact, or a person's build), with `FILE.sha256` beside it as that script writes it. Refuses a file not named `rbx-analyze-<version>-<target>[.exe]` for the pinned version and the target, a `.sha256` that names another file or does not match, and a binary built for another architecture. The notices still come from an rbx-sdk checkout at the tag (`--source`, or the clone below), which the same checks apply to. Otherwise as a build. |
| `[--source DIR] [--output OUT]` | Builds. With `--source` it uses that rbx-sdk checkout (CI: checked out by `actions/checkout`). Without it, it clones rbx-sdk at the tag from `RBX_SDK_URL` into `dist/.build/rbx-sdk/<tag>`, with the person's own access. Either way it refuses a checkout whose `HEAD` is not the tag's commit or whose `[workspace.package] version` is not the tag without the `v`. Then it installs the toolchain there with `rustup`, runs rbx-sdk's `scripts/build-helper.sh --target <target> --out <work>` (on macOS with `MACOSX_DEPLOYMENT_TARGET` set to the app's minimum, 13.0; for Windows with the C runtime linked statically), checks the `.sha256` with `shasum -a 256 -c` (or `sha256sum -c`), and checks that the version line names `rbx-sdk <tag without v>`. It writes `OUT/` and `OUT.source/` (below; not yet) and `OUT.built-by` (one SHA-256 of `rbx-sdk.env` and the script, concatenated). Default `OUT`: `dist/macos/rbx`, where `bin/publish-macos` keeps it. `RBX_SDK_URL` defaults to rbx-sdk's SSH address. |
| `--verify OUT` | Checks a folder this script wrote: every file below present, the checksum matches, the architecture is `TARGET`'s, `VERSION` and the binary's own `--version` agree and name the pinned SDK version. With `--target`, also that `TARGET` is that one. |
| `--target TRIPLE` | With any mode but `--print-tag`: `aarch64-apple-darwin` (the default), `x86_64-apple-darwin`, `x86_64-pc-windows-msvc`, `x86_64-unknown-linux-gnu` or `aarch64-unknown-linux-gnu`. The helper is run to check its version line, so a target is laid out only where its binary runs (*Targets*). |
| `--run-on-ssh HOST` | For `x86_64-pc-windows-msvc` away from Windows: the version line is checked on a Windows machine reached over SSH (as `ssh` takes `HOST`, landing in PowerShell). The `.exe` is copied into that user's folder under a name of its own, run with `--version`, and removed whether it ran or not. `CRATEDIG_WINDOWS_SSH` does the same when the option is not given. Works with a build, `--prebuilt` and `--verify`. |
| `--check-source ARCHIVE` (not yet) | Unpacks the source archive into a temporary folder and builds `rbx-analyze` from it offline (`cargo build --release --locked --offline`, with an empty temporary `CARGO_HOME`), then checks that this build's `--version` equals the shipped one. Proves the archive is complete. |

Any failure prints one `build-rbx-analyze:` line and exits 1. The script never
reads a secret.

### The bundle

`OUT/`, and `Contents/Resources/rbx/` in the app:

| File | What |
|---|---|
| `rbx-analyze`, `rbx-analyze.sha256` | the helper and its checksum (`rbx-analyze.exe` for Windows) |
| `VERSION` | its `--version` line |
| `TARGET` | the target it is built for (in the app: each target it holds, one per line) |
| `COPYRIGHT` | rbx-sdk's notice, unchanged |
| `LICENSE.GPL-2.0` | rbx-sdk's `LICENSE` |
| `LICENSE.GPL-3.0` | the GPL-3.0 text (the binary's licence), from this repository's `licenses/GPL-3.0.txt` (added with the build script) |
| `Cargo.lock` | rbx-sdk's, at the tag: every dependency and version built |
| `THIRD-PARTY.txt` (not yet) | every crate linked into the helper: name, version, licence, repository, and its licence files |
| `SOURCE.txt` | the source pointer, below |

`rbx-analyze.sha256` stays out of the app: signing rewrites the binary, so the
checksum describes it only before the app's signature. `SOURCE.txt` records it
as that.

`SOURCE.txt` names: the helper version and target; the rbx-sdk tag and commit;
the rbxport tag and repository (unmodified); `scripts/build-helper.sh` at that
tag, run by `bin/build-rbx-analyze` in cratedig; the binary's SHA-256 before
signing; that the binary is GPL-3.0-or-later and why (see *Licence*); and where
the complete source is, on a line of its own, `Source: <repo>/tree/<tag>`
(rbx-sdk's public repository at the tag, from `--print-repo`), followed by the
tag's `.tar.gz` on GitHub. The app's About window links to that line.

### The source archive

Not built. For 0.1.0 the owner chose to offer the source through rbx-sdk's
public repository at the pinned tag instead (`SOURCE.txt`'s `Source:` line).
What follows is the design kept in case that stops being enough, for example
if the repository were no longer public.

`OUT.source/` would hold `rbx-analyze-source-<tag>.tar.gz` and its `.sha256`. It is
never copied into the app. It contains:

- rbx-sdk at the tag (`git archive` of the checkout);
- `vendor/`, from `cargo vendor --locked`: every Rust dependency, rbxport's
  crates included;
- the cargo configuration that points the build at `vendor/`;
- rbx-sdk's `Cargo.lock` and `rust-toolchain.toml`;
- cratedig's `bin/build-rbx-analyze` and this page;
- `BUILD.txt` with the offline build command.

The release workflow would attach this archive to every release that carries
the helper, and `SOURCE.txt` and the app's About line would point at it.

### In the Mac app

The app copies the helper into `Contents/Resources/rbx/`, signs it one binary at
a time innermost first (as it does ffmpeg), then the app, and checks the app
strictly, also inside the `.dmg`; it then checks the signed helper on its own
and that its `--version` is still the line `bin/build-rbx-analyze` checked.
`ServerController.swift` passes
`SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL=<app>/Contents/Resources/rbx/rbx-analyze` when
that file is in the bundle (a `--no-tempo` build sets nothing). The About line
names the helper and its licence, and links to its source: the first
`Source: https://…` line of the app's `SOURCE.txt` (none for a helper laid out
before that line existed).

How a person builds the app with it:

```
bin/build-macos --rbx-analyze <downloaded rbx-analyze-<version>-aarch64-apple-darwin> \
  --rbx-analyze <downloaded rbx-analyze-<version>-x86_64-apple-darwin>
bin/build-macos                       # later builds keep dist/macos/rbx while the pin and the script are the same
bin/build-macos --no-tempo            # an app without the helper
```

Each `--rbx-analyze` is matched to its target by its name (a folder, by its
`TARGET`). With no helper in `dist/macos/rbx/<target>` and no `--rbx-analyze`
for it, `bin/publish-macos` builds one from source, which needs `cargo` and
read access to rbx-sdk.

### In the Docker image

The `Dockerfile`'s `rbx-analyze` stage builds the helper from source with this
script, for the platform the image is built for, and the image carries the
folder the script writes (the bundle above) at `/slskd/rbx/`. The image sets
`SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL=/slskd/rbx/rbx-analyze`, beside
`SLSKD_PLAYER_ANALYSIS_SOURCE=builtin`; what those defaults are and how to
change them is in [config.md](config.md#audio-analysis).

rbx-sdk is not public, so the build cannot fetch it. It is handed a checkout at
the pinned tag (`bin/build-rbx-analyze --print-tag`), with its `.git`, as a
build context named `rbx-sdk`:

```
git clone --depth 1 --branch "$(bin/build-rbx-analyze --print-tag)" <rbx-sdk> ../rbx-sdk
docker build --build-context rbx-sdk=../rbx-sdk \
  --build-arg VERSION=<upstream version>.65534-fork -t cratedig:local .
```

- The stage runs on the platform the image is for, not the build machine's,
  because the script runs the helper to check it. A `linux/arm64` image built
  on an x86-64 machine builds the helper under emulation, which is slow.
- It starts from the official `rust` image at the version rbx-sdk's
  `rust-toolchain.toml` names, on Debian bookworm, whose C library is older than
  the runtime image's Ubuntu noble, so the binary runs there. `rustup` installs
  the toolchain's components from that file.
- The script's own checks run as for the Mac (the checkout at the tag, rbx-sdk's
  `scripts/build-helper.sh` with its click-track self-check, the checksum, the
  architecture, the version line against the pin), then `--verify` on the folder
  it wrote. Any failure fails the image's build.
- **Without the `rbx-sdk` context**, the stage says so and leaves the folder
  empty, and the image builds as before, with no helper. The server then logs
  one warning at start (the helper did not answer its version check) and
  analyses under the label without `+t`. Giving the container
  `SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL=` (empty) leaves that warning out. The
  build still fetches the `rust` image for the empty stage.
- The helper and its notices add about 5 MB to the image (measured on
  `linux/arm64`).
- A platform other than `linux/amd64` and `linux/arm64` gets no helper, the
  same way.

## Targets

rbx-sdk builds the helper for three targets (its `docs/helper.md`, *Targets*;
its `.github/workflows/helper.yml` builds all three). Its
`scripts/build-helper.sh` also builds for the machine it runs on, which is how
the two Linux targets are built, inside the Docker image's build; rbx-sdk's own
CI does not build them. Every build gives the same JSON lines, exit codes and
version line, so the server needs nothing per target.

| Target | File | Runs on | In cratedig |
|---|---|---|---|
| `aarch64-apple-darwin` | `rbx-analyze-<version>-aarch64-apple-darwin` | Apple Silicon | The Mac app, joined with Intel's into one universal file |
| `x86_64-apple-darwin` | `rbx-analyze-<version>-x86_64-apple-darwin` | Intel Macs; Apple Silicon only under Rosetta 2 | The Mac app, joined with Apple Silicon's |
| `x86_64-pc-windows-msvc` | `rbx-analyze-<version>-x86_64-pc-windows-msvc.exe` | Windows x64; no VC++ redistributable needed | The Windows app |
| `x86_64-unknown-linux-gnu` | `rbx-analyze-<version>-x86_64-unknown-linux-gnu` | Linux x86-64 with glibc 2.36 or later | The Docker image for `linux/amd64` |
| `aarch64-unknown-linux-gnu` | `rbx-analyze-<version>-aarch64-unknown-linux-gnu` | Linux arm64 with glibc 2.36 or later | The Docker image for `linux/arm64` |

- **The universal Mac app** lays out both Mac targets, each in a folder of its
  own (`dist/macos/rbx/<target>`, checked by `bin/build-rbx-analyze`, Intel's
  under Rosetta 2 on Apple Silicon), and `bin/build-macos` joins them into the
  one file the app carries: `lipo -create -output rbx-analyze <arm64> <x86_64>`,
  signed like any other binary. One file at one path keeps `ServerController`
  as it is. The app's `TARGET` names both targets, and its `SOURCE.txt` holds
  both folders' texts, each with its own checksum. `bin/build-macos --arch arm64`
  (or `x86_64`) lays out and carries one target only.
- **The Windows app** takes the `.exe` through
  `bin/build-windows --rbx-analyze <rbx-analyze-<version>-x86_64-pc-windows-msvc.exe>`,
  which checks its name against the pin and its `.sha256`, and lays it out in
  `rbx\` beside the app with rbx-sdk's notices from a folder
  `bin/build-rbx-analyze` wrote for another target of the same tag
  (`dist/macos/rbx/<target>`, or `--rbx-notices`). A Mac or Linux cannot run
  the `.exe`, so its version line is checked only when the build runs on
  Windows; the server logs it at start. The app passes the path as
  `SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL` when the file is there, as the Mac app
  does. `TempoTool` refuses a path that is not fully qualified, which on
  Windows means a drive letter or a UNC path. Measured on the test VM: the
  helper's version line and BPM in the analyses and the player.
- **From a Linux build host** (or a Mac) the `.exe` is laid out by
  `bin/build-rbx-analyze --target x86_64-pc-windows-msvc --prebuilt <file>
  --output dist/windows/rbx`, with `--run-on-ssh HOST` or
  `CRATEDIG_WINDOWS_SSH` naming a Windows machine to run its version line on;
  the notices come from the rbx-sdk checkout at the tag, as for every target.
  `bin/build-windows --rbx dist/windows/rbx` takes that folder as it is: its
  target, its files and its checksum checked, its own notices and `SOURCE.txt`.
  The smoke run (`windows/Smoke/smoke.ps1`) then checks, where the app carries
  the helper, that the server logged its version line at start and that a
  click track recorded as a finished download reads 128 BPM.

## CI

**What runs now** is `.github/workflows/tempo.yml`: one job, `helper`, on
`macos-15`, on pull requests to `main` that touch the pin, the build script,
`MediaTool.cs`, `src/slskd/Player/Builtin/**`, `TempoToolTests.cs` or the
workflow, and by hand. It checks out cratedig, asks
`bin/build-rbx-analyze --print-tag`, checks out rbx-sdk at that tag (with
`persist-credentials: false`), installs the toolchain from rbx-sdk's
`rust-toolchain.toml`, runs
`bin/build-rbx-analyze --target aarch64-apple-darwin --source dist/.build/rbx-sdk --output dist/macos/rbx`
and runs the `TempoTool` and
`BuiltinAnalyser` tests with `CRATEDIG_TEST_TEMPO_TOOL` set to that helper
(ffmpeg from Homebrew where the runner has none). It uploads nothing and
feeds no release.

**A release** made on the owner's Mac takes the helper built there or by
rbx-sdk's `helper` workflow ([build.md](build.md#releasing-the-mac-app)). **The
release workflow**, `.github/workflows/macos.yml`, started by hand, builds the helper itself, in
its `build` job on `macos-15` (Apple Silicon), which holds no secret (the
signing keychain and the update key are only in its `release` job):

1. `bin/build-rbx-analyze --print-tag`;
2. `actions/checkout` of rbx-sdk at that tag into `dist/.build/rbx-sdk`, over
   HTTPS with `persist-credentials: false`: rbx-sdk is public, so no key;
3. in that checkout, `rustup toolchain install` (rbx-sdk's
   `rust-toolchain.toml`) and `rustup target add x86_64-apple-darwin`. Rust and
   rustup are on GitHub's macOS 15 Arm64 image already
   ([its readme](https://github.com/actions/runner-images/blob/main/images/macos/macos-15-arm64-Readme.md),
   *Rust Tools*), so nothing third-party is added;
4. Rosetta 2, checked with `arch -x86_64 /usr/bin/true`. The image installs it
   (its template runs `install-rosetta.sh`); where it is missing the step
   installs it with `softwareupdate --install-rosetta`, as rbx-sdk's own
   `helper.yml` does, and fails if it still cannot run Intel code;
5. `bin/build-rbx-analyze --target <target> --source dist/.build/rbx-sdk
   --output $RUNNER_TEMP/rbx/<target>` for `aarch64-apple-darwin` and
   `x86_64-apple-darwin`, with no secret in its environment. The Intel helper
   is cross-built, and both of its runs, rbx-sdk's click-track self-check and
   the version line, go through Rosetta 2: a check that cannot run fails the
   release, never skips;
6. `bin/release-macos … --step build --rbx-analyze
   $RUNNER_TEMP/rbx/aarch64-apple-darwin --rbx-analyze
   $RUNNER_TEMP/rbx/x86_64-apple-darwin`, where `bin/publish-macos` checks both
   folders again (`--verify`) and `bin/build-macos` joins them into the
   universal file the app carries. The `release` job's `bin/sign-macos` then
   checks each half of the signed helper (Intel's under Rosetta 2).

A `desktop-v<version>-test` tag makes a draft, which goes ahead while rbx-sdk
is private; a `desktop-v<version>` tag makes a published release, which
`bin/release-macos` refuses until the tag's source archive can be downloaded
without credentials.

**Planned**, parked for now (the release's security changes wait):

- **`.github/workflows/rbx-analyze.yml`**: reusable (`workflow_call`, input
  `check-source`, the one secret passed explicitly) and `workflow_dispatch`. One
  job, `helper`, on `macos-15`, with `permissions: contents: read` and no secret:
  1. check out cratedig (`persist-credentials: false`);
  2. `bin/build-rbx-analyze --print-tag`;
  3. `actions/checkout` of rbx-sdk at that tag, `persist-credentials: false`,
     `path: dist/.build/rbx-sdk`;
  4. `bin/build-rbx-analyze --source dist/.build/rbx-sdk --output dist/rbx-analyze`;
  5. with `check-source`: `bin/build-rbx-analyze --check-source …`;
  6. upload `dist/rbx-analyze` and `dist/rbx-analyze.source` as the artifact
     `rbx-analyze`.
- **`macos.yml`**: its `helper` job calls the reusable workflow with
  `check-source: true`. The `release` job has `needs: helper`, downloads the
  artifact and passes the directory down (`bin/release-macos … --rbx-analyze
  DIR`), where `publish-macos` runs `--verify` on it. The release job holds the
  signing and update keys; the helper job holds none. **No cargo build runs with a signing key,
  keychain or update key in its environment.**
- **`tempo.yml`** grows to: on pull requests to `main` and `workflow_dispatch`, with a
  path filter: `rbx-sdk.env`, `bin/build-rbx-analyze`, `bin/tempo-expectations`,
  `bin/check-tempo-version`, `tests/fixtures/tempo/**`,
  `src/slskd/Player/Builtin/Tempo*`, `src/slskd/Player/Builtin/Report.cs`,
  `tests/slskd.Tests.Unit/Player/Tempo*`, `.github/workflows/tempo.yml` and
  `.github/workflows/rbx-analyze.yml`. Jobs: `helper` (the reusable one),
  `expectations` (`macos-15`, `needs: helper`, no secret) and `guard`
  (`ubuntu-latest`, no secret).
- **`player.yml`**: on pull requests to `main` touching `src/slskd/Player/**` or
  `tests/slskd.Tests.Unit/Player/**`: the Player unit tests on `ubuntu-latest`,
  no secret.

**No secret.** rbx-sdk is public (since 2026-12-11), so the checkouts in
`tempo.yml` and `macos.yml` use no credential. The read-only deploy key that
read it while it was private (`RBX_SDK_DEPLOY_KEY`) is deleted, from this
repository's secrets and from rbx-sdk. rbx-sdk's own dependencies (rbxport's
crates) come from a public repository over HTTPS and need no credential either,
so a pull request from a fork builds the helper too.

## Fixtures and the expectations

`tests/fixtures/tempo/generate.py <dir>` (run with `python3 -I`, standard
library only, no randomness) writes WAV files at 44.1 kHz, 16-bit, stereo. The
click is a decaying 60 Hz thump on every beat, as in rbx-sdk's own build check.

| Name | How |
|---|---|
| `click-86.wav`, `click-100.wav`, `click-128.wav`, `click-140.wav`, `click-174.wav` | Python, 30 s at that tempo |
| `click-128.aiff`, `click-128.aif` | Python, with its own AIFF writer (the `aifc` module is gone since Python 3.13) |
| `change-120-126.wav` | Python, 30 s at 120, then 30 s at 126 |
| `silence-10s.wav`, `short-2s.wav`, `empty.wav`, `not-audio.mp3` | Python: silence; 2 s at 128; 0 bytes; a line of text |
| `click-128.flac`, `click-128-alac.m4a` | any ffmpeg on the `PATH`, from `click-128.wav`. Lossless, so the decoded audio, and the numbers, do not depend on which ffmpeg |
| `click-128-10s.mp3`, `click-128-10s-aac.m4a` | **committed** in `tests/fixtures/tempo/`, about 10 s each, made once with the commands below. A lossy encode depends on its encoder, so these are never made again in CI; replacing one is a deliberate change |

The two lossy files are made once from the generated `click-128.wav`, cut to 10
seconds:

```
ffmpeg -i click-128.wav -t 10 -c:a libmp3lame -b:a 192k click-128-10s.mp3
ffmpeg -i click-128.wav -t 10 -c:a aac -b:a 192k click-128-10s-aac.m4a
```

`tests/fixtures/tempo/expected-tempo.json`:

```json
{
  "target": "aarch64-apple-darwin",
  "upstream": "v1.11.0",
  "invocation": "--steps bpm --preset rekordbox",
  "fixtures": {
    "click-128.wav": { "exit": 0, "schema_version": 1, "status": "analyzed", "bpm": "ok",
                       "tempo": { "bpm": 128.0, "constant": true, "confidence": 0.97,
                                  "segments": [ { "from": 0.0, "to": 30.0, "bpm": 128.0 } ] } },
    "silence-10s.wav": { "exit": 0, "schema_version": 1, "status": "analyzed", "bpm": "not_found", "tempo": null },
    "not-audio.mp3": { "exit": 1, "schema_version": 1, "status": "failed", "bpm": null, "tempo": null }
  }
}
```

The values above are illustrative. `upstream` is the `upstream <tag>` of the
helper's `--version`: a new upstream release changes the file even when every
number stays, and so raises `T`. The SDK's own version, timings and paths are not
recorded: an SDK-only bump with the same numbers changes nothing. Keys are
sorted, with a two-space indent and a newline at the end. `tempo` is exactly
what the server answers.

`bin/tempo-expectations --helper PATH (--check | --write) [--keep DIR] [--any-target]`
generates the fixtures, runs the helper on each with the invocation above, maps
each result by the mapping above, applies the sanity rules, then compares with
or writes the file.

- `--check` compares parsed values (numbers as doubles), prints a readable diff
  and exits 1 on any difference. It refuses a helper whose target differs from
  the file's `target` unless `--any-target` is given.
- `--keep` leaves the fixtures in `DIR` for the .NET tests.
- It takes ffmpeg from the `PATH`; only the two lossless encodes need it.

**Sanity rules**, in `--check` and `--write` alike: a `click-<n>` fixture with a
tempo measures within 0.05 of `n`, `2n` or `n/2` (the octave choice is recorded,
not judged); `silence-10s`, `empty` and `not-audio` have no tempo. A failure
there means the helper is wrong, not the expectations: exit 1 with that message.

**Regenerating.** Take the `expectations` job's output from the `tempo.yml` run,
or run `bin/tempo-expectations --helper <helper> --write` on an Apple Silicon
Mac with a helper built by `bin/build-rbx-analyze`. Then raise `T`.

## The guard

`bin/check-tempo-version [--base REF]` (default `origin/main`): when
`expected-tempo.json` exists at the base and differs at `HEAD` (or is gone), the
line `public const int Version = <T>;` in `src/slskd/Player/Builtin/TempoTool.cs`
must hold a higher `T` at `HEAD`. Otherwise it exits 1 with "the tempo
expectations changed: raise TempoTool.Version". The file appearing for the first
time passes. A raise without an expectations change passes.

## Test variables

`CRATEDIG_TEST_TEMPO_TOOL` (a helper) and `CRATEDIG_TEST_TEMPO_FIXTURES` (a
`--keep` directory). Without both, or before `expected-tempo.json` exists, the
tests that need a real helper return early, as the ffmpeg tests do.

`TempoToolTests` needs only `CRATEDIG_TEST_TEMPO_TOOL` (`tempo.yml` sets it): it writes its own click
tracks (100, 128 and 140 BPM, and silence), and checks the tempo within 0.05, a
file that is not audio, an unknown `schema_version` (the real helper's line with
that one value changed) and, where ffmpeg is on the `PATH`, the built-in
analyser's whole answer.

## Licence

rbx-sdk's source is GPL-2.0-or-later. **A built `rbx-analyze` is
GPL-3.0-or-later**, because LAME comes in through `mp3lame-sys` (LGPL-3.0). The
rbx-sdk `LICENSE` holds the GPL-2.0 text only, which is why the bundle also
carries `LICENSE.GPL-3.0`. The helper runs as a separate process and is shipped
with its notices (`COPYRIGHT`, and later `THIRD-PARTY.txt`) and a source
pointer (`SOURCE.txt`): rbx-sdk's public repository at the pinned tag, which
is how its complete source is offered. The Mac app's About window and each
release's notes link to it, and a published release is refused while it cannot
be downloaded (*CI*). The Docker
image carries the same folder at `/slskd/rbx/`; its labels still name the
image's own licence, AGPL-3.0-only, since the helper is in it only when the
build was given rbx-sdk.

# Measuring a track's BPM inside cratedig: options

Status: **decided 2026-12-03, and built** (checked 2026-12-09). The helper
approach was chosen and ships in the Mac app, the Windows app and the Docker
image, in builds of one's own; what is built is in `docs/tempo-helper.md`, and
what is left in `docs/plans/bpm-helper.md`. Overtaken since: items 2 and 7 on
Windows and Intel (the Mac app is universal, and the Windows app carries the
Windows x64 helper) and item 10 (the Docker image measures tempo). *What
exists today* below is the state on 2026-12-03. The helper (`tools/rbx-analyze`,
`scripts/build-helper.sh`, `docs/helper.md` in rbx-sdk) and the calibration
are done. This page keeps the comparison and the reasons. One question: how
can cratedig measure a track's tempo itself.

**Decided (operator, 2026-12-03):**

1. **The helper approach**: a small bundled `rbx-analyze` executable, not a
   library and not a port.
2. **Apple Silicon first and foremost.** The first target is
   `aarch64-apple-darwin` only, built on the macOS runner the app already uses
   and bundled and signed like ffmpeg. No universal binary; Intel Macs are not
   planned. Windows (`x86_64-pc-windows-msvc`, static CRT) comes when the
   Windows port starts: the helper stays free of platform-specific code, and no
   Windows CI job is added yet.
3. **Built in cratedig's own CI** on the `macos-15` runner the Mac release
   uses, from a pinned rbx-sdk tag, by running rbx-sdk's
   `scripts/build-helper.sh`; not downloaded as an artifact. While rbx-sdk is
   private the checkout uses the Actions secret `RBX_SDK_DEPLOY_KEY` (a
   read-only deploy key on rbx-sdk); without it the workflow fails with one
   clear message. The upstream crates come from a public repository over HTTPS
   and need no credential.
4. **The tempo goes inside the built-in analyser's answer**: an optional
   `tempo` block in the contract (additive, still contract 1). The built-in
   analyser answers as `cratedig`, with a two-part version label worked out
   at startup: `cratedig-v1` without a working helper, `cratedig-v1+t1` when
   the helper passes a one-time `--version` check (2026-12-04). New quality
   rules raise `v`, changed tempo expectations raise `t`. No alias for the
   old `slskd-v1`: every install analyses its downloads again once, lazily,
   as rows are shown.
5. **Measured only as part of the quality analysis**, with no setting or
   trigger of its own. A missing, slow or failing helper leaves `tempo` out
   and the rest of the answer stands.
6. **Preset `rekordbox`, step `bpm` only**: the BPM, whether the tempo is
   constant, the confidence and the segments. No beat grid, no key.
7. **Out of scope** for the helper plan: half/double-time (octave)
   correction and Windows. Writing the BPM tag to files, a BPM column in the
   downloads table and tempo control in the player are the next rounds
   (`docs/plans/bpm-helper.md`, *What the tempo is for*).
8. **Calibrated** (2026-12-03): 40 random analysed tracks from a Rekordbox
   library, measured with rb-cli 0.4.0 (the same upstream code, v1.11.0, as
   the helper). 38 of the 39 music tracks agree with Rekordbox within 0.05
   BPM; the 39th, drum & bass, is exactly double (Rekordbox 86, measured 172),
   an octave choice rather than a measurement error; one sound effect has no
   tempo. The measurement is trusted.
9. **A tempo that failed on one file** leaves an answer stored like any other;
   a helper broken for the whole install fails the startup check and counts
   as no helper (2026-12-04).
10. **The Docker image stays without tempo**, on `cratedig-v1`; giving it a
    helper later changes only its own answers (2026-12-04).
11. **The helper's source is attached to every release that carries it**: an
    archive of rbx-sdk at the pinned tag with its Rust dependencies vendored,
    the lock file, and the build script and its notes; `SOURCE.txt` and the
    About line point at it (2026-12-04).

The rest of this page keeps the comparison that led here.

Upstream rbxport's own CI already builds this same code for
`aarch64-apple-darwin`, `x86_64-apple-darwin` and `x86_64-pc-windows-msvc`
(`.github/workflows/release.yml`, with `validate-macos.yml` and
`validate-windows.yml` in upstream rbxport, on its own self-hosted runners), so
neither target is untried for the analysis crates.

## The requirement

cratedig is a Mac app (Windows planned) that other people install. So:

- the analysis runs **inside the app**, on the user's machine, with nothing for
  the user to install and no dependence on an installed `rb`, on an external
  analysis provider or on any network service;
- **one analysis code base.** The tempo code is rbxport's `rbl-analysis`, kept
  current through rbx-sdk, which already tracks upstream (mirror, nightly
  canary, golden compare). cratedig is **one more consumer** of rbx-sdk beside
  rb-cli. No hand-made copy of the algorithm;
- macOS arm64 now, maybe x64, Windows x64 later; licence-clean to give away.

## What exists today

### The Mac app (on `main`)

- A Swift shell around a web view; it starts the server as a child process
  and gives it its settings as `SLSKD_*` environment variables.
- The server is slskd's own, published self-contained and single-file for
  `osx-arm64` into `cratedig.app/Contents/Resources/server/`. Its native
  library (`libe_sqlite3.dylib`) sits beside it, so **a native library next to
  the server already has a precedent.**
- **ffmpeg and ffprobe are bundled helper executables**, and this is the
  pattern a new helper would copy:
  - built by a script (`bin/build-ffmpeg-macos`: pinned version and checksum,
    LGPL-only, static, about 4 MB each);
  - copied by `bin/build-macos` into `Contents/Resources/ffmpeg/`;
  - **signed one by one, innermost first** (`codesign --force --sign "$identity"`,
    the list in `bin/build-macos`), then the app, then verified with
    `codesign --verify --deep --strict` and again on the app inside the `.dmg`;
  - found through `Settings.swift` (`resources/ffmpeg/ffmpeg`) and handed to the
    server as `SLSKD_PLAYER_FFMPEG`;
  - licence text and a source pointer in `Resources/`, and a line in the About
    window.
- Signed with the project's own certificate, **no Developer ID and no
  notarisation** ("Open Anyway" once); updates by Sparkle; CI is
  `.github/workflows/macos.yml` on a **`macos-15` GitHub runner**.
- Only arm64 is built today (`--arch arm64`). A Windows app is planned (a C#
  shell around WebView2, an LGPL ffmpeg for Windows), not started.

### The analyser, the contract, the store

- `src/slskd/Player/Builtin`: one ffmpeg decode per file through `Measurer`;
  measures **quality, not tempo**. Name `slskd`, version `slskd-v1` (becoming
  `cratedig` and `cratedig-v1` / `cratedig-v1+t1`: decided list, item 4).
- Contract (`docs/player-analysis-provider.md`): findings, lanes, verdict,
  summary; contract 1; **no tempo field**; unknown fields are ignored.
- Storage: kept per download for good; an answer whose `provider.version`
  differs drops everything kept under the old one.
- The player's tempo control is a later round.

### rbx-sdk, checked on 2026-12-03

- Version 0.4.1, pinned to rbxport v1.11.0 from upstream's public repository
  over HTTPS (no key; the mirror only detects a moved tag and is not a build
  source), toolchain Rust 1.99.0 (`rust-toolchain.toml`).
- **The analysis is in the default feature set.** `default = []`; `rekordbox`
  (SQLCipher with vendored OpenSSL, `rbl-db`, `rbl-index`, `lofty`) and `write`
  are opt-in, and `scripts/check-default-tree.sh` fails the merge gate if the
  default tree ever contains them. `cargo tree` on the default build confirms:
  `rbl-analysis`, `rbl-audio`, `rbl-core`, `realfft`/`rustfft`, `rubato`,
  `symphonia-*`, `serde`, `serde_json`, and a few small crates (`chrono`,
  `dirs`, `fs2`, `encoding_rs`, from `rbl-core`). No OpenSSL, no SQLite.
- **It decodes the files itself, with no ffmpeg:** symphonia with `mp3`, `aac`,
  `alac`, `isomp4`, `flac`, `wav`, `aiff`, `pcm`, `adpcm`. That covers every
  extension the analyser asks about (`.mp3 .aiff .aif .flac .wav .m4a`).
  The helper therefore needs no ffmpeg and no other file.
- **`mp3lame-encoder` (and `mp3lame-sys`, which compiles LAME's C source) is in
  the default tree.** `rbl-audio`'s `compatibility.rs` uses it
  unconditionally (an MP3 re-encode for Rekordbox compatibility), and it is not
  on the tempo path. Licence: the two Rust crates are LGPL-3.0, LAME is LGPL.
  It costs a C compiler at build time (`cc`) and a licence line to ship. It is
  linked in as it is.
- JSON output has a stable shape (`docs/json-shape.md`, `schema_version: 1`,
  `provenance` with `sdk_version` and `upstream_tag`). A 30 s generated 128 BPM
  click track through the installed `rb` took 63 ms and gave 128.0.
- Accuracy: rbxport's own run matched Rekordbox's BPM on 155 of 155 tracks
  within 0.05 BPM, no octave folding, about 460 ms a track. Those were its
  tracks, not ours; the calibration (decided list, item 8) measured ours.
- Licence: GPL-2.0-or-later (`Cargo.toml`; `COPYRIGHT` holds the notice,
  `LICENSE` the GPL-2.0 text). Every rbxport crate on the path is
  GPL-2.0-or-later. A built binary links LAME through `mp3lame-sys`
  (LGPL-3.0), which combines with GPL version 3 only, so **the helper binary
  is distributed under GPL-3.0-or-later** (`COPYRIGHT`). `unsafe_code =
  "deny"` in the workspace lints.
- **One CI job**, `.github/workflows/helper.yml`: on `macos-15` it builds and
  checks the helper with `scripts/build-helper.sh` and uploads it, on pull
  requests that touch the helper, the SDK, the lock file or the toolchain. It
  needs no secret. The merge gate is still `make check`, run by the author.

## The two ways to ship the Rust core inside cratedig

Both are built **in cratedig's own CI from a pinned rbx-sdk tag**, never from
an installed tool.

**Helper executable.** A tiny `rbx-analyze` binary: file path in, the
SDK's analysis JSON out (steps `bpm` only, preset `rekordbox`), non-zero exit
and a reason on stderr for a file it cannot decode. It lives **in the rbx-sdk
repo** as `tools/rbx-analyze`, beside `tools/rbx-golden` (contract: rbx-sdk
`docs/helper.md`), so the tag that the canary tested is the tag that is
built, and its output shape is the SDK's.
Shipped the way ffmpeg is: `Resources/rbx/rbx-analyze`, signed in the same
list, located in `Settings.swift`, passed to the server as a new setting
(`player.analysis.builtin.tempo_tool`, env `SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL`).
The built-in analyser spawns it per file with a timeout and parses the JSON,
the way `MediaTool` already spawns ffmpeg.

**Native library.** A thin `cdylib` crate over rbx-sdk with one C function
(`char* rbx_analyze(const char* path_utf8, const char* options_json)`) and a
free function, JSON across the boundary, `catch_unwind` at the edge. It needs
`unsafe`, so it is a separate crate outside the SDK's `deny(unsafe_code)`
lint. Shipped like `libe_sqlite3.dylib`: beside the server, signed in the same
list, loaded by .NET (`NativeLibrary` / `DllImport`).

| | Helper executable | Native library (P/Invoke) |
|---|---|---|
| Crash isolation | **A crash, abort, stack overflow or runaway memory kills only the child.** Timeout and kill are easy | `catch_unwind` stops a panic only. A segfault, an abort or an out-of-memory in the library **takes down the whole server**, with its Soulseek session and transfers. A panic needs `panic=unwind`, so no abort-on-panic hardening |
| Per-file cost | One process start (a few ms) plus the analysis (about 0.1 to 0.5 s). Negligible, and the work runs on its own cores | The same analysis without the start. The saving is not worth having |
| Memory | Freed when the child exits | Shared with the server; the library's allocations must be freed through its own function |
| Build matrix | One binary per target | One library per target, plus the build of `cdylib` flags, and on Windows the C runtime linked statically (`+crt-static`) to avoid asking users for a redistributable |
| osx-arm64 and osx-x64 | Built on the **`macos-15` runner** the Mac release already uses; the second target with `rustup target add x86_64-apple-darwin` and Xcode's clang (the LAME C build follows `cc`), then `lipo` for one universal file, or two files | The same, plus the same `lipo` |
| win-x64 | A `windows-latest` runner, MSVC (also builds LAME's C). Cross-compiling from Linux needs `cargo-xwin` or MinGW and a C cross toolchain: not worth it | The same |
| From Linux to macOS | Needs Apple's SDK, which is not redistributable; **build on a Mac or a macOS runner** | The same |
| Signing in the bundle | One more line in `build-macos`'s list; verified by the existing strict checks. Windows: an unsigned `.exe` beside the server (SmartScreen as for the rest; a Rust binary can attract antivirus false positives, one more reason to sign the Windows build when there is a certificate) | One more line, like `libe_sqlite3.dylib`. Windows: an unsigned `.dll` |
| Windows | `rbx-analyze.exe` beside the server, a `Process` spawn like ffmpeg | `rbx_analyze.dll` beside the server, same loader |
| Docker image (Linux) | Build in a Rust stage of the `Dockerfile`, or leave `tempo` out of the image | Same |
| Failure when missing | The setting is empty or the file is gone: tempo is left out of the answer, the rest stays | Same, but a load failure is an exception at startup of the analyser |
| Testability | Run the same binary from the shell, byte for byte what the app runs | Needs the .NET host to test |

Anything in the SDK's JSON shape becomes cratedig's input in both cases. The
analyser must read `schema_version` and **ignore the whole tempo block on a
version it does not know**, rather than guess.

## Ranking

1. **Helper executable.** Isolated from the server, the same mechanism as
   ffmpeg (so the packaging, signing and locating code already exists), no
   `unsafe`, and the binary can be run by hand to see what the app sees.
2. **Native library.** Works, saves a few milliseconds that do not matter, and
   brings a crash into the server and a native loader on three platforms.
3. **C# port.** Last, for these reasons. About 1,500 to 2,000 lines of Rust for
   a BPM-only port (`onset.rs` 300, `attack.rs` 206, `tempo.rs` about 1,000 of
   its 2,340 non-test lines) and about 2,900 with tempo changes, plus parity
   tests. The operator's objection, recorded: **it is a hand job, heavily
   dependent on an AI, not automatable, and it drifts from upstream**; every
   upstream release would be a new manual port and a new parity round. Only if
   the Rust can not be shipped at all.
4. **Dropped:** a sidecar `rb`, aubio, Essentia, the browser or WASM, a smaller
   algorithm of our own (not Rekordbox's numbers), a managed .NET decoder.

## The update pipeline, end to end

What is **automatic (A)**, what needs **a person (P)**:

1. **Upstream rbxport releases a tag.** (A) `make mirror-sync` (the nightly
   unit, `deploy/systemd`) fetches upstream tags and pushes them to the
   mirror; a moved or different tag stops the sync and mails (P decides).
2. **The canary tests it.** (A) For every newer `v*` tag it builds a temp
   tree, rewrites the pin, runs `cargo test` on the default build and with
   `rekordbox`, then **`rbx-golden compare`** against baselines for the
   `default` and `rbxport` sets (and `library`). Verdict CLEAN, CHANGED
   (results moved), BROKEN (build or tests failed) or a configuration error;
   a **mail** goes out on a new CHANGED or BROKEN and once on the first CLEAN
   stable tag ("ready to adopt"). Needs the golden corpus and a frozen master.db
   on the nightly host.
3. **rbx-sdk adopts it.** (P) `scripts/bump-upstream.sh <tag>` makes branch
   `chore/upstream-<tag>`, rewrites every pin, runs `make check` and the
   golden compare. CHANGED stops it unless the person passes
   `--accept-changes`: **this is the judgement step** (did the BPM numbers
   change for the better?). It commits and never pushes; the person opens the
   PR, merges and tags the SDK (`v0.x.y`). Everything else is scripted.
4. **A build per platform.** (A) rbx-sdk's `scripts/bump-consumers.sh` (rbx-sdk
   `docs/plans/consumer-bump.md`) opens a PR in cratedig that changes one pin,
   `RBX_SDK_TAG=` in `rbx-sdk.env`, declared in `rbx-sdk.consumer`; that PR's
   CI is its gate. The release workflow builds `rbx-analyze` for osx-arm64
   from that tag on the `macos-15` runner. rb-cli is bumped by the same
   script.
5. **cratedig's own guard.** (A) A test runs the freshly built helper over
   cratedig's **fixture audio** (generated click tracks at many tempos, drum &
   bass, a tempo change, silence, short files, in WAV, AIFF, FLAC, MP3 and
   M4A, made with ffmpeg at test time or committed small) and compares to
   `expected-tempo.json` committed in cratedig. The expectations are made by
   the SDK at the pinned tag with one script. **A change to the expected JSON
   shows in the PR diff; CI fails if it changed and the tempo part of the
   analyser's version (`+tN`) did not.** That is the point where a number that moved is
   noticed before any user sees it. The SDK's own golden compare guards the
   upstream step (it uses real audio cratedig does not hold); cratedig's
   fixtures guard the **helper, its JSON shape and the app's reading of it**.
6. **Release.** (P) Review and merge the PR, cut the app release; Sparkle
   updates the Mac app, the Windows app follows its own channel. A changed
   answer needs a raised `v` (quality) or `t` (tempo) in the version label,
   which re-analyses stored downloads once.

What is not automatic: deciding a CHANGED verdict is acceptable, merging, and
tagging the SDK. Step 4 is scripted on the rbx-sdk side (`bump-consumers.sh`);
cratedig builds the helper itself rather than downloading an artifact
(decided list, item 3).

Two practical points for step 4: while rbx-sdk is private, cratedig's CI reads
it with one **read-only deploy key** (the secret `RBX_SDK_DEPLOY_KEY`; the
upstream crates are public over HTTPS); and the toolchain is pinned (1.99.0),
which `rustup` fetches on the runner on first use, so the first run is slow
and later ones are cached.

## Licence

This is a reading of the texts, not legal advice.

- rbx-sdk and every rbxport crate on the path are **GPL-2.0-or-later**; the
  Rust dependencies are MIT or Apache (`realfft`, `rustfft`, `rubato`,
  `serde`), MPL-2.0 (`symphonia`, file level) and LGPL (`mp3lame-*`, LAME).
  The BPM path derives from no other project that the repository names
  (Essentia is named only for key detection, which is not on the path).
  Because `mp3lame-sys` is LGPL-3.0, a built helper binary is distributed
  under GPL-3.0-or-later (rbx-sdk `COPYRIGHT`).
  "Or later" is what makes it usable with AGPL-3.0: a GPL-2.0-or-later work is
  taken under GPL-3.0, and GPLv3 and AGPLv3 may be combined (§13 of each).
- **A separate executable (the helper).** cratedig's code is not a derivative
  of it: they talk through a command line and JSON. cratedig stays AGPL-3.0
  with slskd's Additional Terms, and the Additional Terms do not touch the
  helper. **Source offer:** whoever receives the app also receives the helper
  binary, so they must be offered the helper's **complete corresponding
  source**: rbx-sdk at the pinned tag, rbxport at its pinned tag, the Cargo
  lock file and the build scripts, with the same offer as the app's own
  source. Practical form (decided list, item 11): the licence files and a
  source pointer in `Resources/`, as for ffmpeg, and the source itself as an
  archive attached to every release that carries the helper. Ship the LGPL,
  MPL, MIT and Apache notices in a third-party file.
- **A native library.** Loaded into the server's own process, it makes **one
  running program of AGPL-3.0 code and GPL-2.0-or-later code**. That is
  allowed under the combination above, but then slskd's Additional Terms and the
  GPL part sit in one work, and the whole app (not only the library) is the
  thing the source offer describes. The boundary is arguable rather than
  clean, which is a second reason for the helper.
- Either way, the same source duty reaches **every recipient** on macOS and
  Windows. For the helper it is met by the release asset (decided list,
  item 11).
- LAME's LGPL: a statically linked LGPL library inside a GPL program is fine;
  the notice and the source pointer cover it. If upstream gates the encoder
  behind a feature the question disappears.

## How it plugs into what exists

1. **A tempo block in the contract**, additive, still `contract: 1`:
   `"tempo": { "bpm": 128.0, "constant": true, "confidence": 1.0, "segments": [...] }`,
   absent when nothing was measured. A finding is a problem; a tempo is a
   fact. Documented in `player-analysis-provider.md` and the schema first;
   an external provider can send the same block from the same SDK.
2. **The built-in analyser** runs the helper after its own decode, at the
   lowest priority, with a 60 s timeout, puts the result in the
   document, and leaves `tempo` out on any failure without touching the rest.
   The helper only receives a path the analyser has already checked inside the
   downloads root, as ffmpeg does; it opens no network and no URLs.
3. **Version.** Adding the field changes answers, so `slskd-v1` gives way to
   a two-part label, `cratedig-v1` or `cratedig-v1+t1` (decided list, item 4;
   a separate tempo store was the alternative), and every download is
   analysed again once. The `t` part is **raised only when the fixture
   expectations change** (a new upstream tag counts as a change), not on every
   SDK tag.
4. The player's tempo control (a later round) reads `tempo.bpm` from the
   stored analysis; a tag's BPM comes first where there is one; half and
   double time are not the same tempo for Match.
5. Writing the BPM tag to files is a later round (`docs/plans/bpm-helper.md`,
   *What the tempo is for*).

## Recommendation

**Ship rbx-sdk's analysis as a small `rbx-analyze` helper executable, built in
cratedig's CI from a pinned rbx-sdk tag and bundled, signed and located exactly
like ffmpeg; the built-in analyser spawns it per file and puts the BPM in a new
optional `tempo` block.** The update path is the SDK's existing one (mirror,
canary, golden compare, bump script) plus a bot PR and a fixture guard in
cratedig.

### First steps

1. **Done**: the helper and its CI job in rbx-sdk (`tools/rbx-analyze`,
   `scripts/build-helper.sh`, `.github/workflows/helper.yml`,
   `docs/helper.md`).
2. **Done**: calibration (decided list, item 8).
3. to 5. **Planned in `docs/plans/bpm-helper.md`**: the contract first, the
   analyser plumbing, the fixtures and the guard, the Mac packaging, the
   notices and the About line.
6. **Pipeline**: the deploy key exists (`RBX_SDK_DEPLOY_KEY`); the scheduled
   bump workflow is replaced by rbx-sdk's `bump-consumers.sh` with cratedig's
   `rbx-sdk.consumer` and one registry line in rbx-sdk.
7. **Then** the player's tempo control. Windows follows the same steps when its
   port starts (an `x86_64-pc-windows-msvc` job with a static CRT).

## Open questions for the operator

Answered on 2026-12-03 (decided list): 2 (built in cratedig's CI, item 3),
3 (Rekordbox parity: item 6 and the calibration), 4 (BPM, constancy,
confidence and segments; no grid: item 6), 5 (a two-part version label:
item 4), 6 (only as part of the quality analysis: item 5), and on 2026-12-04
1 for the helper (its source is attached to every release: item 11).

LAME (old question 7) stays linked in: it makes the helper binary
GPL-3.0-or-later, which the plan ships with the notices.

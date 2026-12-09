# Plan: a track's BPM from the bundled `rbx-analyze` helper (cratedig side)

Status: **partly done, partly overtaken** (checked 2026-12-09). Proposed
2026-12-03; revised 2026-12-04 after review, with the operator's decisions on
its open questions. Slug `bpm-helper`. Base branch: `main`.

- **Done**: C0; S; from H, `bin/build-rbx-analyze` and a `tempo.yml` that
  builds the helper itself (no reusable workflow); from M, the helper in the
  Mac app for builds of one's own (bundled, signed, checked, About line); and
  the three rounds under *What the tempo is for*.
- **Not done**: the source archive and `--check-source`, `THIRD-PARTY.txt`,
  `rbx-analyze.yml`, all of F (fixtures, `expected-tempo.json`, the guard),
  and a release that carries the helper (`macos.yml` still releases with
  `--no-tempo`).
- **Overtaken**: decisions 1 and 6 and the non-goals on Windows and on an
  Intel or universal build (the Mac app is universal, and the Windows app
  carries the Windows x64 helper), and decision 9 and *Later, the Docker
  image* (the image builds the helper from an `rbx-sdk` build context and
  measures tempo).

What is built, and how it works now, is in `docs/tempo-helper.md` (*What is
built so far*); this plan is kept for the reasons and the slices not done.

Builds on `docs/plans/bpm-analysis-options.md`: its *Helper executable* path,
*How it plugs into what exists* and *First steps*. The helper itself
(`tools/rbx-analyze`), its build script (`scripts/build-helper.sh`) and its
contract (`docs/helper.md`) are done in rbx-sdk; this plan is everything
cratedig does with them.

## Decided (operator), not reopened here

From 2026-12-03:

1. A helper executable, not a library and not a port. Apple Silicon
   (`aarch64-apple-darwin`) only. Windows later, with no job now. The helper
   stays free of platform code.
2. Built in cratedig's own CI on the `macos-15` runner the Mac release uses,
   from a **pinned rbx-sdk tag**, by running rbx-sdk's
   `scripts/build-helper.sh`. Not downloaded as an artifact. rbx-sdk is
   private, so its checkout uses the Actions secret **`RBX_SDK_DEPLOY_KEY`**,
   the private half of a read-only deploy key on rbx-sdk (in place). Without
   the secret (a fork, a pull request from a fork) the build fails with one
   clear message. rbx-sdk's own dependencies (rbxport's crates) come from a
   public repository over HTTPS and need no credential.
3. The tempo goes inside the built-in analyser's answer: a new optional
   `tempo` block in the contract (additive, still contract 1).
4. The tempo is measured only as part of the quality analysis, with no setting
   or trigger of its own. If the helper is missing, times out or fails,
   `tempo` is left out and the rest of the answer stands.
5. Preset `rekordbox` (the SDK default), step `bpm` only. Kept: the BPM,
   whether the tempo is constant, the confidence and the segments. No beat
   grid, no key.
6. Out of scope for this plan: half/double-time (octave) correction;
   Windows. Writing BPM tags to files, a BPM column in the downloads table and
   the player's tempo control are the next rounds (*What the tempo is for*).

From 2026-12-04:

7. **Names.** The built-in analyser's `provider.name` becomes `cratedig` (the
   player shows "From {provider.name}", and the fork's own name goes wherever
   a user sees one). Its version label has two parts and is worked out at
   startup: `cratedig-v1` when there is no working helper (quality only),
   `cratedig-v1+t1` when the helper passes a one-time `--version` check. New
   quality rules raise `v<N>`; changed tempo expectations raise `t<N>`, and
   the guard enforces that. There is no alias for the old `slskd-v1`: every
   install analyses its downloads again once, lazily, as rows are shown.
8. **A tempo that failed on one file** leaves an answer that is stored like
   any other. With the startup check, a helper broken for the whole install
   counts as no helper, so no tempo-less `+t1` answers pile up.
9. **The Docker image stays without tempo**, on `cratedig-v1`. When it gets a
   helper later, only its own answers change label; Mac installs are not
   touched.
10. **The helper's source travels with every release that carries it**: the
    release workflow attaches an archive of rbx-sdk at the pinned tag with its
    Rust dependencies vendored, the lock file, and the build script and its
    notes. `SOURCE.txt` and the About line point at that release asset.
11. **The macOS helper job runs on pull requests**, with a narrow path filter.

**Calibration (done 2026-12-03).** 40 random analysed tracks from a Rekordbox
library, measured with rb-cli 0.4.0, which runs the same upstream code
(rbxport v1.11.0) as the helper. 38 of the 39 music tracks are within 0.05 BPM
of Rekordbox. The 39th, drum & bass, is exactly double (Rekordbox 86, measured
172): an octave choice, not a measurement error. One sound effect has no
tempo. Conclusion: the measurement is trusted.

## Goal

1. **One pin**: a file holding the rbx-sdk tag, in the shape rbx-sdk's
   consumer bump (`scripts/bump-consumers.sh`, rbx-sdk
   `docs/plans/consumer-bump.md`) rewrites.
2. **One build script**, the same for a person and for CI: build the helper
   from an rbx-sdk checkout at the pin with `build-helper.sh`, verify the
   `.sha256` and the version line, and lay out the helper with its licence
   notices, its source pointer and its source archive.
3. **The deploy key never meets a signing key or a cargo build**: a helper job
   of its own holds only `RBX_SDK_DEPLOY_KEY`, and only for the checkout.
4. **The Mac app carries it** the way it carries ffmpeg: copied into the
   bundle, signed innermost first, checked strictly (also inside the `.dmg`),
   located by `Settings.swift` and handed to the server as a setting.
5. **The server measures** each file the built-in analyser analyses, after the
   decode, at low priority, with a timeout; reads the JSON line and exit code;
   checks `schema_version`; and puts an optional `tempo` block in the answer.
   Name `cratedig`, label `cratedig-v1` or `cratedig-v1+t1`.
6. **A fixture guard**: fixture audio, an `expected-tempo.json` written by one
   script from the pinned helper, and CI that fails when the expectations
   change while the tempo version does not.
7. **Licence notices, a source pointer, a source archive per release and an
   About line.**

## Non-goals

- The out-of-scope items in decision 6 (octave correction, Windows).
- A setting that turns tempo on or off. The new setting only says where the
  helper is, as `player.ffmpeg` says where ffmpeg is.
- Any change to the summary line, findings, verdict or lanes. The tempo is
  stored and served; nothing draws it yet.
- An Intel or universal build: `build-helper.sh` builds for its host only.
- Changes in rbx-sdk. What cratedig needs from it, or will hand to it later,
  is under *Outside this repository*.
- Tempo in the Docker image (decision 9).
- A JSON Schema validator in the tests.

## What the tempo is for: the next rounds

This plan measures the tempo and stores it. Three features build on it, each
a round of its own once this plan is done:

1. ~~**A BPM column in the downloads table**~~ Done (2026-12-04): a listing
   carries each download's `bpm`, `bpmLow` and `bpmHigh` from the stored
   answer (`AnalysisStore.TempoOf`, one query for a listing), shown and sorted
   as a number, blanks last; the row's details popup shows it too.
2. ~~**Tempo control in the player**~~ Done (2026-12-04, pull request 239): a
   fader with Master Tempo, and the BPM it plays at from the same value. Half
   and double time are not the same tempo for matching.
3. ~~**The BPM written to the downloaded file's tag**~~ Done (2026-12-04),
   with the file's own tag read and shown first: in the column, the popup and
   the findings, with the measured tempo beside it where the two clearly
   disagree. Written behind `player.analysis.builtin.write_bpm`, off by
   default and on in the desktop preset; the fields per format, the marker in
   Vorbis comments and MP4, what happens to a tempo that changes, and the
   safety around the write are in `docs/tempo-helper.md`, *The BPM tag*. The
   rules, as planned, on which any other BPM writer on the same files can
   share:
   - only where the file has no BPM tag; a tag that is there is never
     replaced by a measurement;
   - whole beats, since ID3 `TBPM` and MP4 `tmpo` hold integers;
   - in place, never copy-and-rename, because another tool may have
     hard-linked the file and a rename would split the links;
   - a marker frame beside it (`TXXX:BPM_MEASURED`, holding the value
     measured), so a reader can tell a measured tag from one a tag store
     supplied; once something else writes a different BPM the marker no
     longer matches and nothing has to clear it.
   A library that reads the file's tag where it has no tempo of its own then
   gets the measured BPM too.

All three see a tempo only where the quality analysis ran (decision 4).

## What exists (the facts the slices rely on)

- **The Mac app is on `main`.** `bin/publish-macos` publishes the server and
  calls `bin/build-ffmpeg-macos` when ffmpeg is missing or that script
  changed (`dist/macos/ffmpeg.built-by`). `bin/build-macos` requires both,
  runs `bin/check-macos`, copies `dist/macos/ffmpeg` to
  `Contents/Resources/ffmpeg`, signs one binary at a time innermost first,
  then the app, then `codesign --verify --deep --strict`.
  `bin/release-macos` checks the certificate, builds, makes the `.dmg`,
  checks the app inside it strictly, and with `--publish` creates the GitHub
  Release with `gh release create`. `.github/workflows/macos.yml` is one job
  on `macos-15`, on `desktop-v*` tags, holding the signing certificate and
  the update key; a tag with a suffix (`desktop-v1.2.0-test`) makes a draft
  release.
- `macos/Sources/cratedig/Settings.swift`: `Paths` holds
  `resources/ffmpeg/ffmpeg` and `ffprobe`; `ServerController.swift` passes
  them as `SLSKD_PLAYER_FFMPEG` and `SLSKD_PLAYER_FFPROBE`;
  `macos/Checks/main.swift` builds a `Paths` by its memberwise initialiser;
  `AppDelegate.showAbout` has the line "Includes FFmpeg, under the LGPL v2.1
  or later."
- `bin/build-ffmpeg-macos` ships `LICENSE.md`, `COPYING.LGPLv2.1`,
  `COPYING.LAME` and a `SOURCE.txt` naming the version, URL, checksum and
  build script.
- **Server.** `Player/Builtin/BuiltinAnalyser.cs` (`const Version =
  "slskd-v1"`) probes, hashes and decodes through `IMediaTool`;
  `Report.Document` writes the contract document with `provider.name`
  `slskd`. `Player/AnalysisStore.cs` drops every stored answer of another
  version as soon as it knows the current one (`Expected`, read from that
  `const` when the source is `builtin`). `Player/MediaTool.cs` `RunAsync`
  spawns with an argument list (never a command line), can run at the lowest
  priority (`lowPriority`, under `nice -n 19`), kills the process tree on
  timeout or cancellation, and throws `MediaToolException` on a non-zero
  exit. The only caller of the analysis is `PlayerController`
  (`GET /api/v0/player/{id}/analysis`), whose file comes from
  `PlayableFile.Resolve`: inside the downloads folder, symlinks followed, an
  audio extension. The web player shows `From {provider.name}`
  (`src/web/src/components/Player/Parts.jsx`).
- **Options** carry their own command-line and environment names
  (`[Argument]`, `[EnvironmentVariable]`), also on nested classes.
  `config/slskd.example.yml` carries no player options; the fork documents its
  options in `docs/config.md`.
- **Tests.** `bin/test --unit` runs `tests/slskd.Tests.Unit`. Tests that need
  a real tool return early when it is absent (`MediaToolTests`). Fixtures are
  found by walking up to `tests/fixtures` (`SearchFilterVectorTests`). The
  Docker build runs the unit tests with `tests/` copied and `docs/` not, so a
  test reads nothing under `docs/`.
- **CI.** `ci.yml` checks every pull request to `main`: the web app's lint and
  tests, and every server unit test, the player's among them (what
  `player.yml` below was planned for). `macos.yml` runs on tags only.
- **rbx-sdk** (0.4.1, rbxport v1.11.0 over HTTPS): `rbx-analyze [--steps …]
  [--preset …] <file>…`, one `FileOutcome` JSON line per file (`path` is the
  argument as lossy UTF-8); exit 0 all analysed, 1 a file failed (a `failed`
  line and one stderr line), 2 usage, 3 output failure. `--` ends the
  options. `--version` prints
  `rbx-analyze <helper> (rbx-sdk <sdk>, upstream <tag>)`.
  `build-helper.sh [--target <triple>] [--out <dir>]` builds for the host
  only, checks a 128 BPM click track and an undecodable file, and writes
  `rbx-analyze-<version>-<target>` and its `.sha256`. `COPYRIGHT`: the source
  is GPL-2.0-or-later, and **a built binary is GPL-3.0-or-later** (LAME
  through `mp3lame-sys`, LGPL-3.0). `LICENSE` holds the GPL-2.0 text only.

## Prerequisite

- **The pinned tag contains the helper.** The pin starts at `v0.4.1` if
  `git ls-tree v0.4.1 -- tools/rbx-analyze scripts/build-helper.sh` in rbx-sdk
  lists both; otherwise at the first rbx-sdk release that does (rbx-sdk tags
  one first). C0 checks this before it writes the pin.

Nothing else outside this repository blocks a slice.

---

## Contracts: slice C0 (on `main` before any other slice starts)

Branch `feat/bpm-helper-c0`. No lock file change, no database migration, no
new package. C0 writes contracts and docs; the code that follows them is in
the slices.

### C0.1 The `tempo` block (`docs/player-analysis-provider.md`)

```jsonc
"tempo": {
  "bpm": 128.0,
  "constant": true,
  "confidence": 0.97,
  "segments": [ { "from": 0.0, "to": 30.0, "bpm": 128.0 } ]
}
```

- **Optional.** Absent when no tempo was measured: no helper, the helper
  failed or timed out, an analysis schema cratedig does not know, or no beat
  found (silence, a sound effect). A provider that does not measure tempo
  leaves it out.
- `bpm`: number above 0, the tempo at the start of the track, as a library
  shows it; hundredths at most.
- `constant`: true when the tempo does not change (one segment).
- `confidence`: 0 to 1, the measurer's own; hundredths.
- `segments`: at least one, in order. `from` and `to` are seconds from the
  start (milliseconds at most), `bpm` the segment's tempo. They cover the part
  that was measured, which for a long file can end before the track does.
- No octave correction: the value is the measurer's choice.
- Unknown fields inside `tempo` are ignored, as everywhere. Still `contract: 1`.

**How the built-in analyser fills it** (in `docs/tempo-helper.md`; the same
rule in C# and in the expectations script). Only from exit 0 with exactly one
line, `schema_version` 1, `status` `analyzed` and `bpm.status` `ok`; any
missing or out-of-range field means no tempo. The echoed `path` is not
compared: one file per run makes it redundant, and it is lossy UTF-8, so a
file name that is not valid UTF-8 would lose its tempo for nothing.

| Contract | From the helper's `bpm` step |
|---|---|
| `bpm` | `bpm_x100 / 100` (Rekordbox's own precision); `bpm_x100` must be above 0 |
| `constant` | `constant_tempo` |
| `confidence` | `round(confidence × 100) / 100`; must be within 0 to 1 |
| `segments[].from`, `.to` | `round(from_ms) / 1000`, `round(to_ms) / 1000`; `from ≤ to` |
| `segments[].bpm` | `round(bpm × 100) / 100`; above 0 |

`round` is round-half-to-even on the scaled value (Python's `round`, C#'s
`Math.Round(x, MidpointRounding.ToEven)`), then one division. Results are
compared as numbers (parsed doubles), never as text. `first_beat_ms` and
`beats` are not carried (no beat grid).

Files: `docs/player-analysis-provider.md` (the field, the rules above, a
pointer to the example below), `docs/player-analysis-provider.schema.json`
(a `tempo` property: `required` `bpm`, `constant`, `confidence`, `segments`;
`bpm` `exclusiveMinimum` 0; `confidence` 0 to 1; `segments` `minItems` 1,
each `from`, `to` (`minimum` 0) and `bpm` (`exclusiveMinimum` 0); not in the
top-level `required`), `tests/fixtures/analysis/tempo-example.json` (the
example block, the one copy the doc quotes and the tests read),
`tests/slskd.Tests.Unit/Player/AnalysisContractTests.cs` (plain assertions
that the example has exactly the four keys, the types and the ranges above,
and segments in order).

### C0.2 Names and the version label (`docs/tempo-helper.md`, `docs/config.md`)

- `provider.name`: `cratedig`.
- `provider.version`: `cratedig-v<Q>` without a working helper,
  `cratedig-v<Q>+t<T>` with one. `Q` is the quality rules' version
  (`BuiltinAnalyser.QualityVersion`, starting at 1), `T` the tempo
  expectations' version (`TempoTool.Version`, starting at 1). The id stays
  `<audio checksum>-<label>`.
- **Working helper**: the setting names an executable, and `<helper> --version`
  exits 0 within 10 s with one line matching
  `^rbx-analyze \S+ \(rbx-sdk \S+, upstream \S+\)$`. Checked once while the
  server starts, and again when the setting changes. The line is logged.
- A new quality rule raises `Q`; a changed `expected-tempo.json` raises `T`
  (C0.8). An SDK bump that moves no number and keeps the upstream tag raises
  nothing.
- No alias for `slskd-v1`. On the first start with this change, the store
  drops every `slskd-v1` answer and downloads are analysed again as their rows
  are shown, as after any version change.

### C0.3 The setting

`player.analysis.builtin.tempo_tool`, `--player-analysis-tempo-tool`,
`SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL`: the `rbx-analyze` executable, by name on
the PATH or by absolute path. **Default empty: no tempo, label
`cratedig-v<Q>`.** Read only when `player.analysis.source` is `builtin`. Not
validated as an option: a helper that fails the C0.2 check is no helper, with
one warning in the log.

Files: `src/slskd/Core/Options.cs` (`TempoTool` on
`PlayerAnalysisBuiltinOptions`, with its attributes; nothing reads it yet),
`docs/config.md` (the row in the player table, the YAML line under
`builtin:`, the label in *Audio Analysis*, a pointer to
`docs/tempo-helper.md`).

### C0.4 The pin and the consumer declaration

`rbx-sdk.env`, repository root:

```
# The rbx-sdk release the rbx-analyze helper is built from (bin/build-rbx-analyze).
# Moved by rbx-sdk's consumer bump, or by hand in a pull request of its own.
RBX_SDK_TAG=v0.4.1
```

- Exactly one line contains the marker `RBX_SDK_TAG=`, holding exactly one
  tag `v<N>.<N>.<N>[-<pre>]`; comments never contain the marker. That is the
  bump script's `pin <file> <count> <marker>` rule.
- Never sourced by a shell: read only by `bin/build-rbx-analyze`, with the
  fixed pattern `^RBX_SDK_TAG=(v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.]+)?)$`,
  failing unless exactly one line matches. Workflows ask the script
  (`--print-tag`) rather than parse it themselves.

`rbx-sdk.consumer`, repository root (rbx-sdk's declaration format, version 1):

```
# Read by rbx-sdk's scripts/bump-consumers.sh (rbx-sdk docs/releasing.md).
version 1
pin rbx-sdk.env 1 RBX_SDK_TAG=
gate none
```

`gate none`: the gate needs an Apple Silicon Mac; the bump's pull request runs
`tempo.yml`, which is the gate. No `lock` and no `copy` lines: cratedig has no
Cargo manifest, and the toolchain comes with the rbx-sdk checkout.

### C0.5 The invocation (one definition, used by the server and the script)

```
<helper> --steps bpm --preset rekordbox -- <absolute path>
```

One file per run, at the lowest CPU priority, started **after** the ffmpeg
decode has finished. The step and preset are named even though they are the
defaults, so a later SDK default cannot move the numbers unnoticed. `--`
keeps a path that starts with `-` a path.

**Timeout: a fixed 60 s from the helper's start.** It starts after the decode,
so the file has just been read and is warm in the page cache; the helper then
decodes it again itself (it counts the whole duration) and analyses the head.
That takes well under a second for a track and a few seconds for a long mix,
even at idle priority on a busy machine. Sixty seconds leaves a wide margin
for that and caps what a stuck helper can add to an answer at one minute; a
deadline tied to the decode's end would only be the same budget measured from
a less obvious point.

| Exit | Means | `tempo` | Logged |
|---|---|---|---|
| 0 | analysed | from the line, if it passes C0.1 | a rejected line: warning |
| 1 | the file could not be decoded (`failed` line) | none | debug, with `error.kind` |
| 2 | usage error (a bug on cratedig's side) | none | warning |
| 3 | output failure | none | warning |
| other, killed, timeout, cannot start | | none | warning |

### C0.6 The build script, its outputs and the bundle

`bin/build-rbx-analyze`, one script for a person and for CI:

| Mode | What it does |
|---|---|
| `--print-tag` | Prints the pinned tag (C0.4 rule) and nothing else. |
| `[--source DIR] [--output OUT]` | Builds. With `--source`, uses that rbx-sdk checkout (CI: checked out by `actions/checkout`); without it, clones rbx-sdk at the tag from `RBX_SDK_URL` (default `git@github.com:deviationist/rbx-sdk.git`, with the person's own access) into `dist/.build/rbx-sdk/<tag>`. Either way it refuses a checkout whose `HEAD` is not the tag's commit or whose `[workspace.package] version` is not the tag without `v`. Then `rustup toolchain install` there; its `scripts/build-helper.sh --out <work>` (host target; on macOS with `MACOSX_DEPLOYMENT_TARGET` set to the app's minimum, 13.0); the `.sha256` checked with `shasum -a 256 -c` (or `sha256sum -c`); the version line checked to name `rbx-sdk <tag without v>`. Writes `OUT/` and `OUT.source/` (below) and `OUT.built-by` (SHA-256 of `rbx-sdk.env` and the script). Default `OUT`: `dist/rbx-analyze`. |
| `--verify OUT` | Checks a prebuilt `OUT/` (a downloaded artifact): every file below present, `rbx-analyze.sha256` matches, `VERSION` and the binary's own `--version` agree and name the pinned SDK version. |
| `--check-source ARCHIVE` | Unpacks the source archive into a temp folder and builds `rbx-analyze` from it offline (`cargo build --release --locked --offline`, with an empty temporary `CARGO_HOME`), then checks that build's `--version` equals the shipped one. Proves the archive is complete. |

Any failure: one `build-rbx-analyze:` line, exit 1. It never reads a secret.

`OUT/` (and `Contents/Resources/rbx/` in the app):

| File | What |
|---|---|
| `rbx-analyze`, `rbx-analyze.sha256` | the helper and its checksum |
| `VERSION` | its `--version` line |
| `COPYRIGHT` | rbx-sdk's notice, unchanged |
| `LICENSE.GPL-2.0` | rbx-sdk's `LICENSE` |
| `LICENSE.GPL-3.0` | the GPL-3.0 text (the binary's licence), from `licenses/` |
| `Cargo.lock` | rbx-sdk's, at the tag: every dependency and version built |
| `THIRD-PARTY.txt` | every crate linked into the helper: name, version, licence, repository, and its licence files |
| `SOURCE.txt` | the source pointer: helper version; rbx-sdk tag and commit; rbxport tag and repository (unmodified); the toolchain; `scripts/build-helper.sh` at that tag, run by `bin/build-rbx-analyze` in cratedig; that the binary is GPL-3.0-or-later and why (`COPYRIGHT`); and that the complete source is the asset `rbx-analyze-source-<tag>.tar.gz` attached to the cratedig release this app came from |

`OUT.source/`: `rbx-analyze-source-<tag>.tar.gz` and its `.sha256`. Never
copied into the app. Contents: rbx-sdk at the tag (`git archive` of the
checkout), `vendor/` from `cargo vendor --locked` (every Rust dependency,
rbxport's crates included), the cargo configuration that points the build at
`vendor/`, rbx-sdk's `Cargo.lock` and `rust-toolchain.toml`, cratedig's
`bin/build-rbx-analyze` and `docs/tempo-helper.md`, and a `BUILD.txt` with
the offline build command.

Server setting from the app: `SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL` =
`<app>/Contents/Resources/rbx/rbx-analyze`.

### C0.7 The CI shape (`docs/tempo-helper.md`)

- **`.github/workflows/rbx-analyze.yml`**, reusable (`workflow_call`, input
  `check-source`; the one secret passed explicitly) and `workflow_dispatch`.
  One job, `helper`, on `macos-15`, `permissions: contents: read`, holding
  **only** `RBX_SDK_DEPLOY_KEY`:
  1. check out cratedig (`persist-credentials: false`);
  2. if the secret is empty: `::error::RBX_SDK_DEPLOY_KEY is not set. The
     tempo helper is built from rbx-sdk, which needs a read-only deploy key:
     see docs/tempo-helper.md`, exit 1 (forks and pull requests from forks
     get no secrets);
  3. `bin/build-rbx-analyze --print-tag`;
  4. `actions/checkout` with `repository: deviationist/rbx-sdk`,
     `ref: <tag>`, `ssh-key: ${{ secrets.RBX_SDK_DEPLOY_KEY }}`,
     `persist-credentials: false`, `path: dist/.build/rbx-sdk`; the key is
     gone when the step ends, before cargo runs;
  5. `bin/build-rbx-analyze --source dist/.build/rbx-sdk --output dist/rbx-analyze`
     (no secret in its environment);
  6. with `check-source`: `bin/build-rbx-analyze --check-source …`;
  7. upload `dist/rbx-analyze` and `dist/rbx-analyze.source` as the artifact
     `rbx-analyze`.
- **`macos.yml`**: its `helper` job calls the reusable workflow with
  `check-source: true`; the `release` job has `needs: helper`, downloads the
  artifact, and passes the directory down (`bin/release-macos … --rbx-analyze
  DIR`), where `publish-macos` runs `--verify` on it. The release job holds
  the signing and update keys and never the deploy key; the helper job holds
  the deploy key and never the others; **no cargo build ever runs with a
  signing key, keychain or Sparkle key in its environment.**
- **`tempo.yml`**, on pull requests to `main` and `workflow_dispatch`, path
  filter: `rbx-sdk.env`, `bin/build-rbx-analyze`, `bin/tempo-expectations`,
  `bin/check-tempo-version`, `tests/fixtures/tempo/**`,
  `src/slskd/Player/Builtin/Tempo*`, `src/slskd/Player/Builtin/Report.cs`,
  `tests/slskd.Tests.Unit/Player/Tempo*`, `.github/workflows/tempo.yml`,
  `.github/workflows/rbx-analyze.yml`. Jobs: `helper` (the reusable one),
  `expectations` (`macos-15`, `needs: helper`, no secret), `guard`
  (`ubuntu-latest`, no secret).
- **`player.yml`**, on pull requests to `main` touching `src/slskd/Player/**`
  or `tests/slskd.Tests.Unit/Player/**`: the Player unit tests on
  `ubuntu-latest`, no secret.

### C0.8 Fixtures, `expected-tempo.json` and the guard rule

Fixtures (`tests/fixtures/tempo/generate.py <dir>`, `python3 -I`, standard
library, no randomness; WAV 44.1 kHz, 16-bit, stereo; the click is a decaying
60 Hz thump on every beat, as in rbx-sdk's build check):

| Name | How |
|---|---|
| `click-86.wav`, `click-100.wav`, `click-128.wav`, `click-140.wav`, `click-174.wav` | Python, 30 s at that tempo |
| `click-128.aiff`, `click-128.aif` | Python (its own AIFF writer: the `aifc` module is gone since Python 3.13) |
| `change-120-126.wav` | Python, 30 s at 120, then 30 s at 126 |
| `silence-10s.wav`, `short-2s.wav`, `empty.wav`, `not-audio.mp3` | Python: silence; 2 s at 128; 0 bytes; a line of text |
| `click-128.flac`, `click-128-alac.m4a` | any ffmpeg on the PATH, from `click-128.wav`. Lossless, so the decoded audio, and so the numbers, do not depend on which ffmpeg |
| `click-128-10s.mp3`, `click-128-10s-aac.m4a` | **committed** in `tests/fixtures/tempo/`, about 10 s each, made once by the command in `docs/tempo-helper.md`. A lossy encode depends on its encoder, so these are never made again in CI; replacing one is a deliberate change |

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

(Values illustrative.) `upstream` is the `upstream <tag>` of the helper's
`--version`: a new upstream release changes the file even when every number
stays, and so raises `T`. The SDK's own version, timings and paths are not
recorded: an SDK-only bump with the same numbers changes nothing. Keys
sorted, two-space indent, newline at the end. `tempo` is exactly what the
server answers.

`bin/tempo-expectations --helper PATH (--check | --write) [--keep DIR] [--any-target]`:
generates the fixtures, runs the helper on each with the C0.5 invocation,
maps each result by C0.1, applies the sanity rules, then compares with or
writes the file. `--check` compares parsed values (numbers as doubles),
prints a readable diff and exits 1 on any difference; it refuses a helper
whose target differs from the file's `target` unless `--any-target`. `--keep`
leaves the fixtures in `DIR` for the .NET tests. It takes ffmpeg from the PATH
(only the two lossless encodes need it).

**Sanity rules**, in `--check` and `--write` alike: a `click-<n>` fixture
with a tempo measures within 0.05 of `n`, `2n` or `n/2` (the octave choice is
recorded, not judged); `silence-10s`, `empty` and `not-audio` have no tempo.
A failure there means the helper is wrong, not the expectations: exit 1 with
that message.

**The guard**, `bin/check-tempo-version [--base REF]` (default `origin/main`):
when `expected-tempo.json` exists at the base and differs at `HEAD` (or is
gone), the line `public const int Version = <T>;` in
`src/slskd/Player/Builtin/TempoTool.cs` must hold a higher `T` at `HEAD`.
Otherwise exit 1: "the tempo expectations changed: raise TempoTool.Version".
The file appearing for the first time passes. A raise without an expectations
change passes.

### C0.9 Test variables

`CRATEDIG_TEST_TEMPO_TOOL` (a helper) and `CRATEDIG_TEST_TEMPO_FIXTURES` (a
`--keep` directory). Without both, or before `expected-tempo.json` exists, the
real-helper tests return early, as the ffmpeg tests do.

### C0 files, checks, done

| Path | Content |
|---|---|
| `docs/player-analysis-provider.md`, `docs/player-analysis-provider.schema.json` | C0.1 |
| `tests/fixtures/analysis/tempo-example.json`, `tests/slskd.Tests.Unit/Player/AnalysisContractTests.cs` | C0.1 |
| `src/slskd/Core/Options.cs`, `docs/config.md` | C0.2, C0.3 |
| `rbx-sdk.env`, `rbx-sdk.consumer` | C0.4 |
| `docs/tempo-helper.md` | **The single home** for C0.2 to C0.9: the names and the label, the pin and how it moves, the invocation, timeout and exit table, the mapping and rounding, the script's modes and what each writes, the bundle layout, the source archive, the CI shape and the secret (what it is, that forks run without it and fail with the message), the fixture list and file format, how the committed lossy fixtures were made, the guard rule, the test variables, how to regenerate the expectations (the CI artifact, or `--write` on an Apple Silicon Mac), and the licence. Other docs point here. |

New source files carry the fork's header, as `BuiltinAnalyser.cs` does.

Checks: `bin/test --unit`; `bin/lint`.

Done when: the checks pass; the pinned tag holds the helper (*Prerequisite*);
the docs name no machine, home-directory path or mount point.

---

## Slice H: the helper build

Branch `feat/bpm-helper-build`. Starts after C0.

**Goal.** `bin/build-rbx-analyze` does C0.6 end to end, the same in CI and by
hand, with complete notices and a source archive that builds on its own; the
reusable workflow of C0.7 runs it with the key held apart.

**Files.**

| Path | Content |
|---|---|
| `bin/build-rbx-analyze` | C0.6. **Notices:** the crate list comes from `cargo tree -p rbx-analyze -e normal --target <triple> --locked` (what is linked into the helper for that target, nothing else in the workspace); each crate's folder, for its licence files, is looked up in `cargo metadata`. For each crate: name, version, licence expression and repository, then the licence files at its source root (`LICENSE*`, `COPYING*`, `NOTICE*`), and LAME's own `COPYING` from `mp3lame-sys`'s bundled source. A crate with no licence file takes `licenses/<SPDX id>.txt`; without that, fail naming the crate. Every licence expression must resolve to ids on an allowlist of GPL-3.0-compatible licences kept in the script (MIT, Apache-2.0, BSD-2/3-Clause, ISC, Zlib, Unicode-3.0, MPL-2.0, LGPL-2.1+/3.0, GPL-2.0-or-later, GPL-3.0, CC0-1.0, Unlicense, 0BSD); anything else fails naming crate and licence, so a new SDK tag that brings one in stops the build. python3 standard library, no new tool. **Source archive** and its offline check, as C0.6. |
| `licenses/GPL-3.0.txt` | The GPL-3.0 text, verbatim from the FSF; plus any standard text the notices turn out to need (for example `LGPL-3.0.txt`), each verbatim. |
| `.github/workflows/rbx-analyze.yml` | C0.7, the reusable workflow. Actions as `macos.yml` names them: `actions/checkout`, plus `actions/upload-artifact`, which upstream's `ci.yml` used. |
| `.github/workflows/tempo.yml` | C0.7, with the `helper` job only (calling the reusable workflow, `check-source: true` on H's own runs so the archive check is proved). |

**Checks.**
- On a Linux machine that can read rbx-sdk: `bin/build-rbx-analyze --output dist/rbx-analyze`
  builds a Linux helper; `--verify dist/rbx-analyze` passes; every file of
  C0.6 is there; `THIRD-PARTY.txt` lists `rbl-analysis`, `symphonia-*` and
  `mp3lame-sys` and no crate that only another workspace member uses;
  `--check-source` on the archive builds offline and matches.
- By hand, each with one clear line and exit 1: two `RBX_SDK_TAG=` lines; a
  tag that does not exist; `--source` at another commit; a tampered helper
  under `--verify`; an archive with one vendored crate removed under
  `--check-source`. The commands and outputs go in the PR.
- `rbx-analyze.yml` by `workflow_dispatch` and `tempo.yml` on H's PR: green;
  the build step's environment holds no secret (the workflow references the
  secret only in steps 2 and 4).

**Done when** the checks pass and the job's artifact holds `OUT/` for
`aarch64-apple-darwin` and the source archive.

---

## Slice S: the server

Branch `feat/bpm-helper-server`. Starts after C0; runs beside H and M.

**Goal.** The built-in analyser answers as `cratedig`, with the C0.2 label,
measures the tempo with the helper per C0.1 and C0.5, and leaves the rest of
its answer untouched whatever the helper does.

**Files.**

| Path | Content |
|---|---|
| `src/slskd/Player/Builtin/TempoTool.cs` | New. `public const int Version = 1;` (the `t` of the label). `ITempoTool`: `Available` (the C0.2 check, run once at startup and again when the setting changes; the `--version` line logged, a failure logged once as a warning) and `MeasureAsync(string path, CancellationToken)` returning a `Tempo` (with its `Segment`s) or null. `TempoTool` runs the C0.5 invocation through `MediaTool.RunAsync` with `lowPriority: true` and the 60 s timeout; a static `Parse(stdout, exitCode)` does C0.1's checks and mapping. Refuses a path that is not fully qualified. An unknown `schema_version`: null and one warning per value. Never throws but for the caller's own cancellation. |
| `src/slskd/Player/MediaTool.cs` | `RunAsync` gains `bool check = true`; with `false` a non-zero exit is returned rather than thrown. Timeout, kill and start failures behave as today. |
| `src/slskd/Player/Builtin/BuiltinAnalyser.cs` | `QualityVersion = 1`. The `const Version` becomes an instance property: `cratedig-v{QualityVersion}`, plus `+t{TempoTool.Version}` while the tempo tool is available. Takes an optional `ITempoTool`. After a successful decode, and only with a label carrying `+t`, measures the tempo and passes it on; a failed decode fails as today and starts no helper. Its doc comment says which rule raises which number. |
| `src/slskd/Player/Builtin/Report.cs` | `provider.name` `cratedig`; `provider.version` the analyser's label; `tempo` written when there is one, else no key. |
| `src/slskd/Player/AnalysisStore.cs` | `Expected` reads the label from the `BuiltinAnalyser` instance (an optional constructor parameter), not from a `const`; a label change (the setting changed) re-prepares the store, as a source change does today. |
| `src/slskd/Program.cs` | Registers `ITempoTool`; runs its startup check before the store first prepares. |
| `tests/slskd.Tests.Unit/Player/TempoToolTests.cs` | New, below. |
| `tests/slskd.Tests.Unit/Player/BuiltinAnalyserTests.cs`, `AnalysisStoreTests.cs` | Below. |

**Tests with a fake helper** (a shell script the test writes to its temp
folder, which prints canned output, records its arguments, sleeps or exits as
told; these return early on Windows). A test-only timeout is injected.
1. Exit 0, a valid line: the tempo with C0.1's rounding (`bpm_x100` 12800 →
   128.0, confidence 0.966 → 0.97, milliseconds to seconds).
2. `bpm` `not_found`: null.
3. Exit 1 with a `failed` line; exits 2, 3 and 137: null, no exception.
4. `schema_version` 2: null, one warning for repeated runs.
5. Not JSON, no line, two lines, a missing field, `bpm_x100` 0, confidence
   1.5, no segments, `from > to`: null. A `path` that differs from the
   argument (a non-UTF-8 name): the tempo is kept.
6. A helper that sleeps past the timeout: null, and the process is gone.
7. The caller cancels: `OperationCanceledException`, and the process is gone.
8. The arguments are exactly `--steps bpm --preset rekordbox -- <path>`,
   also for a file whose name starts with `-`, and the run is at low
   priority.
9. The startup check: empty setting, a missing file, a non-zero exit, a
   wrong `--version` line, a hang past 10 s: not available, label
   `cratedig-v1`, one warning (none for an empty setting); a good line:
   available, label `cratedig-v1+t1`.
10. Analyser: `provider.name` `cratedig`; with a tempo, a `tempo` key; with
    none, the document as before apart from name and label; a tempo tool
    that fails leaves the rest standing and the label `+t1` (decision 8); a
    failed decode starts no helper; the id ends with the label; the tempo is
    measured after the decode, never during it.
11. `Report.Document` with a tempo: plain assertions that its `tempo` has the
    keys, types and ranges of `tests/fixtures/analysis/tempo-example.json`.
12. Store: with the label `cratedig-v1+t1`, stored `slskd-v1` and
    `cratedig-v1` answers are dropped on first use; a label that changes
    while running drops the other's answers on next use.

**Tests with the real helper** (C0.9): for every fixture in
`expected-tempo.json`, `TempoTool` on the kept fixture gives the expected
`tempo`, compared as parsed numbers. This is what proves the C# mapping and
the script's mapping agree.

**Checks.** `bin/test --unit`; `bin/lint`; `bin/test --web` (the player shows
the provider's name). The real-helper tests return early here; they run in
the `expectations` job once S and F have both merged.

**Done when** the fake-helper cases pass, and an analysis with no helper set
answers as before except `provider.name` `cratedig` and `provider.version`
`cratedig-v1`.

---

## Slice F: fixtures, expectations and the guard

Branch `feat/bpm-helper-fixtures`. Starts after H has merged (it extends
`tempo.yml` and runs H's artifact); written beside S, **merged after S**, so
its CI runs S's real-helper tests.

**Goal.** C0.8 as scripts and fixtures, wired into CI.

**Files.**

| Path | Content |
|---|---|
| `tests/fixtures/tempo/generate.py` | C0.8. |
| `tests/fixtures/tempo/click-128-10s.mp3`, `tests/fixtures/tempo/click-128-10s-aac.m4a` | Committed once, made by the command written in `docs/tempo-helper.md`. |
| `bin/tempo-expectations` | C0.8. |
| `bin/check-tempo-version` | C0.8. |
| `tests/fixtures/tempo/expected-tempo.json` | Written by `--write` with the pinned helper on `macos-15`: taken from the `expectations` job's artifact on the first run and committed. |
| `.github/workflows/tempo.yml` | Adds `expectations`: `needs: helper`, downloads the artifact, uses the runner's ffmpeg or installs Homebrew's when there is none, runs `bin/tempo-expectations --helper … --check --keep "$RUNNER_TEMP/tempo-fixtures"`; on failure runs `--write` on a copy and uploads it as the artifact `expected-tempo`; `actions/setup-dotnet`; `dotnet test tests/slskd.Tests.Unit --filter "FullyQualifiedName~slskd.Tests.Unit.Player.TempoTool"` with the C0.9 variables. Adds `guard`: checkout with full history, `bin/check-tempo-version --base "origin/$GITHUB_BASE_REF"`. |
| `.github/workflows/player.yml` | C0.7: `dotnet test tests/slskd.Tests.Unit --filter "FullyQualifiedName~slskd.Tests.Unit.Player"`. |

**Checks.**
- `python3 -I tests/fixtures/tempo/generate.py <tmp>` twice gives
  byte-identical WAV and AIFF files; the FLAC and ALAC files decode to the same
  samples as the WAV (`ffmpeg -f s16le` output compared).
- With a Linux helper from H:
  `bin/tempo-expectations --helper … --check --any-target` runs through
  (differences expected and printed).
- `bin/check-tempo-version` in a throwaway git repository under the system's
  temp folder, removed afterwards: changed without a raise fails; changed with
  a higher `T` passes; first appearance passes; removed fails; a lower `T`
  fails; a change of `upstream` alone counts as a change. Commands and output
  in the PR.
- In CI: `helper`, `expectations`, `guard` and `player.yml` green on the PR.
- On a scratch branch from F's branch: one number edited in
  `expected-tempo.json` makes `expectations` (mismatch, with the artifact) and
  `guard` (no raise) fail; the scratch branch and its runs are deleted after.

**Done when** the checks pass and `expected-tempo.json` on the branch is the
one the job wrote.

---

## Slice M: the Mac app and the release

Branch `feat/bpm-helper-macos`. Written after C0, beside H and S; **proved and
merged last**, after H and F (it calls the reusable workflow and both
scripts). It depends on nothing outside this repository.

**Goal.** The release takes the helper from its own job, verifies it, carries,
signs, checks, finds and credits it the way it does ffmpeg, and attaches its
source archive to the release.

**Files.**

| Path | Content |
|---|---|
| `.github/workflows/macos.yml` | Two jobs, C0.7: `helper` (the reusable workflow, `check-source: true`, only `RBX_SDK_DEPLOY_KEY` passed) and `release` (`needs: helper`; downloads the artifact into `dist/macos/rbx` and `dist/macos/rbx.source`; the keychain, the release, the keychain removal as today; `bin/release-macos "$VERSION" --publish $DRAFT --rbx-analyze dist/macos/rbx`). The header comment names `RBX_SDK_DEPLOY_KEY` and which job sees it. |
| `bin/release-macos` | `--rbx-analyze DIR` passed down to `build-macos`. Never builds without the helper. Refuses `--publish` unless `DIR.source/rbx-analyze-source-<tag>.tar.gz` and its `.sha256` are present and match; attaches both to the GitHub Release (drafts too) beside the `.dmg` and `appcast.xml`. The `.dmg` check also verifies the helper strictly. |
| `bin/build-macos` | `--rbx-analyze DIR` passed to `publish-macos`; `--no-tempo` for a build without the helper. Requires `dist/macos/rbx/rbx-analyze` unless `--no-tempo`. Copies `dist/macos/rbx` (never the `.source` folder) to `Contents/Resources/rbx`. Signing list: `"$app/Contents/Resources/rbx/rbx-analyze"` beside the ffmpeg lines, before the server and the shell. After the app is signed: `codesign --verify --strict` on the helper itself; the bundled helper's `--version` checked against the pin; `bin/tempo-expectations --check` with the bundled helper, the bundled ffmpeg first on the PATH. Header comment: the `Resources/rbx/` line. |
| `bin/publish-macos` | `--rbx-analyze DIR`: copies a prebuilt helper after `bin/build-rbx-analyze --verify DIR`. Without it: builds the helper with `bin/build-rbx-analyze --output "$out/rbx"` when missing or `rbx.built-by` differs (a person's build). `--no-tempo` skips it. |
| `macos/Sources/cratedig/Settings.swift` | `Paths.tempoTool` = `resources/rbx/rbx-analyze`. |
| `macos/Sources/cratedig/ServerController.swift` | `SLSKD_PLAYER_ANALYSIS_TEMPO_TOOL` set when that file is executable (a `--no-tempo` build sets nothing and logs nothing). |
| `macos/Sources/cratedig/AppDelegate.swift` | About, when the helper is bundled: "Includes rbx-analyze, built from rbx-sdk and rbxport, under the GNU GPL v3 or later. Its source:" and a link to this version's release page (`…/releases/tag/desktop-v<CFBundleShortVersionString>`), where `rbx-analyze-source-<tag>.tar.gz` is attached. |
| `macos/Checks/main.swift` | The `Paths` initialiser gains `tempoTool`; a check that it sits at `Resources/rbx/rbx-analyze`. |
| `docs/desktop-app-plan.md` | *How the app is put together*: the `Resources/rbx/` lines. |
| `FORK.md` | One row under the player's section naming every `feat/bpm-helper-*` branch and what they add, including the rename of the built-in analyser to `cratedig`. |

**Checks.** Nothing here builds on Linux; `bash -n` on the three scripts. The
proof is a draft release: a `desktop-v<next>-test` tag on M's head runs
`macos.yml`.
- The log shows: the `helper` job alone holds the deploy key and runs
  `--check-source`; the `release` job verifies the artifact, signs the
  helper, verifies it alone and in the `.dmg`, and passes the expectations
  check; `bin/check-macos` passes.
- The draft release lists the `.dmg`, `appcast.xml`,
  `rbx-analyze-source-<tag>.tar.gz` and its `.sha256`; the downloaded archive
  matches its checksum.
- On an Apple Silicon Mac, from the draft's `.dmg`: About shows the line and
  the link; `Resources/rbx/SOURCE.txt` names the archive;
  `GET /api/v0/player/{id}/analysis` for a finished download answers with
  `provider` `cratedig` / `cratedig-v1+t1` and a `tempo` block.
- **Afterwards the draft release and its tag are deleted.**

**Done when** the draft run is green, the Mac check is done, and the draft and
tag are gone.

---

## Order and parallelism

```
0. Prerequisite: the pinned tag holds the helper (checked in C0)
1. C0                                  merges first
2. H  ║  S  ║  M (written, not proved)  in parallel
3. H merges
4. F (extends tempo.yml)               beside S
5. S merges, then F merges              F's CI runs S's real-helper tests
6. M rebased, proved by a draft release, merges last
```

- Disjoint paths: H owns `bin/build-rbx-analyze`, `licenses/`,
  `rbx-analyze.yml`; S owns `src/slskd/Player/**`, `src/slskd/Program.cs` and
  its tests; F owns `tests/fixtures/tempo/**`, `bin/tempo-expectations`,
  `bin/check-tempo-version`, `player.yml`; M owns `bin/*-macos`, `macos/**`,
  `macos.yml`, `docs/desktop-app-plan.md`, `FORK.md`.
- One shared file: `.github/workflows/tempo.yml`, created by H and extended by
  F, which starts only after H has merged.
- `docs/tempo-helper.md` is C0's. A slice that finds it wrong says so in its
  PR rather than editing it beside another slice.

## Outside this repository

- rbx-sdk: one registry line for cratedig in its `consumers.txt`
  (`cratedig  main  git@github.com:deviationist/cratedig.git`) once its bump
  script lands. Its `--repo` is derived from that URL, so the bump PR opens on
  this repository. No slice here waits for it.
- The first bump through that script (`chore/rbx-sdk-<tag>`) runs `tempo.yml`
  by its path filter; that run is the gate `gate none` refers to.
- **Later, in rbx-sdk**: the licence inventory belongs in its
  `scripts/build-helper.sh`, beside the binary it describes; a Windows build
  will need it too. When rbx-sdk takes it over, `bin/build-rbx-analyze` copies
  its output instead of making it.
- **Later, the Docker image** (decision 9): a build stage that runs
  `bin/build-rbx-analyze` with the key as a BuildKit secret, and the setting
  in the image. Its answers then move to `cratedig-v1+t1` on their own; no
  other install is affected.

## Difficulty and review focus

- **F is the hardest slice**: deterministic generated audio (an AIFF writer),
  committed lossy fixtures, two implementations of one rounding rule that
  must agree as numbers, and CI wiring across jobs and artifacts.
- **S crosses a trust boundary**: a file chosen by a Soulseek peer reaches a
  native decoder. Review it for: the argument list and `--`, the
  fully-qualified-path guard, low priority, the kill on timeout and on
  cancellation, a helper that can never fail the rest of the answer or delay
  it by more than its timeout, the label logic, and no new file writes.
- **M and H hold the credentials apart**: review the workflows for which job
  and which step sees which secret.

Risks for review:

1. **The label can change between starts.** A helper that passes the check on
   one start and fails it on the next moves the label between `cratedig-v1`
   and `cratedig-v1+t1`, and each move drops the other label's answers, which
   are then made again as rows are shown. On the Mac the helper ships inside
   the app, so this needs a damaged bundle; the startup log line says which
   label is in force.
2. **A tempo that failed on one file stays failed** (decision 8) until
   *Clear Audio Analysis*.
3. **The pin is a tag only**, the bump script's format. rbx-sdk never moves a
   tag; the script checks the checkout's commit and version, and `SOURCE.txt`
   records the commit.
4. **Host-only builds**: the runner must be Apple Silicon (`macos-15` is); an
   Intel runner would build the wrong target and the expectations would refuse
   it.
5. **Untrusted input in the child**: memory use is bounded only by the
   timeout; a runaway stdout too. A crash, abort or kill stays in the child.
6. **The re-analysis after the upgrade**: every install, the Docker image
   included, drops its `slskd-v1` answers on the first start and analyses
   rows again as they are shown, one at a time on the desktop.
7. **Archive size and completeness**: `cargo vendor` brings every Rust
   dependency into the archive; `--check-source` on every release proves it
   builds offline, and its size shows in the release log.
8. **The credential**: read-only, referenced only in the helper job's secret
   check and its checkout step, removed when that step ends; the release job
   never sees it. Forks and pull requests from forks get no secrets: their
   `helper` job fails with the clear message, which is intended; `guard` and
   `player.yml` still run.
9. **The tempo-change fixture may come out constant**: expectations record
    behaviour, not correctness; only the sanity rules judge.

## Open questions

None.

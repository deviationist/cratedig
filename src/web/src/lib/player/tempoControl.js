/*
 * The player's tempo control: a track played faster or slower, as a DJ's tempo
 * fader does, to hear how it sits next to another one.
 *
 * Nothing about the file changes. It is the element's playback rate, so the
 * waveform, the lanes, the clock and the saved position all keep the track's
 * own time; only how fast that time passes changes.
 *
 * Behind a player setting, off by default (remember.js, TEMPO_KEY). Off, the
 * track plays at exactly its own speed whatever the fader was left at: a speed
 * nobody can see on the bar is the failure to avoid, as with the volume.
 *
 * Two ways to set it, as on a Pioneer deck:
 * - the fader: a percentage, in a CDJ's ranges and steps (below). It belongs to
 *   the track it was set on. A pause, a seek or a reload keeps it; any other
 *   track starts at 0, so a track is always heard as recorded first, and going
 *   back to one heard before starts it at 0 as well;
 * - Match: one BPM every track plays at (say 124), the percentage worked out
 *   per track from its own measured BPM. A track with none, or one too far
 *   away for the range, plays as recorded and says why, never at a guess.
 * The range, Master Tempo and Match are kept per browser, as preferences.
 */

import { tempoRange } from './tempo';

// a Pioneer CDJ's tempo ranges and the step each moves in, from the
// CDJ-2000NXS2's manual (the CDJ-3000's range button has the same four): ±6%
// in 0.02%, ±10% and ±16% in 0.05%, WIDE (±100%) in 0.5%. A CDJ starts on ±10
export const RANGES = ['6', '10', '16', 'wide'];
export const DEFAULT_RANGE = '10';
export const SPAN = { 6: 6, 10: 10, 16: 16, wide: 100 };
export const STEP = { 6: 0.02, 10: 0.05, 16: 0.05, wide: 0.5 };
export const rangeLabel = (range) =>
  range === 'wide' ? 'WIDE' : `±${SPAN[range]}%`;

// the widest the fader can go, for a value read back from storage
export const MAX_SPAN = 100;

export const isRange = (value) => RANGES.includes(value);

/**
 * The slowest rate a track plays at, 1/16: the slowest Chrome takes (it refuses
 * less), well inside the 1/32 the Mac app plays. Never 0: a rate of 0 is a
 * pause to the Mac app's player and stops a browser's clock unannounced. The
 * bottom of WIDE, where a CDJ stops, stops the track as a pause instead
 * (STOP_PCT), which every player handles and the bar shows.
 */
export const MIN_RATE = 1 / 16;

const two = (value) => Number(value.toFixed(2)) || 0;

/**
 * A percentage brought inside the range and onto its steps: a value from the
 * wider range, or one stored by hand, is never played as it is.
 */
export const clampPct = (pct, range = DEFAULT_RANGE) => {
  const value = Number(pct);

  if (!Number.isFinite(value)) {
    return 0;
  }

  const span = SPAN[range] ?? SPAN[DEFAULT_RANGE];
  const step = STEP[range] ?? STEP[DEFAULT_RANGE];
  const stepped = Math.round(value / step) * step;

  // two decimals, so 0.1 + 0.2 is never 0.30000000000000004 on the element;
  // and no -0, which would read as a change
  return two(Math.min(span, Math.max(-span, stepped)));
};

/**
 * Inside the range, but not onto its steps: a tempo typed as a BPM is meant
 * exactly, and the nearest step would leave it a few hundredths off. The
 * fader's own moves are stepped where they are made (`clampPct`).
 */
export const clampExact = (pct, range = DEFAULT_RANGE) => {
  const value = Number(pct);

  if (!Number.isFinite(value)) {
    return 0;
  }

  const span = SPAN[range] ?? SPAN[DEFAULT_RANGE];

  return Number(Math.min(span, Math.max(-span, value)).toFixed(6)) || 0;
};

export const rateOf = (pct) => Math.max(MIN_RATE, 1 + pct / 100);

/**
 * Which way the track is moved: faster, slower, or not at all.
 */
export const direction = (pct) =>
  pct >= 0.005 ? 'up' : pct <= -0.005 ? 'down' : 'zero';

/**
 * The change as a CDJ shows it: `+2.50%`, `−1.20%`, `0.00%`, with a real
 * minus sign, the same width as the plus, so the figure does not shift. One
 * decimal in WIDE, whose step is half a percent.
 */
export const signed = (pct, range) => {
  const way = direction(pct);
  const sign = way === 'up' ? '+' : way === 'down' ? '−' : '';
  const places = range === 'wide' ? 1 : 2;

  return `${sign}${(way === 'zero' ? 0 : Math.abs(pct)).toFixed(places)}%`;
};

const valid = (value) => typeof value === 'number' && Number.isFinite(value);

/**
 * The track's measured tempo from its analysis (docs/player-analysis-provider.md,
 * Tempo), or null where none was measured. The tempo at the start, as the
 * findings sheet gives it: a track whose tempo changes is shown from there.
 */
export const measuredBpm = (analysis) => {
  const bpm = analysis?.tempo?.bpm;

  return valid(bpm) && bpm > 0 ? bpm : null;
};

/**
 * Whether the measured tempo changes along the track, by the findings sheet's
 * rule (`tempoRange` in lib/player/tempo.js): the lowest and the highest
 * segment differ at two decimals.
 */
export const tempoChanges = (analysis) => tempoRange(analysis?.tempo) !== null;

/**
 * The bottom of WIDE, where the track stops, as a CDJ's does (PlayerContext.jsx
 * pauses it under a player that still plays). Every other tempo is a rate.
 */
export const STOP_PCT = -100;

/**
 * Whether a tempo stops the track: the bottom of WIDE.
 */
export const stops = (pct) => pct <= STOP_PCT;

/**
 * The BPM the track is at, from its own, as the fader says: 0 at the bottom of
 * WIDE, where it stops. Between −93.75% and there the element is held at 1/16,
 * the slowest it plays (MIN_RATE), and this is the fader's figure rather than
 * that: at those speeds the difference cannot be heard, and the readout and the
 * percentage beside it agree. Null without a measured tempo.
 */
export const bpmAt = (bpm, pct) =>
  valid(bpm) && bpm > 0 ? bpm * Math.max(0, 1 + pct / 100) : null;

/**
 * A tempo as a CDJ shows it on the deck: one decimal, `177.3`. The findings
 * and the Downloads table show two, as the analysis gives it.
 */
export const deckBpm = (bpm) => bpm.toFixed(1);

// the lowest and highest tempo the BPM field takes: outside it is a typo, not
// a tempo -- "1" on the way to "124", or a digit too many
export const BPM_MIN = 40;
export const BPM_MAX = 300;

/**
 * A BPM as typed: whole, or with one or two decimals, `.` or `,` (a keypad
 * that writes decimals with a comma). Null for anything else.
 */
export const parseBpm = (text) => {
  const typed = String(text ?? '')
    .trim()
    .replace(',', '.');

  if (!/^\d{1,3}(?:\.\d{1,2})?$/u.test(typed)) {
    return null;
  }

  const value = Number(typed);

  return value >= BPM_MIN && value <= BPM_MAX ? value : null;
};

// where Match starts when no BPM has been given it: a house tempo
export const MATCH_DEFAULT = 124;

/**
 * What Match makes of one track: the percentage that plays it at `target`, or
 * why it plays as recorded. `bpm` is the track's measured tempo, null for none,
 * undefined while it is still being measured.
 *
 * Exact, not stepped: the point is that the track plays at the target, and the
 * fader's step would leave it a few hundredths off. No half or double time: a
 * 174 track "matched" to 87 would play at 174, which is not what was asked.
 */
export const matchPct = (target, bpm, range) => {
  if (bpm === undefined) {
    return { pct: 0, why: 'its BPM is not measured yet' };
  }

  if (!valid(bpm) || bpm <= 0) {
    return { pct: 0, why: 'this track has no BPM' };
  }

  if (!valid(target) || target <= 0) {
    return { pct: 0, why: 'no tempo to match' };
  }

  const pct = (target / bpm - 1) * 100;

  if (Math.abs(pct) > (SPAN[range] ?? SPAN[DEFAULT_RANGE]) + 1e-9) {
    return {
      pct: 0,
      why: `it would need ${signed(pct)}, beyond ${rangeLabel(range)}`,
    };
  }

  return { pct, why: null };
};

/**
 * Puts a tempo on the element (or the Mac app's stand-in for one).
 *
 * `defaultPlaybackRate` as well as `playbackRate`: loading a source resets
 * `playbackRate` to `defaultPlaybackRate`, so setting only the first, a track
 * loaded again (the transcode fallback, a retry) came back at its own speed
 * while the fader said otherwise.
 *
 * `preservesPitch` is Master Tempo: on, the key is kept (the browser's own
 * default); off, the pitch follows the tempo, as on a turntable.
 * `webkitPreservesPitch` for the Safari releases that know only that name.
 *
 * Guarded: a rate the browser refuses would throw out of an effect and take
 * the page with it. Refused, the track plays on at the rate it had.
 */
export const applyTempo = (element, rate, keepPitch) => {
  if (!element) {
    return;
  }

  try {
    element.defaultPlaybackRate = rate;
    element.playbackRate = rate;
  } catch {
    // refused: see above
  }

  element.preservesPitch = keepPitch;

  if ('webkitPreservesPitch' in element) {
    element.webkitPreservesPitch = keepPitch;
  }
};

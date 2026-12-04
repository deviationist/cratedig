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
 * The fader belongs to the track it was set on. A pause, a seek or a reload
 * keeps it; any other track starts at 0, so a track is always heard as
 * recorded first, and going back to one heard before starts it at 0 as well.
 * The range and Master Tempo are kept per browser, as preferences.
 */

import { tempoRange } from './tempo';

// a turntable's range and a CDJ's wider one, and the step the fader moves in:
// the narrower range finer, so both have about the same number of steps
export const RANGES = ['8', '16'];
export const DEFAULT_RANGE = '8';
export const SPAN = { 8: 8, 16: 16 };
export const STEP = { 8: 0.02, 16: 0.05 };
export const rangeLabel = (range) => `±${SPAN[range]}%`;

// the widest the fader can go, for a value read back from storage
export const MAX_SPAN = 16;

export const isRange = (value) => RANGES.includes(value);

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
  return Number(Math.min(span, Math.max(-span, stepped)).toFixed(2)) || 0;
};

export const rateOf = (pct) => 1 + pct / 100;

/**
 * Which way the track is moved: faster, slower, or not at all.
 */
export const direction = (pct) =>
  pct >= 0.005 ? 'up' : pct <= -0.005 ? 'down' : 'zero';

/**
 * The change as a CDJ shows it: `+2.50%`, `−1.20%`, `0.00%`, with a real
 * minus sign, the same width as the plus, so the figure does not shift.
 */
export const signed = (pct) => {
  const way = direction(pct);
  const sign = way === 'up' ? '+' : way === 'down' ? '−' : '';

  return `${sign}${(way === 'zero' ? 0 : Math.abs(pct)).toFixed(2)}%`;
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
 * The tempo the track plays at, from its own: `128.00 → 133.12 BPM`, or
 * `128.00 BPM` at 0. Null without a measured tempo.
 */
export const describeRate = (bpm, pct) => {
  if (!valid(bpm) || bpm <= 0) {
    return null;
  }

  if (direction(pct) === 'zero') {
    return `${bpm.toFixed(2)} BPM`;
  }

  return `${bpm.toFixed(2)} → ${(bpm * rateOf(pct)).toFixed(2)} BPM`;
};

/**
 * The BPM the track plays at, alone, for the bar's small readout.
 */
export const bpmAt = (bpm, pct) =>
  valid(bpm) && bpm > 0 ? `${(bpm * rateOf(pct)).toFixed(2)} BPM` : null;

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

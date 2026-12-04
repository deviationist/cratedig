/*
 * The tempo line of an analysis (docs/player-analysis-provider.md, Tempo).
 *
 * The tempo is shown as the measurer found it: a track Rekordbox shows at 86
 * may be measured at 172, and half and double time are not the same tempo, so
 * nothing here halves or doubles it.
 *
 * "Not measured" only where the analyser says it tried: cratedig's own label
 * carries a +t part while its tempo helper works (docs/tempo-helper.md), and an
 * answer under that label without a tempo is one where the measurement failed
 * or found no beat. An analyser that never measures tempo gets no line at all.
 */

const bpm = (value) => `${value.toFixed(2)} BPM`;

const valid = (value) => typeof value === 'number' && Number.isFinite(value);

export const triedTempo = (analysis) =>
  /\+t\d+$/u.test(analysis?.provider?.version ?? '');

/**
 * The lowest and highest tempo of a tempo that changes, as shown: null where
 * it does not change, or changes only below what two decimals show. The
 * helper calls a track not constant for any drift between its segments, and
 * "changing between 128.00 and 128.00" says nothing; the findings line and
 * the Downloads table's BPM column judge it the same way, by this.
 * @param {object} tempo - An analysis's tempo block.
 * @returns {{low: number, high: number}|null} The range, or null.
 */
export const tempoRange = (tempo) => {
  const segments = (tempo?.segments ?? []).filter((segment) =>
    valid(segment?.bpm),
  );

  if (!tempo || tempo.constant || segments.length < 2) {
    return null;
  }

  const tempos = segments.map((segment) => segment.bpm);
  const low = Math.min(...tempos);
  const high = Math.max(...tempos);

  return low.toFixed(2) === high.toFixed(2) ? null : { high, low };
};

export const describeTempo = (analysis) => {
  const tempo = analysis?.tempo;

  if (!tempo || !valid(tempo.bpm) || tempo.bpm <= 0) {
    return triedTempo(analysis) ? 'Tempo: not measured' : null;
  }

  const range = tempoRange(tempo);
  if (!range) {
    return `Tempo: ${bpm(tempo.bpm)}`;
  }

  return `Tempo: ${bpm(tempo.bpm)} at the start, changing between ${range.low.toFixed(2)} and ${bpm(range.high)}`;
};

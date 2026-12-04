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

export const describeTempo = (analysis) => {
  const tempo = analysis?.tempo;

  if (!tempo || !valid(tempo.bpm) || tempo.bpm <= 0) {
    return triedTempo(analysis) ? 'Tempo: not measured' : null;
  }

  const segments = (tempo.segments ?? []).filter((segment) =>
    valid(segment?.bpm),
  );

  if (tempo.constant || segments.length < 2) {
    return `Tempo: ${bpm(tempo.bpm)}`;
  }

  const tempos = segments.map((segment) => segment.bpm);
  const low = Math.min(...tempos);
  const high = Math.max(...tempos);

  return `Tempo: ${bpm(tempo.bpm)} at the start, changing between ${low.toFixed(2)} and ${bpm(high)}`;
};

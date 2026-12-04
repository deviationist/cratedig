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
 *
 * Where the file has a BPM tag of its own, that is the tempo shown, as the
 * Downloads table shows it; the measured tempo is named beside it only where
 * the two clearly disagree (`tagDisagrees`). The server sends the tag beside
 * the analysis, and lib/player/api.js puts it on the document as `fileTag`.
 */

const bpm = (value) => `${value.toFixed(2)} BPM`;

const valid = (value) => typeof value === 'number' && Number.isFinite(value);

const positive = (value) => valid(value) && value > 0;

export const triedTempo = (analysis) =>
  /\+t\d+$/u.test(analysis?.provider?.version ?? '');

/**
 * A BPM tag's value as text, with the digits it holds: a tag of whole beats is
 * 128, not 128.00, since it says no more than that; one with decimals keeps
 * two.
 * @param {number} value - The tag's BPM.
 * @returns {string} The text.
 */
export const tagBpmText = (value) =>
  Number.isInteger(value) ? String(value) : value.toFixed(2);

/**
 * Whether a file's BPM tag and the measured tempo clearly disagree.
 *
 * They agree where the tag is within one beat of the measurement, of twice it,
 * or of half it. One beat, because a tag holds whole beats and a tagger may
 * round or cut (127.98 is tagged 128 or 127). Twice and half, because half and
 * double time are one tempo counted two ways: Rekordbox tags a drum and bass
 * track 86 that is measured at 172. Anything further apart is two tempos.
 * @param {number} tag - The tag's BPM.
 * @param {number} measured - The measured BPM.
 * @returns {boolean} Whether to show both.
 */
export const tagDisagrees = (tag, measured) =>
  positive(tag) &&
  positive(measured) &&
  ![1, 2, 0.5].some((factor) => Math.abs(tag - measured * factor) < 1);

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
  const measured = positive(tempo?.bpm) ? tempo.bpm : null;
  const tag = analysis?.fileTag;

  // the file's own tag first; one that is the measurement itself, written by
  // cratedig, gives way to the measurement it was rounded from
  if (positive(tag?.bpm) && !(tag.measured && measured !== null)) {
    const line = `Tempo: ${tagBpmText(tag.bpm)} BPM, from the file's tag`;

    return tagDisagrees(tag.bpm, measured)
      ? `${line}; measured ${bpm(measured)}, which does not match it`
      : line;
  }

  if (measured === null) {
    return triedTempo(analysis) ? 'Tempo: not measured' : null;
  }

  const range = tempoRange(tempo);
  if (!range) {
    return `Tempo: ${bpm(tempo.bpm)}`;
  }

  return `Tempo: ${bpm(tempo.bpm)} at the start, changing between ${range.low.toFixed(2)} and ${bpm(range.high)}`;
};

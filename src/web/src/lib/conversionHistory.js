import {
  formatBytes,
  formatSeconds,
  getFileExtension,
  getFileName,
} from './util';

/*
 * A download's conversion history, oldest first, as the downloads list carries
 * it in `conversionHistory`. Each step has `id`, `kind`, `at`, `target` (how it
 * was chosen and its settings), and `from` and `to`, the two files as ffprobe
 * read them. Two kinds:
 *
 * - `replace` (`transfers.conversion.original: replace`): the copy took the
 *   download's place. The first one's `from` is what was downloaded. A row
 *   replaced this way is shown as the file it is now: its name and type are
 *   the converted file's, while `filename` stays the peer's name for it.
 * - `copy`: a copy kept beside its original, or in a folder of its own, with
 *   its `path` on the server and `exists`, whether it was there when the list
 *   was served. The row is the original's as before, with a mark that it has
 *   copies.
 */

const stepsOf = (file) =>
  Array.isArray(file?.conversionHistory) ? file.conversionHistory : [];

/**
 * A download's replacements, oldest first.
 * @param {object} file - The transfer.
 * @returns {object[]} The steps; empty where it was never replaced.
 */
export const historyOf = (file) =>
  stepsOf(file).filter((step) => step.kind !== 'copy');

/**
 * A download's converted copies, kept beside it, oldest first.
 * @param {object} file - The transfer.
 * @returns {object[]} The copies' steps; empty where it has none.
 */
export const copiesOf = (file) =>
  stepsOf(file).filter((step) => step.kind === 'copy');

/**
 * Whether a conversion replaced a download's file.
 * @param {object} file - The transfer.
 * @returns {boolean} Whether it did.
 */
export const wasReplaced = (file) => historyOf(file).length > 0;

/**
 * The name of the file a row is now: the converted file's where a conversion
 * replaced it, the peer's name otherwise.
 * @param {object} file - The transfer.
 * @returns {string} The name.
 */
export const currentNameOf = (file) =>
  getFileName(
    String(
      (wasReplaced(file) &&
        (file.localFilename || historyOf(file).at(-1)?.to?.name)) ||
        (file?.filename ?? ''),
    ),
  );

/**
 * The extension of the file a row is now, lowercased, without its dot.
 * @param {object} file - The transfer.
 * @returns {string} The extension, or ''.
 */
export const currentExtensionOf = (file) =>
  getFileExtension(currentNameOf(file));

/**
 * The peer's path with its name swapped for the file's name now, which is
 * what a filter is matched against: the folder is still the peer's, and the
 * type is the file's own.
 * @param {object} file - The transfer.
 * @returns {string} The path.
 */
export const shownPathOf = (file) => {
  const remote = String(file?.filename ?? '');

  if (!wasReplaced(file)) return remote;

  const cut = Math.max(remote.lastIndexOf('\\'), remote.lastIndexOf('/'));

  return `${remote.slice(0, cut + 1)}${currentNameOf(file)}`;
};

/**
 * A format as a person reads it.
 * @param {string} [format] - The format, as the server names it.
 * @returns {string} The words.
 */
export const formatName = (format) => {
  if (format === 'alac') return 'ALAC';
  if (format === 'wv') return 'WavPack';
  if (format === 'opus') return 'Opus';

  return String(format ?? 'unknown').toUpperCase();
};

/**
 * What a converted row's mark says: what it was, and the file downloaded.
 * @param {object} file - The transfer.
 * @returns {string|null} The words, or null for a row never replaced.
 */
export const describeReplaced = (file) => {
  const original = historyOf(file)[0]?.from;

  return original
    ? `Converted from ${formatName(original.format)} (downloaded as ${original.name})`
    : null;
};

const kilohertz = (rate) =>
  `${Number((rate / 1_000).toFixed(3)).toString()} kHz`;

/**
 * What a row's copies mark says: how many, and their formats.
 * @param {object} file - The transfer.
 * @returns {string|null} The words, or null for a row with no copies.
 */
export const describeCopies = (file) => {
  const copies = copiesOf(file);

  if (copies.length === 0) return null;

  const formats = [
    ...new Set(copies.map((copy) => formatName(copy.to?.format))),
  ].join(', ');

  return copies.length === 1
    ? `1 converted copy: ${formats}`
    : `${copies.length} converted copies: ${formats}`;
};

/**
 * A file's audio in a line: "FLAC, lossless, 24-bit, 96 kHz", and for lossy
 * audio its bitrate in place of the depth.
 * @param {object} reading - One side of a step.
 * @returns {string} The line.
 */
export const audioLine = (reading) =>
  [
    formatName(reading.format),
    reading.lossless ? 'lossless' : 'lossy',
    reading.lossless
      ? reading.bitDepth &&
        `${reading.bitDepth}-bit${reading.floatingPoint ? ' float' : ''}`
      : reading.bitrate && `${reading.bitrate} kbps`,
    reading.sampleRate ? kilohertz(reading.sampleRate) : null,
  ]
    .filter(Boolean)
    .join(', ');

const channelsText = (channels) => {
  if (channels === 1) return 'mono';
  if (channels === 2) return 'stereo';

  return channels ? `${channels} channels` : null;
};

/**
 * Everything ffprobe read of one file, as labelled lines. The file's name is
 * not among them: each block names its file itself.
 * @param {object} reading - One side of a step.
 * @returns {Array<[string, string]>} The lines, those with nothing to say left out.
 */
export const readingsOf = (reading) =>
  [
    ['Audio', audioLine(reading)],
    // a lossy file's bitrate is in its audio line already
    [
      'Bitrate',
      reading.lossless && reading.bitrate ? `${reading.bitrate} kbps` : null,
    ],
    ['Channels', channelsText(reading.channels)],
    [
      'Codec',
      reading.codec &&
        (reading.container && reading.container !== reading.codec
          ? `${reading.codec} in ${reading.container}`
          : reading.codec),
    ],
    [
      'Length',
      typeof reading.duration === 'number' && reading.duration > 0
        ? formatSeconds(reading.duration)
        : null,
    ],
    [
      'Size',
      typeof reading.size === 'number' && reading.size > 0
        ? formatBytes(reading.size)
        : null,
    ],
  ].filter(([, value]) => value);

/**
 * How a step's target was chosen, in words.
 * @param {object} [target] - The step's target.
 * @returns {string} The words.
 */
export const targetChosen = (target) => {
  switch (target?.chosen) {
    case 'profile':
      return `${target.name ?? target.profile} (device profile)`;
    case 'rule':
      return target.name ? `Your rule: ${target.name}` : 'Your rule';
    case 'format':
      return `${formatName(target.format)}, chosen for this conversion`;
    default:
      return 'Unknown';
  }
};

const carried = (tags, artwork) => {
  if (tags && artwork) return 'tags and cover carried over';
  if (tags) return 'tags carried over, no cover';
  if (artwork) return 'cover carried over, no tags';

  return 'no tags or cover';
};

/**
 * A step's target settings, in words: "AIFF, at most 48 kHz, at most 24-bit,
 * tags and cover carried over".
 * @param {object} [target] - The step's target.
 * @returns {string} The words.
 */
export const targetSettings = (target) =>
  target
    ? [
        formatName(target.format),
        target.sampleRate && `at most ${kilohertz(target.sampleRate)}`,
        target.bitDepth && `at most ${target.bitDepth}-bit`,
        target.bitrate && `at most ${target.bitrate} kbps`,
        carried(target.tags, target.artwork),
      ]
        .filter(Boolean)
        .join(', ')
    : '';

/**
 * A download's history as the details popup shows it: one block for the file
 * downloaded, then one per conversion. Each conversion's block names how it
 * was chosen, its settings and its file, and of that file's readings only
 * those that changed; the last says it is the file now.
 * @param {object} file - The transfer.
 * @returns {Array<{key: string, title: string, at: string|null, now: boolean, rows: Array<[string, string]>}>}
 * The blocks; empty for a download never replaced.
 */
export const historyBlocks = (file) => {
  const steps = historyOf(file);

  if (steps.length === 0) return [];

  const original = steps[0].from;
  const blocks = [
    {
      at: null,
      key: 'downloaded',
      now: false,
      rows: [
        ['Peer’s name', getFileName(String(file.filename ?? ''))],
        ['File', original.name],
        ...readingsOf(original),
      ],
      title: 'Downloaded',
    },
  ];

  for (const [index, step] of steps.entries()) {
    const before = new Map(readingsOf(step.from));

    blocks.push({
      at: step.at ?? null,
      key: `step-${index}`,
      now: index === steps.length - 1,
      rows: [
        ['Made for', targetChosen(step.target)],
        ['Settings', targetSettings(step.target)],
        ['File', step.to.name],
        ...readingsOf(step.to).filter(
          ([label, value]) => before.get(label) !== value,
        ),
      ],
      title: 'Converted',
    });
  }

  return blocks;
};

/**
 * A download's copies as the details popup shows them: one block each, with
 * its date, what it was made for, its settings, its file and that file's
 * readings, and where it is.
 * @param {object} file - The transfer.
 * @returns {Array<{key: string, id: number, at: string|null, path: string, name: string, exists: boolean, rows: Array<[string, string]>}>}
 * The blocks; empty for a download with no copies.
 */
export const copyBlocks = (file) =>
  copiesOf(file).map((copy, index) => ({
    at: copy.at ?? null,
    // gone only where the server found it gone: an older answer without the
    // field is not taken for a missing file
    exists: copy.exists !== false,
    id: copy.id,
    key: `copy-${copy.id ?? index}`,
    name: copy.to?.name ?? getFileName(String(copy.path ?? '')),
    path: copy.path,
    rows: [
      ['Made for', targetChosen(copy.target)],
      ['Settings', targetSettings(copy.target)],
      ['File', copy.to?.name ?? ''],
      ...(copy.to ? readingsOf(copy.to) : []),
    ],
  }));

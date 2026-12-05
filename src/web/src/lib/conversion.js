import api from './api';
import { extensionOf, PLAYABLE } from './player/rows';
import * as transfers from './transfers';

/**
 * Conversion: a finished download converted with ffmpeg on the server, to a
 * chosen format or for a device (`transfers.conversion`). The server decides
 * everything -- what a file becomes, and whether it may become it at all, which
 * is never upwards -- and says so in words. This asks it, and shows what it
 * says, lossless or lossy always among it.
 */

const settings = (options) => options?.transfers?.conversion;

/**
 * The most downloads one preview may name (ConversionsController.MaximumPreviews).
 */
export const MAXIMUM_PREVIEWS = 100;

/**
 * Whether conversion is on. Options arrive over the hub, so this is false
 * until they do, which errs towards not offering something that would not
 * work.
 * @param {object} options - The server's options.
 * @returns {boolean} Whether it is on.
 */
export const isEnabled = (options) => settings(options)?.enabled === true;

/**
 * Whether a download can be converted: finished, its file recorded and not
 * known to be gone, and audio -- the file the server resolves, deciding again
 * for itself.
 * @param {object} file - The transfer.
 * @returns {boolean} Whether it can.
 */
export const isConvertible = (file) =>
  transfers.isRetrievable(file) &&
  file.localFileExists !== false &&
  PLAYABLE.has(extensionOf(file.filename));

/**
 * Whether a conversion is waiting or running.
 * @param {object} [status] - The row's `conversion`.
 * @returns {boolean} Whether it is.
 */
export const isBusy = (status) =>
  status?.state === 'queued' || status?.state === 'converting';

/**
 * Lossless or lossy, for audio as the server summarised it. Lossless only
 * where the server says so in as many words: a summary that does not say
 * reads as lossy, never the other way round.
 * @param {object} [summary] - The server's summary of some audio.
 * @returns {'lossless'|'lossy'} The label.
 */
export const qualityOf = (summary) =>
  summary?.lossless === true ? 'lossless' : 'lossy';

/**
 * Lossless or lossy, for a copy: lossless only where its source was as well.
 * The server never makes a lossless copy of a lossy file, and this holds the
 * page to the same rule whatever it is sent.
 * @param {object} params
 * @param {object} [params.copy] - The copy's summary.
 * @param {object} [params.source] - The source's summary.
 * @returns {'lossless'|'lossy'} The label.
 */
export const copyQualityOf = ({ copy, source }) =>
  qualityOf(source) === 'lossless' ? qualityOf(copy) : 'lossy';

const kilohertz = (rate) =>
  `${Number((rate / 1_000).toFixed(3)).toString()} kHz`;

/**
 * Some audio as the page shows it: its format, lossless or lossy, and the rest.
 * @param {object} [summary] - The server's summary.
 * @param {'lossless'|'lossy'} [quality] - The label, where the caller has
 * worked it out (see `copyQualityOf`); the summary's own otherwise.
 * @returns {{format: string, quality: string, detail: string}|null} The parts, or null for no audio.
 */
export const audioParts = (summary, quality = qualityOf(summary)) => {
  if (!summary) return null;

  const format =
    summary.format === 'alac' ? 'ALAC' : String(summary.format).toUpperCase();
  const size =
    quality === 'lossless'
      ? summary.bitDepth && `${summary.bitDepth}-bit`
      : summary.bitrate && `${summary.bitrate} kbps`;
  const detail = [size, summary.sampleRate && kilohertz(summary.sampleRate)]
    .filter(Boolean)
    .join(', ');

  return { detail, format, quality };
};

/**
 * What a preview says will happen to one download.
 * @param {object} answer - One of the server's previews.
 * @returns {{kind: 'convert'|'leave'|'refuse'|'unavailable', words: string}} The verdict.
 */
export const verdictOf = (answer) => {
  switch (answer?.outcome) {
    case 'convert':
      return { kind: 'convert', words: answer.reason };
    case 'leave':
      return { kind: 'leave', words: `Left as it is: ${answer.reason}` };
    case 'refuse':
      return { kind: 'refuse', words: `Not converted: ${answer.reason}` };
    default:
      return {
        kind: 'unavailable',
        words: `Cannot be converted: ${answer?.reason ?? 'no answer'}`,
      };
  }
};

/**
 * The downloads a preview says will be converted.
 * @param {object[]} previews - The server's previews.
 * @returns {string[]} Their ids.
 */
export const convertedIds = (previews) =>
  (previews ?? [])
    .filter((answer) => answer.outcome === 'convert')
    .map((answer) => answer.id);

const control = (icon, color, tip, loading = false) => ({
  color,
  icon,
  loading,
  tip,
});

const files = (count) => (count === 1 ? '1 file' : `${count} files`);

/**
 * What the row's control shows for where its conversion stands.
 * @param {object} params
 * @param {object} [params.status] - The row's `conversion`, if any.
 * @returns {{icon: string, color: string, loading: boolean, tip: string}} The control.
 */
export const describeStatus = ({ status }) => {
  switch (status?.state) {
    case 'queued':
      return control(
        'hourglass half',
        'grey',
        'Waiting to convert: one conversion runs at a time',
      );
    case 'converting':
      return control('spinner', 'grey', 'Converting', true);
    case 'done':
      return control('exchange', 'green', `Converted: ${status.message}`);
    case 'left':
      return control('exchange', 'grey', `Not converted, ${status.message}`);
    case 'refused':
      return control('ban', 'orange', `Not converted: ${status.message}`);
    case 'failed':
      return control('exchange', 'red', `Conversion failed: ${status.message}`);
    default:
      return control(
        'exchange',
        'grey',
        'Convert: to an exact format, or compatible with a device',
      );
  }
};

/**
 * What a request to convert did, for a toast.
 * @param {object} response - The server's answer.
 * @returns {{kind: 'success'|'warning', message: string}} The toast.
 */
export const describeRequest = (response) => {
  const queued = response?.queued?.length ?? 0;
  const refused = response?.refused ?? [];

  if (refused.length === 0) {
    return {
      kind: 'success',
      message: `Converting ${files(queued)}, one at a time`,
    };
  }

  return {
    kind: 'warning',
    message: `Converting ${files(queued)}; ${files(refused.length)} refused: ${refused[0].reason}`,
  };
};

/**
 * What several requests to convert did, for one toast.
 * @param {object[]} responses - The server's answers.
 * @returns {{kind: 'success'|'warning', message: string}} The toast.
 */
export const describeRequests = (responses) =>
  describeRequest({
    queued: responses.flatMap((response) => response?.queued ?? []),
    refused: responses.flatMap((response) => response?.refused ?? []),
  });

/**
 * The source types the server converts by, as a person reads them: an M4A is
 * two, by what it holds.
 */
export const TYPE_LABELS = {
  aac: 'M4A (AAC)',
  aiff: 'AIFF',
  alac: 'M4A (ALAC)',
  ape: 'APE',
  flac: 'FLAC',
  mp3: 'MP3',
  ogg: 'OGG',
  opus: 'Opus',
  wav: 'WAV',
  wma: 'WMA',
  wv: 'WavPack',
};

/**
 * A source type as a person reads it.
 * @param {string} [type] - The type, as the server names it.
 * @returns {string|null} The words, or null for no type it knows.
 */
export const typeLabel = (type) => TYPE_LABELS[type] ?? null;

/**
 * Each file's type, from the server's preview of it: the format its source was
 * probed as.
 * @param {object[]} [previews] - The server's previews.
 * @returns {object} The types, by download id; a file it could not read has none.
 */
export const typesOf = (previews) =>
  Object.fromEntries(
    (previews ?? [])
      .filter((answer) => typeLabel(answer?.source?.format))
      .map((answer) => [answer.id, answer.source.format]),
  );

/**
 * The files grouped by extension, each group with its own choice in the
 * dialog: a FLAC and an MP3 seldom want the same thing. Where the files' types
 * are known, an extension holding more than one (an M4A of ALAC beside one of
 * AAC) is split by type, so each group is one type and can start from its rule.
 * @param {object[]} rows - The rows.
 * @param {object} [types] - Each file's type, by download id, where known.
 * @returns {{key: string, extension: string, type: string|undefined, files: object[]}[]}
 * The groups, by extension and then type.
 */
export const groupByExtension = (rows, types = {}) => {
  const groups = new Map();

  for (const row of rows ?? []) {
    const extension = extensionOf(row.filename);
    const type = types[row.id];
    const key = type ? `${extension}:${type}` : extension;
    const group = groups.get(key) ?? { extension, files: [], key, type };

    groups.set(key, { ...group, files: [...group.files, row] });
  }

  return [...groups.values()].sort((a, b) => a.key.localeCompare(b.key));
};

/**
 * Asks the server what converting these downloads would do.
 * @param {string[]} ids - The downloads.
 * @param {object} [target] - What they would be converted for; the configured
 * target when absent.
 * @returns {Promise<object[]>} One preview per download.
 */
export const preview = async (ids, target) =>
  (await api.post('/conversions/preview', { ids, target })).data;

/**
 * Queues downloads for conversion.
 * @param {string[]} ids - The downloads.
 * @param {object} [target] - What they are converted for; the configured
 * target when absent.
 * @returns {Promise<object>} The downloads queued, and those refused with why.
 */
export const convert = async (ids, target) =>
  (await api.post('/conversions', { ids, target })).data;

/**
 * The device profiles a file can be converted for.
 * @returns {Promise<object[]>} The profiles: name, label, what they cover, the maker's source, the formats.
 */
export const profiles = async () =>
  (await api.get('/conversions/profiles')).data;

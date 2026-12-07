import api from './api';
import { currentExtensionOf } from './conversionHistory';
import { estimateCopySize } from './conversionSize';
import { PLAYABLE } from './player/rows';
import * as transfers from './transfers';
import {
  formatBytes,
  formatDate,
  formatHourMinute,
  formatWhen,
  getFileName,
  parseInstant,
} from './util';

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
 * Whether files that are not downloads can be converted: conversion on, and
 * the server taking them (`transfers.conversion.files`, on in the Mac app).
 * @param {object} [options] - The server's options.
 * @returns {boolean} Whether they can.
 */
export const convertsFiles = (options) =>
  isEnabled(options) && settings(options)?.files === true;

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
  PLAYABLE.has(currentExtensionOf(file));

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
 * @returns {{format: string, quality: string, size: string|null, rate: string|null, detail: string}|null}
 * The parts, or null for no audio: `size` is the depth of a lossless line or
 * the bitrate of a lossy one, `detail` the size and rate together.
 */
export const audioParts = (summary, quality = qualityOf(summary)) => {
  if (!summary) return null;

  const format =
    summary.format === 'alac' ? 'ALAC' : String(summary.format).toUpperCase();
  const size =
    (quality === 'lossless'
      ? summary.bitDepth && `${summary.bitDepth}-bit`
      : summary.bitrate && `${summary.bitrate} kbps`) || null;
  const rate = summary.sampleRate ? kilohertz(summary.sampleRate) : null;
  const detail = [size, rate].filter(Boolean).join(', ');

  return { detail, format, quality, rate, size };
};

/**
 * Some audio in words, as a screen reader says it: "AIFF, lossless, 24-bit,
 * 44.1 kHz".
 * @param {object} [summary] - The server's summary.
 * @param {'lossless'|'lossy'} [quality] - The label, where the caller has
 * worked it out; the summary's own otherwise.
 * @returns {string} The words, or nothing for no audio.
 */
export const audioWords = (summary, quality) => {
  const parts = audioParts(summary, quality);

  return parts
    ? [parts.format, parts.quality, parts.size, parts.rate]
        .filter(Boolean)
        .join(', ')
    : '';
};

const isSize = (bytes) =>
  typeof bytes === 'number' && Number.isFinite(bytes) && bytes > 0;

/**
 * A file's size as the page shows it ("31.42 MB"), with the helper every
 * other size on the page uses.
 * @param {number} [bytes] - The size, in bytes.
 * @returns {string|null} The words, or null where there is no size.
 */
export const sizeWords = (bytes) => (isSize(bytes) ? formatBytes(bytes) : null);

/**
 * A source's size, in words: the summary's own, or else the size the caller
 * already has for the file (a registered file's).
 * @param {object} [source] - The source's summary.
 * @param {number} [known] - The file's size from elsewhere, in bytes.
 * @returns {string|null} The words, or null where there is no size.
 */
export const sourceSizeWords = (source, known) =>
  sizeWords(isSize(source?.size) ? source.size : known);

/**
 * A copy's size: its real one once it is made (the server then sends it),
 * and until then an estimate, marked as one ("about 9.8 MB"; see
 * `lib/conversionSize.js` for how).
 * @param {object} params
 * @param {object} [params.copy] - The copy's summary.
 * @param {object} [params.source] - The source's summary.
 * @returns {{bytes: number, estimated: boolean, words: string}|null} The
 * size, or null where there is no copy or too little to estimate from.
 */
export const copySizeOf = ({ copy, source } = {}) => {
  if (!copy) return null;

  if (isSize(copy.size)) {
    return {
      bytes: copy.size,
      estimated: false,
      words: formatBytes(copy.size),
    };
  }

  const bytes = estimateCopySize({ copy, source });

  return isSize(bytes)
    ? { bytes, estimated: true, words: `about ${formatBytes(bytes, 1)}` }
    : null;
};

/**
 * Which of a copy's parts differ from its source's, so the page can show at a
 * glance what converting changes.
 * @param {object} params
 * @param {object} [params.copy] - The copy's summary.
 * @param {object} [params.source] - The source's summary.
 * @returns {{format: boolean, quality: boolean, rate: boolean, size: boolean}} What changes.
 */
export const changesOf = ({ copy, source }) => {
  const before = audioParts(source);
  const after = audioParts(copy, copyQualityOf({ copy, source }));

  if (!before || !after) {
    return { format: false, quality: false, rate: false, size: false };
  }

  return {
    format: before.format !== after.format,
    quality: before.quality !== after.quality,
    rate: Boolean(after.rate) && before.rate !== after.rate,
    size: Boolean(after.size) && before.size !== after.size,
  };
};

/**
 * What a preview says will happen to one download.
 * @param {object} answer - One of the server's previews.
 * @returns {{kind: 'convert'|'leave'|'refuse'|'unavailable', title: string|null, reason: string, words: string}}
 * The verdict: `title` names any outcome but converting ("Left as it is"),
 * `reason` is the server's why, and `words` the two in one line.
 */
export const verdictOf = (answer) => {
  const verdict = (kind, title, reason = answer?.reason ?? 'no answer') => ({
    kind,
    reason,
    title,
    words: title ? `${title}: ${reason}` : reason,
  });

  switch (answer?.outcome) {
    case 'convert':
      return verdict('convert', null, answer.reason ?? '');
    case 'leave':
      return verdict('leave', 'Left as it is');
    case 'refuse':
      return verdict('refuse', 'Not converted');
    default:
      return verdict('unavailable', 'Cannot be converted');
  }
};

const withSize = (words, size) => (size ? `${words}, ${size}` : words);

/**
 * One preview in words, before and then after, as a screen reader says it:
 * "AIFF, lossless, 24-bit, 44.1 kHz, becomes MP3, lossy, 320 kbps, 44.1 kHz",
 * or the source and why it is left or refused. Each side ends with its size
 * where there is one: "..., 31.42 MB, becomes ..., about 9.8 MB".
 * @param {object} answer - One of the server's previews.
 * @returns {string} The words.
 */
export const spokenPreview = (answer) => {
  const verdict = verdictOf(answer);
  const audio = audioWords(answer?.source);
  const before = audio && withSize(audio, sourceSizeWords(answer?.source));
  const after =
    verdict.kind === 'convert'
      ? answer.copy
        ? `becomes ${withSize(
            audioWords(answer.copy, copyQualityOf(answer)),
            copySizeOf(answer)?.words,
          )}`
        : 'is converted'
      : `${verdict.title.toLowerCase()}: ${verdict.reason}`;

  return before ? `${before}, ${after}` : verdict.words;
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
    // the file as it is now: a FLAC a conversion replaced with an AIFF is an AIFF
    const extension = currentExtensionOf(row);
    const type = types[row.id];
    const key = type ? `${extension}:${type}` : extension;
    const group = groups.get(key) ?? { extension, files: [], key, type };

    groups.set(key, { ...group, files: [...group.files, row] });
  }

  return [...groups.values()].sort((a, b) => a.key.localeCompare(b.key));
};

/**
 * Asks the server what converting these downloads would do.
 * @param {string[]} ids - The downloads, or files that are not downloads.
 * @param {object} [target] - What they would be converted for; the configured
 * target when absent.
 * @param {string|null} [directory] - For files that are not downloads, the
 * folder their copies would go in; beside each one when absent.
 * @returns {Promise<object[]>} One preview per download.
 */
export const preview = async (ids, target, directory) =>
  (
    await api.post('/conversions/preview', {
      directory: directory ?? undefined,
      ids,
      target,
    })
  ).data;

/**
 * Queues downloads for conversion.
 * @param {string[]} ids - The downloads, or files that are not downloads.
 * @param {object} [target] - What they are converted for; the configured
 * target when absent.
 * @param {string|null} [directory] - For files that are not downloads, the
 * folder their copies go in; beside each one when absent.
 * @returns {Promise<object>} The downloads queued, and those refused with why.
 */
export const convert = async (ids, target, directory) =>
  (
    await api.post('/conversions', {
      directory: directory ?? undefined,
      ids,
      target,
    })
  ).data;

/**
 * What the app could not take of what was dropped or chosen, for a toast: the
 * one path and why, or how many, and the first one's why.
 * @param {object[]} refused - The paths refused: path, reason.
 * @returns {string} The words.
 */
export const describeRefusedPaths = (refused) => {
  if (refused.length === 1) {
    return `Not converted, ${getFileName(String(refused[0].path ?? ''))}: ${refused[0].reason}`;
  }

  return `${refused.length} not converted; the first: ${refused[0].reason}`;
};

/**
 * The files that are not downloads registered to be converted, each with
 * where its conversion stands.
 * @returns {Promise<object[]>} The files: id, path, name, conversion.
 */
export const registeredFiles = async () =>
  (await api.get('/conversions/files')).data;

/**
 * Clears the list of converted files that are not downloads: those whose
 * conversion has ended are forgotten; their copies stay where they are.
 * @returns {Promise<number>} How many were forgotten.
 */
export const clearRegisteredFiles = async () =>
  (await api.delete('/conversions/files')).data;

/**
 * Where a batch of conversions stands, for its overall line: how many there
 * are, how many have ended, made a copy or failed, and how far the whole has
 * got, each file counting whole once ended and by its own progress while
 * converting.
 * @param {object[]} [registered] - The batch's files, each with its `conversion`.
 * @returns {{total: number, ended: number, converted: number, failed: number, part: number}} Where it stands.
 */
export const batchSummary = (registered) => {
  const list = registered ?? [];
  const states = list.map((file) => file.conversion?.state);
  const ended = list.filter(
    (file) => file.conversion && !isBusy(file.conversion),
  ).length;
  const sum = list.reduce((total, file) => {
    if (file.conversion && !isBusy(file.conversion)) return total + 1;
    if (file.conversion?.state === 'converting') {
      return total + (file.conversion.progress ?? 0);
    }

    return total;
  }, 0);

  return {
    converted: states.filter((state) => state === 'done').length,
    ended,
    failed: states.filter((state) => state === 'failed').length,
    part: list.length === 0 ? 0 : sum / list.length,
    total: list.length,
  };
};

/**
 * A batch's overall line, in words.
 * @param {object} summary - From `batchSummary`.
 * @param {number} summary.converted - The copies made.
 * @param {number} summary.ended - The files ended, one way or another.
 * @param {number} summary.failed - The files that failed.
 * @param {number} summary.total - The files in the batch.
 * @returns {string} The words.
 */
export const describeBatch = ({ converted, ended, failed, total }) => {
  if (ended < total)
    return `Converting ${Math.min(ended + 1, total)} of ${total}`;

  const made =
    total === 1 && converted === 1
      ? 'Converted'
      : `Converted ${converted} of ${total}`;
  return failed > 0 ? `${made}, ${failed} failed` : made;
};

/**
 * Registered files that are not downloads, as rows the Convert dialog takes:
 * the path stands where a download has the peer's name, which is what the
 * dialog reads a file's name and extension from.
 * @param {object[]} [registered] - The server's files: id, path, name.
 * @returns {object[]} The rows.
 */
export const rowsOfFiles = (registered) =>
  (registered ?? []).map((file) => ({
    filename: file.path,
    id: file.id,
    path: file.path,
  }));

/**
 * Whether every one of these files' conversions has ended, one way or another.
 * @param {object[]} [registered] - The server's files, each with its `conversion`.
 * @returns {boolean} Whether none is waiting or running.
 */
export const allEnded = (registered) =>
  (registered ?? []).every((file) => !isBusy(file.conversion));

/**
 * The device profiles a file can be converted for.
 * @returns {Promise<object[]>} The profiles: name, label, what they cover, the maker's source, the formats.
 */
export const profiles = async () =>
  (await api.get('/conversions/profiles')).data;

/**
 * How long a conversion took, in words: one decimal under 10 s ("3.2 s"),
 * whole seconds to a minute ("42 s"), then minutes ("1 min 12 s").
 * @param {number} seconds - The time, in seconds.
 * @returns {string} The words, or an empty string where there is no time.
 */
export const describeDuration = (seconds) => {
  if (typeof seconds !== 'number' || !Number.isFinite(seconds) || seconds < 0) {
    return '';
  }

  if (seconds < 9.95) return `${seconds.toFixed(1)} s`;

  const whole = Math.round(seconds);
  if (whole < 60) return `${whole} s`;

  const minutes = Math.floor(whole / 60);
  const rest = whole % 60;
  return rest === 0 ? `${minutes} min` : `${minutes} min ${rest} s`;
};

/**
 * When a conversion ended and how long it took, for a History row: the time
 * of day ("15:42", with the date where it was not today) and "took 3.2 s"
 * where it ran and finished; and the exact start and end for a tooltip.
 * @param {object} [status] - The server's conversion status.
 * @param {number} [now] - The present, in ms.
 * @returns {{text: string, title: string}|null} The words, or null where the server gave no end.
 */
export const describeTiming = (status, now = Date.now()) => {
  const ended = parseInstant(status?.endedAt);
  if (ended === null) return null;

  const started = parseInstant(status?.startedAt);
  const sameDay =
    new Date(ended).toDateString() === new Date(now).toDateString();
  const when = sameDay ? formatHourMinute(ended) : formatWhen(ended, now);
  const took =
    started !== null && status.state === 'done'
      ? describeDuration((ended - started) / 1_000)
      : '';
  const exact = [
    started === null ? null : `Started ${formatDate(started)}`,
    `${status.state === 'failed' ? 'Failed' : 'Finished'} ${formatDate(ended)}`,
  ].filter(Boolean);

  return {
    text: took ? `${when} · took ${took}` : when,
    title: exact.join('\n'),
  };
};

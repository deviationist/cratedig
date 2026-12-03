/*
 * What a file is converted to, as the Convert dialog lets it be chosen, and the
 * choice last used for files of each extension, remembered in this browser.
 *
 * One module, so that the remembering could move to the server without the
 * dialog noticing: it asks `choiceFor` and tells `rememberChoice`, and nothing
 * else reads or writes the store.
 *
 * A choice is one of two shapes:
 *   { mode: 'format', format, sampleRate, bitDepth, bitrate } -- exact format;
 *     null rate or depth means "same as the source"
 *   { mode: 'device', profile } -- compatible with a device profile, by name
 *
 * Every read is checked for shape, because the store outlives this code: a
 * value written by an older version, or by hand, reads as nothing rather than
 * as a choice the server would refuse.
 */

export const CHOICES_KEY = 'slskd-conversion-choices';

/**
 * The formats a copy can be written in, in the order the dialog offers them.
 */
export const FORMATS = ['aiff', 'wav', 'flac', 'alac', 'mp3', 'aac'];

const LOSSLESS = new Set(['aiff', 'wav', 'flac', 'alac']);

const RATES = [32_000, 44_100, 48_000, 88_200, 96_000, 176_400, 192_000];

/**
 * The bit depths offered for a lossless copy, besides the source's own.
 */
export const BIT_DEPTHS = [16, 24];

/**
 * The bitrates offered for a lossy copy, highest first. The server holds a
 * copy of a lossy file to no more than the file's own, whichever is picked.
 */
export const BITRATES = [320, 256, 224, 192, 160, 128, 96];

/**
 * Whether a format is lossless, and so has a depth rather than a bitrate.
 * @param {string} format - The format.
 * @returns {boolean} Whether it is.
 */
export const isLosslessFormat = (format) => LOSSLESS.has(format);

/**
 * The sample rates a format can be written at, as the server takes them.
 * @param {string} format - The format.
 * @returns {number[]} The rates, in Hz.
 */
export const ratesFor = (format) => {
  if (format === 'mp3') return [32_000, 44_100, 48_000];
  if (format === 'aac') return RATES.filter((rate) => rate <= 96_000);
  return RATES;
};

const FALLBACK = {
  bitDepth: null,
  bitrate: null,
  format: 'aiff',
  mode: 'format',
  sampleRate: null,
};

/**
 * A choice made whole and checked, or null when it is not one: a rate the
 * format does not take is dropped to "same as the source", a depth on a lossy
 * format or a bitrate on a lossless one is dropped, and a lossy format with no
 * bitrate gets the highest.
 * @param {object} choice - A choice, possibly partial or stale.
 * @param {string[]} [profiles] - The profile names there are, where known; a
 * device choice naming none of them is no choice.
 * @returns {object|null} The choice, or null.
 */
export const normalise = (choice, profiles) => {
  if (choice?.mode === 'device') {
    const named = typeof choice.profile === 'string' && choice.profile !== '';
    const known = !profiles || profiles.includes(choice.profile);

    return named && known ? { mode: 'device', profile: choice.profile } : null;
  }

  if (choice?.mode !== 'format' || !FORMATS.includes(choice.format)) {
    return null;
  }

  const lossless = isLosslessFormat(choice.format);

  return {
    bitDepth:
      lossless && BIT_DEPTHS.includes(choice.bitDepth) ? choice.bitDepth : null,
    bitrate: lossless
      ? null
      : BITRATES.includes(choice.bitrate)
        ? choice.bitrate
        : BITRATES[0],
    format: choice.format,
    mode: 'format',
    sampleRate: ratesFor(choice.format).includes(choice.sampleRate)
      ? choice.sampleRate
      : null,
  };
};

/**
 * The choice the server is configured with: what the automatic rule converts
 * for, and the dialog's starting point where nothing is remembered.
 * @param {object} options - The server's options.
 * @param {string[]} [profiles] - The profile names there are, where known.
 * @returns {object} The choice.
 */
export const defaultChoice = (options, profiles) => {
  const settings = options?.transfers?.conversion;

  if (settings?.usesProfile) {
    const device = normalise(
      { mode: 'device', profile: settings.target },
      profiles,
    );

    if (device) return device;
  }

  return (
    normalise(
      {
        bitDepth: settings?.custom?.bitDepth,
        bitrate: settings?.bitrate,
        format: settings?.custom?.format,
        mode: 'format',
        sampleRate: settings?.custom?.sampleRate,
      },
      profiles,
    ) ?? normalise(FALLBACK)
  );
};

const store = () => {
  try {
    return window.localStorage;
  } catch {
    // storage blocked, or a sandboxed frame
    return null;
  }
};

const readAll = (storage) => {
  try {
    const value = JSON.parse(storage?.getItem(CHOICES_KEY) ?? 'null');
    return value && typeof value === 'object' && !Array.isArray(value)
      ? value
      : {};
  } catch {
    return {};
  }
};

const keyOf = (extension) => String(extension ?? '').toLowerCase();

/**
 * The choice last used for files of this extension in this browser, or null.
 * @param {string} extension - The extension, without its dot.
 * @param {object} [params]
 * @param {string[]} [params.profiles] - The profile names there are, where known.
 * @param {object} [params.storage] - The store; the browser's own by default.
 * @returns {object|null} The choice, or null.
 */
export const readChoice = (extension, { profiles, storage = store() } = {}) =>
  normalise(readAll(storage)[keyOf(extension)], profiles);

/**
 * Remembers a choice for files of this extension in this browser.
 * @param {string} extension - The extension, without its dot.
 * @param {object} choice - The choice.
 * @param {object} [storage] - The store; the browser's own by default.
 */
export const rememberChoice = (extension, choice, storage = store()) => {
  const checked = normalise(choice);

  if (!checked || !keyOf(extension)) return;

  try {
    storage?.setItem(
      CHOICES_KEY,
      JSON.stringify({ ...readAll(storage), [keyOf(extension)]: checked }),
    );
  } catch {
    // a full or blocked store loses only the convenience
  }
};

/**
 * The choice the dialog starts a group of files with: the one last used for
 * their extension, or the configured one.
 * @param {object} params
 * @param {string} params.extension - The extension, without its dot.
 * @param {object} params.options - The server's options.
 * @param {string[]} [params.profiles] - The profile names there are, where known.
 * @param {object} [params.storage] - The store; the browser's own by default.
 * @returns {object} The choice.
 */
export const choiceFor = ({ extension, options, profiles, storage }) =>
  readChoice(extension, { profiles, storage }) ??
  defaultChoice(options, profiles);

/**
 * A choice switched to the other way of choosing: to a device, the first
 * profile unless it already names one; to a format, the configured format
 * choice.
 * @param {object} params
 * @param {object} params.choice - The choice as it is.
 * @param {'format'|'device'} params.mode - The way to switch to.
 * @param {object} params.options - The server's options.
 * @param {string[]} params.profiles - The profile names there are.
 * @returns {object} The choice.
 */
export const switchMode = ({ choice, mode, options, profiles }) => {
  if (mode === choice?.mode) return choice;

  const configured = defaultChoice(options, profiles);

  if (mode === 'device') {
    return configured.mode === 'device'
      ? configured
      : normalise({ mode: 'device', profile: profiles?.[0] }, profiles) ??
          choice;
  }

  return configured.mode === 'format' ? configured : normalise(FALLBACK);
};

/**
 * An exact-format choice with one part changed, the rest kept where they still
 * make sense for the format.
 * @param {object} choice - The choice as it is.
 * @param {object} change - The part changed: `format`, `sampleRate`,
 * `bitDepth` or `bitrate`.
 * @returns {object} The choice.
 */
export const changeFormat = (choice, change) =>
  normalise({ ...choice, ...change, mode: 'format' }) ?? choice;

/**
 * What the server is sent for a choice.
 * @param {object} choice - The choice.
 * @returns {object} The request's target.
 */
export const targetOf = (choice) =>
  choice.mode === 'device'
    ? { profile: choice.profile }
    : {
        bitDepth: choice.bitDepth,
        bitrate: choice.bitrate,
        format: choice.format,
        sampleRate: choice.sampleRate,
      };

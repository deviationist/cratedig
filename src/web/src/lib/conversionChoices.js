/*
 * What a file is converted to, as the Convert dialog lets it be chosen, and the
 * choice last used for files of each extension, remembered in this browser.
 *
 * One module, so that the remembering could move to the server without the
 * dialog noticing: it asks `choiceFor` and tells `rememberChoice`, and nothing
 * else reads or writes the store.
 *
 * A choice is one of three shapes:
 *   { mode: 'format', format, sampleRate, bitDepth, bitrate } -- exact format;
 *     null rate or depth means "same as the source"
 *   { mode: 'device', profile } -- compatible with a device profile, by name
 *   { mode: 'leave' } -- not converted
 *
 * Where the server converts by rules (`target: custom`), each file type starts
 * from the rule for it, as an exact-format choice; a type in no rule starts
 * from the choice last used for its extension, or else is left. The rules are
 * the server's (`transfers.conversion.rulesInEffect`), read here, never kept.
 *
 * Every read is checked for shape, because the store outlives this code: a
 * value written by an older version, or by hand, reads as nothing rather than
 * as a choice the server would refuse.
 */

export const CHOICES_KEY = 'slskd-conversion-choices';

// the device last picked under Compatible with, whatever the file type: where
// that way starts next time, apart from any choice kept for a type
export const DEVICE_KEY = 'slskd-conversion-device';

/**
 * The formats a copy can be written in, in the order the dialog offers them.
 */
export const FORMATS = ['aiff', 'wav', 'flac', 'alac', 'mp3', 'aac'];

const LOSSLESS = new Set(['aiff', 'wav', 'flac', 'alac']);

const RATES = [32_000, 44_100, 48_000, 88_200, 96_000, 176_400, 192_000];

/**
 * The bit depths offered for a lossless copy, besides the source's own: the
 * ones the server writes the format at.
 * @param {string} format - The format.
 * @returns {number[]} The depths; none for a lossy format.
 */
export const depthsFor = (format) => {
  if (format === 'aiff' || format === 'wav') return [16, 24, 32];
  if (format === 'flac' || format === 'alac') return [16, 24];
  return [];
};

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

// the source types that are lossy, by the server's names, which are also their
// extensions; an .m4a is AAC or ALAC, and so is neither until the server says
const LOSSY_SOURCES = new Set(['aac', 'mp3', 'ogg', 'opus', 'wma']);

/**
 * Whether files of a type (or, where the server has not said, an extension)
 * are lossy, so that no lossless format is offered for them: a lossy file
 * never becomes lossless.
 * @param {string} [type] - The type, or the extension.
 * @returns {boolean} Whether they are.
 */
export const isLossySource = (type) => LOSSY_SOURCES.has(type);

/**
 * The highest sample rate, bit depth and bitrate among a group's files, where
 * every file's is known: no copy is raised above its source, so nothing above
 * these is worth offering. Null for one not known for every file. `same`
 * holds a value every file has alike, which "same as the source" then is.
 * @param {object[]} sources - The files' sources, as the server describes them.
 * @returns {object} The ceilings, and `same`.
 */
export const sourceCeilings = (sources) => {
  const highest = (key) => {
    const values = sources
      .map((source) => source?.[key])
      .filter((value) => Number.isFinite(value) && value > 0);

    return values.length > 0 && values.length === sources.length
      ? Math.max(...values)
      : null;
  };

  const alike = (key) => {
    const top = highest(key);

    return top !== null && sources.every((source) => source[key] === top)
      ? top
      : null;
  };

  return {
    bitDepth: highest('bitDepth'),
    bitrate: highest('bitrate'),
    same: {
      bitDepth: alike('bitDepth'),
      bitrate: alike('bitrate'),
      sampleRate: alike('sampleRate'),
    },
    sampleRate: highest('sampleRate'),
  };
};

/**
 * "Same as the source" and the one value every file has, as one option: the
 * value's own, marked as the source's own ("44.1 kHz (unchanged)").
 * @param {object[]} options - The options, the first "same as the source".
 * @param {?number} same - The value every file has, where they agree.
 * @returns {object[]} The options.
 */
export const mergeSame = (options, same) => {
  const match = options.find((option) => option.value === same);

  if (!Number.isFinite(same) || !match) return options;

  return options
    .filter((option) => option !== match)
    .map((option) =>
      typeof option.value === 'number'
        ? option
        : { ...option, text: `${match.text} (unchanged)` },
    );
};

/**
 * Options at or below a ceiling, the "same as the source" one kept; all of
 * them where the ceiling is not known or would leave none.
 * @param {object[]} options - The options, each with a numeric `value` or SAME.
 * @param {?number} ceiling - The highest worth offering.
 * @returns {object[]} The options offered.
 */
export const upTo = (options, ceiling) => {
  if (!Number.isFinite(ceiling)) return options;

  const kept = options.filter(
    (option) => typeof option.value !== 'number' || option.value <= ceiling,
  );

  return kept.some((option) => typeof option.value === 'number')
    ? kept
    : options;
};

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

/**
 * The choice that converts nothing.
 */
export const LEAVE = Object.freeze({ mode: 'leave' });

const FALLBACK = {
  bitDepth: null,
  bitrate: null,
  format: 'aiff',
  mode: 'format',
  sampleRate: null,
};

/**
 * A choice made whole and checked, or null when it is not one: a rate the
 * format does not take is dropped to "same as the source", a depth the format
 * is not written at or a bitrate on a lossless one is dropped, and a lossy
 * format with no bitrate gets the highest.
 * @param {object} choice - A choice, possibly partial or stale.
 * @param {string[]} [profiles] - The profile names there are, where known; a
 * device choice naming none of them is no choice.
 * @returns {object|null} The choice, or null.
 */
export const normalise = (choice, profiles) => {
  if (choice?.mode === 'leave') return LEAVE;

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
    bitDepth: depthsFor(choice.format).includes(choice.bitDepth)
      ? choice.bitDepth
      : null,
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
 * The choice the server is configured with, for a device or the older single
 * format: where switching to that way of choosing starts, and, where the
 * server converts for a device, the dialog's starting point when nothing is
 * remembered.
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

/**
 * Whether the server converts by rules: its target is `custom`, and it says
 * which rules are in effect.
 * @param {object} options - The server's options.
 * @returns {boolean} Whether it does.
 */
export const followsRules = (options) => {
  const settings = options?.transfers?.conversion;

  return (
    Boolean(settings) &&
    !settings.usesProfile &&
    Array.isArray(settings.rulesInEffect)
  );
};

/**
 * The rule the server converts files of a type by, or null: a type is in one
 * rule at most.
 * @param {object} options - The server's options.
 * @param {string} [type] - The files' type, as the server names it (`flac`,
 * `alac`, `aac` ...).
 * @returns {object|null} The rule: `from`, `format`, `sampleRate`,
 * `bitDepth`, `bitrate`.
 */
export const ruleFor = (options, type) => {
  if (!type || !followsRules(options)) return null;

  return (
    options.transfers.conversion.rulesInEffect.find(
      (rule) => Array.isArray(rule?.from) && rule.from.includes(type),
    ) ?? null
  );
};

/**
 * A rule as the exact-format choice that does what it does. A bitrate between
 * the steps offered comes down to the step below it, as the server's does.
 * @param {object} rule - The rule.
 * @returns {object|null} The choice, or null for a rule this cannot show.
 */
export const ruleChoice = (rule) => {
  const kbps = Number(rule?.bitrate);
  const bitrate =
    BITRATES.find((step) => step <= kbps) ?? BITRATES[BITRATES.length - 1];

  return normalise({
    bitDepth: rule?.bitDepth ?? null,
    bitrate,
    format: rule?.format,
    mode: 'format',
    sampleRate: rule?.sampleRate ?? null,
  });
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
 * The device last picked under Compatible with, or null.
 * @param {object} [storage] - The store.
 * @returns {?string} The profile's name.
 */
export const readDevice = (storage = store()) => {
  try {
    const value = storage?.getItem(DEVICE_KEY);
    return typeof value === 'string' && value !== '' ? value : null;
  } catch {
    return null;
  }
};

/**
 * Keeps the device just picked under Compatible with, for the next time
 * that way is pressed, in any group.
 * @param {string} profile - The profile's name.
 * @param {object} [storage] - The store.
 */
export const rememberDevice = (profile, storage = store()) => {
  if (typeof profile !== 'string' || profile === '') return;

  try {
    storage?.setItem(DEVICE_KEY, profile);
  } catch {
    // a full or blocked store loses only the convenience
  }
};

/**
 * Whether a choice is saved for files of this extension.
 * @param {string} extension - The extension, without its dot.
 * @param {object} [storage] - The store.
 * @returns {boolean} Whether one is.
 */
export const hasSavedChoice = (extension, storage = store()) =>
  Boolean(keyOf(extension) && readAll(storage)[keyOf(extension)]);

/**
 * Forgets the choice saved for files of this extension, where there is one.
 * @param {string} extension - The extension, without its dot.
 * @param {object} [storage] - The store.
 */
export const forgetChoice = (extension, storage = store()) => {
  if (!hasSavedChoice(extension, storage)) return;

  const rest = { ...readAll(storage) };
  delete rest[keyOf(extension)];

  try {
    storage?.setItem(CHOICES_KEY, JSON.stringify(rest));
  } catch {
    // a full or blocked store keeps it, which costs nothing
  }
};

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
 * The choice the dialog starts a group of files with. Where the server
 * converts by rules: the rule for the files' type, else the choice last used
 * for their extension, else leave them. Where it converts for a device: the
 * choice last used for their extension, else that device.
 * @param {object} params
 * @param {string} params.extension - The extension, without its dot.
 * @param {object} params.options - The server's options.
 * @param {string[]} [params.profiles] - The profile names there are, where known.
 * @param {object} [params.storage] - The store; the browser's own by default.
 * @param {string} [params.type] - The files' type, where the server has said.
 * @returns {object} The choice.
 */
/**
 * The choice that follows a rule, marked as following it (`byRule`), which
 * the dialog shows as "Your rule" pressed. Any change to it goes through
 * `normalise`, which drops the mark: an edited rule is a one-off.
 * @param {object} [rule] - The rule.
 * @returns {?object} The choice, or null without a rule.
 */
export const followingRule = (rule) => {
  const choice = rule ? ruleChoice(rule) : null;

  return choice ? { ...choice, byRule: true } : null;
};

export const choiceFor = ({ extension, options, profiles, storage, type }) => {
  if (followsRules(options)) {
    const rule = ruleFor(options, type);

    return (
      followingRule(rule) ??
      readChoice(extension, { profiles, storage }) ??
      LEAVE
    );
  }

  return (
    readChoice(extension, { profiles, storage }) ??
    defaultChoice(options, profiles)
  );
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
 * A choice switched to another way of choosing: to a device, the configured
 * one or else the first profile; to a format, the rule for the files' type
 * where there is one, else the configured format choice; or to leaving them.
 * @param {object} params
 * @param {object} params.choice - The choice as it is.
 * @param {'format'|'device'|'leave'} params.mode - The way to switch to.
 * @param {object} params.options - The server's options.
 * @param {string[]} params.profiles - The profile names there are.
 * @param {string} [params.type] - The files' type, where the server has said.
 * @returns {object} The choice.
 */
export const switchMode = ({ choice, mode, options, profiles, type }) => {
  if (mode === choice?.mode) return choice;
  if (mode === 'leave') return LEAVE;

  const configured = defaultChoice(options, profiles);

  if (mode === 'device') {
    // the device last picked, else the one configured, else the first
    return (
      normalise({ mode: 'device', profile: readDevice() }, profiles) ??
      (configured.mode === 'device'
        ? configured
        : normalise({ mode: 'device', profile: profiles?.[0] }, profiles)) ??
      choice
    );
  }

  const rule = ruleFor(options, type);

  if (rule) return ruleChoice(rule) ?? normalise(FALLBACK);

  const start = configured.mode === 'format' ? configured : normalise(FALLBACK);

  // a lossy file never becomes lossless: a lossy group starts at MP3 instead
  return isLossySource(type) && isLosslessFormat(start.format)
    ? changeFormat(start, { format: 'mp3' })
    : start;
};

/**
 * Whether a choice does what the rule does, so the dialog can say the files
 * go by their rule rather than by a choice made for this once.
 * @param {object} choice - The choice.
 * @param {object} [rule] - The rule for the files' type.
 * @returns {boolean} Whether it does.
 */
export const isRuleChoice = (choice, rule) => {
  const ruled = rule ? ruleChoice(rule) : null;
  return (
    Boolean(ruled) &&
    JSON.stringify(ruled) === JSON.stringify(normalise(choice))
  );
};

/**
 * What the server is sent for a choice.
 * @param {object} choice - The choice.
 * @returns {object|null} The request's target; null for leaving the files,
 * which asks nothing of the server.
 */
export const targetOf = (choice) => {
  if (choice.mode === 'leave') return null;

  return choice.mode === 'device'
    ? { profile: choice.profile }
    : {
        bitDepth: choice.bitDepth,
        bitrate: choice.bitrate,
        format: choice.format,
        sampleRate: choice.sampleRate,
      };
};

/**
 * The heading every software profile is listed under, after the brands.
 */
export const SOFTWARE_BRAND = 'Software';

const byWords = (a, b) => {
  const left = String(a).toLowerCase();
  const right = String(b).toLowerCase();
  return left < right ? -1 : left > right ? 1 : 0;
};

/**
 * The device profiles as a menu lists them: one group per brand on the
 * product (Pioneer DJ, not AlphaTheta, which makes it), brands A to Z with
 * Software last, and each group's models A to Z, case ignored.
 * @param {object[]} [profiles] - The profiles, as the server lists them.
 * @returns {{ brand: string, profiles: object[] }[]} The groups. Each profile
 *   keeps its fields and has a `brand` and `model`: where the server sent
 *   none, its maker (or Software) and its label stand in.
 */
export const groupProfiles = (profiles) => {
  const groups = new Map();

  for (const profile of profiles ?? []) {
    const brand =
      profile.brand ||
      (profile.kind === 'software' ? SOFTWARE_BRAND : profile.maker || 'Other');
    const model = profile.model || profile.label;

    if (!groups.has(brand)) groups.set(brand, []);
    groups.get(brand).push({ ...profile, brand, model });
  }

  return [...groups.entries()]
    .sort(([a], [b]) =>
      a === SOFTWARE_BRAND ? 1 : b === SOFTWARE_BRAND ? -1 : byWords(a, b),
    )
    .map(([brand, members]) => ({
      brand,
      profiles: members.sort(
        (a, b) => byWords(a.model, b.model) || byWords(a.name, b.name),
      ),
    }));
};

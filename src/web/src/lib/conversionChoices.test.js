import {
  changeFormat,
  choiceFor,
  CHOICES_KEY,
  defaultChoice,
  normalise,
  ratesFor,
  readChoice,
  rememberChoice,
  switchMode,
  targetOf,
} from './conversionChoices';

const memory = (initial = {}) => {
  const values = { ...initial };

  return {
    getItem: (key) => values[key] ?? null,
    setItem: (key, value) => {
      values[key] = String(value);
    },
    values,
  };
};

const PROFILES = ['pioneer-xdj-rx2', 'pioneer-cdj-3000', 'serato-dj-pro'];

const configured = (conversion) => ({ transfers: { conversion } });

const aiff = {
  bitDepth: null,
  bitrate: null,
  format: 'aiff',
  mode: 'format',
  sampleRate: null,
};

describe('remembered per extension', () => {
  it('reads back the choice last used for an extension, whatever its case', () => {
    expect.hasAssertions();

    const storage = memory();

    rememberChoice(
      'FLAC',
      { mode: 'device', profile: 'pioneer-xdj-rx2' },
      storage,
    );
    rememberChoice('wav', { ...aiff, bitDepth: 16 }, storage);

    expect(readChoice('flac', { storage })).toEqual({
      mode: 'device',
      profile: 'pioneer-xdj-rx2',
    });
    expect(readChoice('WAV', { storage })).toEqual({ ...aiff, bitDepth: 16 });
    expect(readChoice('mp3', { storage })).toBeNull();
    expect(JSON.parse(storage.values[CHOICES_KEY])).toHaveProperty('flac');
  });

  it('starts an extension with no remembered choice from the configured one', () => {
    expect.hasAssertions();

    const storage = memory();
    const options = configured({ target: 'serato-dj-pro', usesProfile: true });

    expect(
      choiceFor({ extension: 'flac', options, profiles: PROFILES, storage }),
    ).toEqual({ mode: 'device', profile: 'serato-dj-pro' });

    rememberChoice('flac', { ...aiff, sampleRate: 44_100 }, storage);

    expect(
      choiceFor({ extension: 'flac', options, profiles: PROFILES, storage }),
    ).toEqual({ ...aiff, sampleRate: 44_100 });
  });

  it('reads a store written by hand, by an older version or not at all as nothing', () => {
    expect.hasAssertions();

    const storage = memory({
      [CHOICES_KEY]: JSON.stringify({
        aiff: { mode: 'format' },
        flac: { mode: 'device', profile: 'a-toaster' },
        mp3: 'aiff',
      }),
    });

    expect(readChoice('flac', { profiles: PROFILES, storage })).toBeNull();
    expect(readChoice('mp3', { storage })).toBeNull();
    expect(readChoice('aiff', { storage })).toBeNull();
    expect(
      readChoice('flac', { storage: memory({ [CHOICES_KEY]: '{' }) }),
    ).toBeNull();
    expect(readChoice('flac', { storage: null })).toBeNull();
  });

  it('survives a store that refuses to be written', () => {
    expect.hasAssertions();

    const full = {
      getItem: () => null,
      setItem: () => {
        throw new Error('QuotaExceededError');
      },
    };

    expect(() => rememberChoice('flac', aiff, full)).not.toThrow();
  });
});

describe('defaultChoice', () => {
  it('is the configured format, or the configured device, or AIFF', () => {
    expect.hasAssertions();

    expect(
      defaultChoice(
        configured({
          bitrate: 256,
          custom: { bitDepth: 16, format: 'flac', sampleRate: 48_000 },
          usesProfile: false,
        }),
      ),
    ).toEqual({
      bitDepth: 16,
      bitrate: null,
      format: 'flac',
      mode: 'format',
      sampleRate: 48_000,
    });
    expect(
      defaultChoice(
        configured({ target: 'pioneer-cdj-3000', usesProfile: true }),
        PROFILES,
      ),
    ).toEqual({ mode: 'device', profile: 'pioneer-cdj-3000' });
    expect(defaultChoice(undefined)).toEqual(aiff);
  });
});

describe('normalise and changeFormat', () => {
  it('keeps what still fits the format and drops what does not', () => {
    expect.hasAssertions();

    const lossless = { ...aiff, bitDepth: 24, sampleRate: 96_000 };

    // to MP3: no depth, the highest bitrate, and a rate MP3 has not got goes
    expect(changeFormat(lossless, { format: 'mp3' })).toEqual({
      bitDepth: null,
      bitrate: 320,
      format: 'mp3',
      mode: 'format',
      sampleRate: null,
    });

    // to FLAC: the depth and rate stay
    expect(changeFormat(lossless, { format: 'flac' })).toEqual({
      ...lossless,
      format: 'flac',
    });

    expect(normalise({ ...aiff, bitDepth: 32 }).bitDepth).toBeNull();
    expect(normalise({ format: 'opus', mode: 'format' })).toBeNull();
    expect(ratesFor('mp3')).toEqual([32_000, 44_100, 48_000]);
    expect(ratesFor('aac')).not.toContain(176_400);
  });
});

describe('switchMode', () => {
  it('goes to a device, or back to the configured format', () => {
    expect.hasAssertions();

    const options = configured({
      custom: { format: 'wav' },
      usesProfile: false,
    });

    expect(
      switchMode({ choice: aiff, mode: 'device', options, profiles: PROFILES }),
    ).toEqual({ mode: 'device', profile: 'pioneer-xdj-rx2' });
    expect(
      switchMode({
        choice: { mode: 'device', profile: 'serato-dj-pro' },
        mode: 'format',
        options,
        profiles: PROFILES,
      }),
    ).toEqual({ ...aiff, format: 'wav' });
    expect(
      switchMode({ choice: aiff, mode: 'format', options, profiles: PROFILES }),
    ).toBe(aiff);
  });
});

describe('targetOf', () => {
  it('sends a device by name, and a format with its parts', () => {
    expect.hasAssertions();

    expect(targetOf({ mode: 'device', profile: 'serato-dj-pro' })).toEqual({
      profile: 'serato-dj-pro',
    });
    expect(targetOf({ ...aiff, bitDepth: 16, sampleRate: 44_100 })).toEqual({
      bitDepth: 16,
      bitrate: null,
      format: 'aiff',
      sampleRate: 44_100,
    });
  });
});

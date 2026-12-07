import {
  COVER_ALLOWANCE,
  estimateCopySize,
  LEAST_RATIO,
  PACKED_RATIO,
  TAGS_ALLOWANCE,
} from './conversionSize';

const MB = 1_024 * 1_024;

// five minutes of stereo, as the server summarises it
const flac = {
  bitDepth: 16,
  channels: 2,
  duration: 300,
  format: 'flac',
  lossless: true,
  sampleRate: 44_100,
  size: 32 * MB,
};

const wav = { ...flac, format: 'wav', size: 52_920_044 };

const aac = {
  bitrate: 256,
  channels: 2,
  duration: 300,
  format: 'aac',
  lossless: false,
  sampleRate: 44_100,
  size: 9.7 * MB,
};

// a copy as a preview plans it: the source's length, no size yet
const plan = (values) => ({ channels: 2, duration: 300, ...values });

// the plain PCM of five minutes of stereo
const pcm = (sampleRate, bitDepth) => (300 * sampleRate * 2 * bitDepth) / 8;

describe('estimateCopySize', () => {
  it('takes an MP3 as its length at its bitrate, with a little for tags', () => {
    expect.hasAssertions();

    const copy = plan({ bitrate: 320, format: 'mp3', sampleRate: 44_100 });

    // 300 s at 320 kbps is 12 000 000 bytes
    expect(estimateCopySize({ copy, source: flac })).toBe(
      12_000_000 + TAGS_ALLOWANCE,
    );
    // the bitrate the server planned, which is never above a lossy source's own
    expect(
      estimateCopySize({ copy: { ...copy, bitrate: 192 }, source: aac }),
    ).toBe(7_200_000 + TAGS_ALLOWANCE);
  });

  it('takes an AAC the same way, with the index an M4A keeps of its frames', () => {
    expect.hasAssertions();

    const copy = plan({ bitrate: 256, format: 'aac', sampleRate: 44_100 });
    // 1024 samples a frame, 4 bytes each in the index
    const index = ((300 * 44_100) / 1_024) * 4;

    expect(estimateCopySize({ copy, source: flac })).toBe(
      Math.round(9_600_000 + index + TAGS_ALLOWANCE),
    );
  });

  it('takes a WAV as plain PCM: length, rate, channels and depth', () => {
    expect.hasAssertions();

    const copy = plan({ bitDepth: 16, format: 'wav', sampleRate: 44_100 });

    // 300 s x 44 100 Hz x 2 channels x 2 bytes
    expect(estimateCopySize({ copy, source: flac })).toBe(
      52_920_000 + TAGS_ALLOWANCE,
    );
    // mono is half of it
    expect(
      estimateCopySize({ copy: { ...copy, channels: 1 }, source: flac }),
    ).toBe(26_460_000 + TAGS_ALLOWANCE);
  });

  it('takes an AIFF the same way, at the rate and depth the copy comes down to', () => {
    expect.hasAssertions();

    const source = { ...flac, bitDepth: 24, sampleRate: 96_000 };
    const copy = plan({ bitDepth: 24, format: 'aiff', sampleRate: 48_000 });

    expect(estimateCopySize({ copy, source })).toBe(
      pcm(48_000, 24) + TAGS_ALLOWANCE,
    );
    // no depth named: the server writes 16 bits
    expect(
      estimateCopySize({ copy: { ...copy, bitDepth: null }, source }),
    ).toBe(pcm(48_000, 16) + TAGS_ALLOWANCE);
  });

  it('takes a FLAC of a plain PCM source as the typical share of its PCM size', () => {
    expect.hasAssertions();

    const copy = plan({ bitDepth: 16, format: 'flac', sampleRate: 44_100 });

    expect(estimateCopySize({ copy, source: wav })).toBe(
      Math.round(pcm(44_100, 16) * PACKED_RATIO[16] + TAGS_ALLOWANCE),
    );
    // a 24-bit copy packs less well
    expect(
      estimateCopySize({
        copy: { ...copy, bitDepth: 24 },
        source: { ...wav, bitDepth: 24 },
      }),
    ).toBe(Math.round(pcm(44_100, 24) * PACKED_RATIO[24] + TAGS_ALLOWANCE));
  });

  it('takes an ALAC of a FLAC from the FLAC own size, and the other way round', () => {
    expect.hasAssertions();

    const copy = plan({ bitDepth: 16, format: 'alac', sampleRate: 44_100 });
    // 4096 samples a frame, 4 bytes each in the index
    const index = ((300 * 44_100) / 4_096) * 4;

    // the same audio packed again: the source's size, and the index
    expect(estimateCopySize({ copy, source: flac })).toBe(
      Math.round(flac.size + index),
    );
    expect(
      estimateCopySize({
        copy: { ...copy, format: 'flac' },
        source: { ...flac, format: 'alac' },
      }),
    ).toBe(flac.size);
  });

  it('scales a packed source by the rate, and takes off the bits a lower depth drops', () => {
    expect.hasAssertions();

    const source = {
      ...flac,
      bitDepth: 24,
      sampleRate: 96_000,
      size: 160 * MB,
    };
    // the source's share of its own PCM size, in bits a sample
    const bits = (source.size / pcm(96_000, 24)) * 24;

    // half the rate, the same depth: half the size
    expect(
      estimateCopySize({
        copy: plan({ bitDepth: 24, format: 'flac', sampleRate: 48_000 }),
        source,
      }),
    ).toBe(80 * MB);
    // down to 16 bits: eight bits a sample fewer
    expect(
      estimateCopySize({
        copy: plan({ bitDepth: 16, format: 'flac', sampleRate: 96_000 }),
        source,
      }),
    ).toBe(Math.round((pcm(96_000, 16) * (bits - 8)) / 16));
    // a source that packs very well is held to a least share, not to nothing
    expect(
      estimateCopySize({
        copy: plan({ bitDepth: 16, format: 'flac', sampleRate: 96_000 }),
        source: { ...source, size: 40 * MB },
      }),
    ).toBe(Math.round(pcm(96_000, 16) * LEAST_RATIO));
  });

  it('allows for a cover where the copy carries one', () => {
    expect.hasAssertions();

    const copy = plan({ bitrate: 320, format: 'mp3', sampleRate: 44_100 });

    expect(
      estimateCopySize({ copy: { ...copy, artwork: true }, source: flac }),
    ).toBe(12_000_000 + TAGS_ALLOWANCE + COVER_ALLOWANCE);
    // a packed source's size already holds its cover
    expect(
      estimateCopySize({
        copy: plan({
          artwork: true,
          bitDepth: 16,
          format: 'flac',
          sampleRate: 44_100,
        }),
        source: { ...flac, format: 'alac' },
      }),
    ).toBe(flac.size);
  });

  it('says nothing where there is too little to go on', () => {
    expect.hasAssertions();

    const copy = plan({ bitrate: 320, format: 'mp3', sampleRate: 44_100 });

    expect(estimateCopySize()).toBeNull();
    expect(estimateCopySize({ copy: null, source: flac })).toBeNull();
    // no length, from the copy or its source
    expect(
      estimateCopySize({ copy: { ...copy, duration: null }, source: {} }),
    ).toBeNull();
    // the source's length stands in where the copy names none
    expect(
      estimateCopySize({ copy: { ...copy, duration: null }, source: flac }),
    ).toBe(12_000_000 + TAGS_ALLOWANCE);
    expect(
      estimateCopySize({ copy: { ...copy, bitrate: null }, source: flac }),
    ).toBeNull();
    expect(
      estimateCopySize({ copy: plan({ format: 'ogg' }), source: flac }),
    ).toBeNull();
  });
});

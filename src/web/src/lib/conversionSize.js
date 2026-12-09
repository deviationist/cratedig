/**
 * How large a converted copy will be, worked out before it is made, from what
 * the server says of the source and of the copy it plans (the summaries of a
 * preview or a status: docs/audio-conversion.md, "Sizes"). An estimate, and
 * shown as one ("about 9.8 MB"), and given only where the summaries hold
 * enough to work one out. Each kind follows what the server's ffmpeg
 * arguments do (`ConversionRule.Arguments`):
 *
 * - MP3 and AAC are written at a set bitrate (`-b:a`), never by a quality
 *   setting, so the audio is the length times the bitrate.
 * - WAV and AIFF are plain PCM: length, sample rate, channels and bit depth
 *   multiplied out.
 * - FLAC and ALAC are a share of that PCM size, and the share depends on the
 *   music. Where the source is itself a FLAC or an ALAC and its size is
 *   known, the share is the source's own, so the copy is estimated from it.
 * - FLAC and ALAC from anything else (a WAV, an AIFF, a lossy file, or a
 *   packed source whose size or figures are missing) get no estimate: nothing
 *   in a summary says how well the music packs, and a fixed typical share was
 *   out by about a tenth on real tracks and by up to 41%. Such a copy shows
 *   its size once it is made.
 *
 * No imports, so a script can run it as it is.
 */

/**
 * The least share of its PCM size a packed copy is taken to have, whatever
 * its depth: the floor applies to every estimate, not only where the depth
 * comes down from its source's.
 */
export const LEAST_RATIO = 0.4;

/**
 * Bytes allowed for a header and tags.
 */
export const TAGS_ALLOWANCE = 2 * 1_024;

/**
 * Bytes allowed for a cover carried over: its size is not known before the
 * copy is made, so this is a typical one.
 */
export const COVER_ALLOWANCE = 150 * 1_024;

// the samples in one frame, for the formats an M4A lists frame by frame
const FRAME_SAMPLES = { aac: 1_024, alac: 4_096 };

// the bytes an M4A's index takes for each frame it lists
const INDEX_BYTES_PER_FRAME = 4;

const PACKED = new Set(['alac', 'flac']);

const positive = (value) =>
  typeof value === 'number' && Number.isFinite(value) && value > 0;

// the bytes of plain PCM audio; null where a value is missing
const pcmBytes = ({ bitDepth, channels, duration, sampleRate }) =>
  [bitDepth, channels, duration, sampleRate].every(positive)
    ? (duration * sampleRate * channels * bitDepth) / 8
    : null;

// the share of its PCM size a packed copy takes, from the source's own: null
// unless the source is packed too and its size and PCM figures are known,
// since nothing else says how well this music packs
const packing = (source, depth) => {
  if (!PACKED.has(source?.format) || !positive(source.size)) return null;

  const pcm = pcmBytes(source);

  if (!pcm) return null;

  // in bits a sample: the bits a lower depth drops are mostly noise, which
  // does not pack, so they come off whole
  const bits = (source.size / pcm) * source.bitDepth;
  const dropped = Math.max(0, source.bitDepth - depth);
  const ratio = Math.max((bits - dropped) / depth, LEAST_RATIO);

  // never above plain PCM
  return Math.min(1, ratio);
};

/**
 * The estimated size of a planned copy, in bytes.
 * @param {object} params
 * @param {object} [params.copy] - The copy's summary: format, sampleRate,
 * bitDepth or bitrate, channels, duration, artwork.
 * @param {object} [params.source] - The source's summary: the same, and size.
 * @returns {number|null} The bytes, or null where there is too little to
 * estimate from: no length, a format a copy is not written in, or a FLAC or
 * an ALAC whose source is not a FLAC or an ALAC of a known size.
 */
export const estimateCopySize = ({ copy, source } = {}) => {
  if (!copy) return null;

  const duration = positive(copy.duration) ? copy.duration : source?.duration;
  const channels = positive(copy.channels) ? copy.channels : source?.channels;
  const { format, sampleRate } = copy;

  if (!positive(duration)) return null;

  const cover = copy.artwork === true ? COVER_ALLOWANCE : 0;

  // a lossy copy: the length at its bitrate
  if (format === 'mp3' || format === 'aac') {
    if (!positive(copy.bitrate)) return null;

    const audio = (duration * copy.bitrate * 1_000) / 8;
    const frames =
      format === 'aac' && positive(sampleRate)
        ? (duration * sampleRate) / FRAME_SAMPLES.aac
        : 0;

    return Math.round(
      audio + frames * INDEX_BYTES_PER_FRAME + TAGS_ALLOWANCE + cover,
    );
  }

  // the server writes 16 bits where a plan names no depth
  const pcm = pcmBytes({
    bitDepth: copy.bitDepth ?? 16,
    channels,
    duration,
    sampleRate,
  });

  if (!pcm) return null;

  // plain PCM: nothing packed. A WAV carries no cover (the server sends none)
  if (format === 'wav' || format === 'aiff') {
    return Math.round(pcm + TAGS_ALLOWANCE + cover);
  }

  if (format === 'flac' || format === 'alac') {
    const ratio = packing(source, copy.bitDepth ?? 16);

    // how well the music packs is not known: no estimate
    if (ratio === null) return null;

    const frames =
      format === 'alac' ? (duration * sampleRate) / FRAME_SAMPLES.alac : 0;

    // the source's size already holds its tags and cover, so none are added
    return Math.round(pcm * ratio + frames * INDEX_BYTES_PER_FRAME);
  }

  return null;
};

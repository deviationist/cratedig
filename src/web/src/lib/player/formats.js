/*
 * Whether the browser plays a file's own format, so it can be sent as it is
 * rather than transcoded. Only the browser knows, so it is asked
 * (canPlayType), and its answer is held to the formats the server offers as
 * they are: its player.originals option, comma separated extensions.
 *
 * By default that is FLAC, WAV, MP3, Ogg and Opus: not AIFF, which Chrome and
 * Firefox do not play, and not M4A, which may be ALAC, which Chrome does not.
 * WebKit plays both, so where a Mac's web view is the only browser (the
 * desktop profile) the server offers them too.
 *
 * A "maybe" is taken at its word. Where it is wrong the file fails to load,
 * and the player falls back to a transcode for that track.
 */

export const DEFAULT_ORIGINALS = 'flac,wav,mp3,ogg,opus';

const TYPES = {
  aif: 'audio/aiff',
  aiff: 'audio/aiff',
  flac: 'audio/flac',
  m4a: 'audio/mp4',
  mp3: 'audio/mpeg',
  ogg: 'audio/ogg',
  opus: 'audio/ogg; codecs=opus',
  wav: 'audio/wav',
};

const offeredBy = (originals) =>
  String(originals ?? DEFAULT_ORIGINALS)
    .split(',')
    .map((extension) => extension.trim().replace(/^\./u, '').toLowerCase())
    .filter(Boolean);

export const playsOriginal = (element, format, originals) => {
  const name = String(format ?? '').toLowerCase();
  const type = TYPES[name];

  if (
    !type ||
    !offeredBy(originals).includes(name) ||
    typeof element?.canPlayType !== 'function'
  ) {
    return false;
  }

  try {
    return element.canPlayType(type) !== '';
  } catch {
    return false;
  }
};

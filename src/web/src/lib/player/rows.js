/*
 * Which transfer rows the player offers to play.
 *
 * A finished download only: while one runs, its file is a partial in the
 * incomplete directory, and that is not the track. By extension too, so a
 * cover, a cue sheet or a log arriving with an album gets no button that could
 * only fail. The server decides again for itself (PlayableFile.cs); this is so
 * the page does not offer what the server will refuse.
 */

import { currentNameOf } from '../conversionHistory';

// the same set as Codecs.Playable on the server
export const PLAYABLE = new Set([
  'aac',
  'aif',
  'aiff',
  'alac',
  'ape',
  'flac',
  'm4a',
  'mp3',
  'ogg',
  'opus',
  'wav',
  'wma',
  'wv',
]);

// the extension of a remote filename, which is a Windows path as often as not
export const extensionOf = (filename) => {
  const name = String(filename ?? '')
    .split(/[/\\]/u)
    .pop();
  const dot = name.lastIndexOf('.');

  return dot > 0 ? name.slice(dot + 1).toLowerCase() : '';
};

export const fileNameOf = (filename) =>
  String(filename ?? '')
    .split(/[/\\]/u)
    .pop();

export const isPlayable = (file) =>
  Boolean(file?.id) &&
  file.direction === 'Download' &&
  file.state === 'Completed, Succeeded' &&
  PLAYABLE.has(extensionOf(currentNameOf(file)));

// what the player holds for a row. `file` is where the server wrote the
// download (null for one finished before it recorded that): the Mac app reads
// it in place, where it may (lib/player/nativeAudio.js)
// a BPM from the file's own tag, as the downloads list gives it: a positive
// number, or null
const tagBpm = (value) =>
  typeof value === 'number' && Number.isFinite(value) && value > 0
    ? value
    : null;

export const trackOf = (file) => ({
  artist: null,
  // the file's own BPM tag, for the tempo control where nothing was measured
  bpmTag: tagBpm(file.bpmTag),
  file: file.localFilename || null,
  // the file as it is now, where a conversion replaced the one downloaded
  format: extensionOf(currentNameOf(file)),
  id: file.id,
  title: currentNameOf(file),
  username: file.username ?? '',
});

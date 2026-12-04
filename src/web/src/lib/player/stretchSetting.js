import { hasNativeAudio } from './nativeAudio';

/*
 * The player setting that chooses the time-stretch a changed tempo plays
 * through in a browser, as a sibling project's "Signalsmith player" does:
 * Signalsmith Stretch (stretch.js), on by default, or the browser's own HTML5
 * player, to compare the two. One switch, so the choice lives in one place.
 *
 * Not in the Mac app, which plays every tempo itself (NativeAudio.swift,
 * AVAudioEngine), without a gap and from the file on disk: there the setting
 * is neither shown nor read.
 */

export const STRETCH_KEY = 'slskd-player-time-stretch';

export const STRETCH_SETTING = {
  key: STRETCH_KEY,
  label: 'Signalsmith player',
  on: true,
  // a browser's only
  shown: () => !hasNativeAudio(),
  why: 'On by default. With Tempo control on, a moved tempo plays through Signalsmith Stretch, which is built for music and changes speed without a gap, instead of the browser’s own. Off: the browser’s own HTML5 player, to compare the two. At tempo 0 the track plays untouched either way. The first move on a track loads the whole track into it, which takes a moment (the browser’s own is heard meanwhile) and holds about 90 MB per four minutes of track; tracks over 15 minutes stay with the browser’s own.',
};

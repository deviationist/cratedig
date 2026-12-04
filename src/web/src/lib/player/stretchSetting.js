/*
 * The player setting that chooses the time-stretch a changed tempo plays
 * through, as a sibling project's "Signalsmith player" does: Signalsmith Stretch
 * (stretch.js), on by default, or the player's own, to compare the two (the
 * browser's HTML5 player, or the Mac app's AVAudioEngine). One switch, so the
 * choice lives in one place.
 */

export const STRETCH_KEY = 'slskd-player-time-stretch';

export const STRETCH_SETTING = {
  key: STRETCH_KEY,
  label: 'Signalsmith player',
  on: true,
  why: 'On by default. With Tempo control on, a moved tempo plays through Signalsmith Stretch, which is built for music and changes speed without a gap, instead of the player’s own. Off: the player’s own (the browser’s HTML5 player, or the Mac app’s), to compare the two. At tempo 0 the track plays untouched either way. The first move on a track loads the whole track into it, which takes a moment (the player’s own is heard meanwhile) and holds about 90 MB per four minutes of track; tracks over 15 minutes stay with the player’s own.',
};

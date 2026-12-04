import { busTaps, readLevels, tapAudio } from './meter';
import { isNativeAudio, nativeAudio } from './nativeAudio';

/*
 * The one Web Audio graph the meter reads from, and when it may be built.
 *
 * It is started inside the press, or not at all. iOS lets a page start an
 * AudioContext only during a user gesture, where desktop Chrome accepts any
 * time after the page was touched. Built in an effect once the element
 * reported `playing` -- after the press -- it stayed suspended on an iPhone
 * and the meter read silence.
 *
 * And the element is handed over only once the context runs. Routing it
 * through createMediaElementSource takes its sound out of the normal output and
 * into the graph; into a suspended graph, that is silence. The meter can fail by
 * being blank, never by muting the track.
 *
 * Module state: one element, one context, for the life of the page. A source
 * can be made from an element only once.
 */

let context = null;
let taps = null;

// how loud the player asks for (its volume, 0 when muted), kept for the moment
// the element is tapped
let level = 1;

// in the Mac app, whether the app's player is silenced while the Signalsmith
// stretcher (stretch.js) plays in its place
let nativeSilenced = false;

// told once the graph is live, for what waits on it (the stretcher): a graph
// can come up from any press, not only play's
const liveListeners = new Set();

export const onLive = (listener) => {
  liveListeners.add(listener);

  return () => liveListeners.delete(listener);
};

const announce = () => {
  for (const listener of liveListeners) {
    listener();
  }
};

const tap = (element) => {
  if (!element || !context || context.state !== 'running' || taps) {
    return;
  }

  taps = tapAudio(element, context);

  // from here the graph's gain sets how loud, and the element plays at full
  // scale: WebKit ignores its volume now, and Chrome and Firefox, which do not,
  // would otherwise turn it down twice
  if (taps) {
    taps.gain.gain.value = level;
    element.volume = 1;
    element.muted = false;
    announce();
  }
};

// the element's own volume: full scale once the graph sets the level; the
// Mac app's player plays outside the graph, at the level asked for, or at 0
// while the stretcher is heard in its place
const levelOf = (element, value) => {
  if (isNativeAudio(element)) {
    return nativeSilenced ? 0 : value;
  }

  return taps ? 1 : value;
};

/*
 * How loud the player plays, 0 to 1 (0 is muted). By the element's own volume
 * until it is tapped, and by the graph's gain after: once an element feeds a
 * Web Audio graph, WebKit (Safari, and the Mac app's web view) ignores its
 * volume and mute, and the volume control did nothing there.
 */
export const setOutputLevel = (element, value) => {
  level = value;

  if (taps) {
    taps.gain.gain.value = value;
  }

  if (element) {
    element.volume = levelOf(element, value);
    element.muted = false;
  }
};

// call synchronously from a click or tap handler that is about to play
export const primeAudio = (element) => {
  // the Mac app's player plays outside the page, and measures its own levels:
  // nothing to build here
  if (isNativeAudio(element)) {
    return;
  }

  // iOS treats Web Audio as ambient sound, which the silent switch mutes; a
  // plain <audio> is media. saying this page is a player (iOS 17+) keeps the
  // graph audible with the switch on silent
  try {
    const session = navigator.audioSession;

    if (session && session.type !== 'playback') {
      session.type = 'playback';
    }
  } catch {
    // an old WebKit that has the object but refuses the value
  }

  const Context = window.AudioContext ?? window.webkitAudioContext;

  if (!Context) {
    return;
  }

  try {
    context ??= new Context();
  } catch {
    return;
  }

  // resume() is the call that has to be inside the gesture; what it returns
  // may settle later, and tapping then needs no gesture of its own
  if (context.state === 'running') {
    tap(element);
    return;
  }

  const resuming = context.resume();

  (async () => {
    try {
      await resuming;
      tap(element);
    } catch {
      // stays untapped: plain playback
    }
  })();
};

// what the meter reads, or null while nothing live is there to read -- never
// built, or suspended since (iOS suspends on a call or a lock)
export const meterTaps = () =>
  context && context.state === 'running' ? taps : null;

// the peaks the meter shows, per channel, 0..1: from the Mac app's player
// there, from the graph elsewhere; null while there is nothing to read
export const meterLevels = () => {
  const native = nativeAudio();

  // the graph only while the stretcher plays in place of the app's player
  if (native && (!nativeSilenced || native.paused)) {
    return native.meterLevels();
  }

  const live = meterTaps();

  return live ? readLevels(live) : null;
};

/*
 * The encoding to ask for: AAC for WebKit, the default (Opus) otherwise.
 *
 * Safari plays WebM/Opus, but through a different pipeline from its native
 * formats, and createMediaElementSource reads silence from that one: on an
 * iPhone the meter worked for the MP3s that pass through and for none of the
 * transcoded AIFFs. Every browser on iOS is WebKit. By vendor rather than
 * canPlayType, because the question is not whether it plays -- it does -- but
 * whether Web Audio can hear it, which nothing reports.
 */
export const previewCodec = () => {
  try {
    return navigator.vendor?.startsWith('Apple') ? 'aac' : undefined;
  } catch {
    return undefined;
  }
};

// the Mac app's own context and bus for the stretcher: see liveGraph, below
const startAppGraph = (element) => {
  const Context = window.AudioContext ?? window.webkitAudioContext;

  if (taps || !Context) {
    return;
  }

  try {
    context ??= new Context();
  } catch {
    return;
  }

  const made = busTaps(context);

  if (!made) {
    return;
  }

  made.gain.gain.value = level;
  const silence = (silent) => {
    nativeSilenced = silent;
    element.volume = levelOf(element, level);
  };

  taps = {
    ...made,
    element: { gain: { setTargetAtTime: (value) => silence(value < 0.5) } },
  };

  if (context.state !== 'running') {
    (async () => {
      try {
        await context.resume();
        announce();
      } catch {
        // stays with the app's own player
      }
    })();
  }
};

/*
 * The context and the bus the Signalsmith stretcher (stretch.js) plays into,
 * once they run; null until then.
 *
 * In a browser, the meter's graph, which a press of play starts (primeAudio).
 *
 * In the Mac app there is no element to tap: the app plays the track. There
 * the stretcher gets a context and a bus of its own, made the first time it
 * is wanted (the app's web view starts audio without a press), and in place
 * of the element's gain, the app player's level: 0 while the stretcher is
 * heard. The page's audio session is left as it is, never 'playback': WebKit
 * lists an AudioContext in macOS's Now Playing only when
 * navigator.audioSession.type is 'playback' or 'play-and-record'
 * (AudioContext::isNowPlayingEligible, since 2024), and the app lists the
 * track itself.
 */
export const liveGraph = (element) => {
  if (isNativeAudio(element)) {
    startAppGraph(element);
  }

  return context && context.state === 'running' && taps
    ? { context, taps }
    : null;
};

/*
 * Whether the player's own change of speed is the problem with Master Tempo
 * off as well, so the stretcher plays a moved tempo either way: Apple's. A
 * WebKit element fed to Web Audio plays choppy at any rate but 1 and keeps the
 * key whatever preservesPitch says (WebKit bugs 240405 and 283034), and the
 * Mac app's player drops the sound for a moment at each change of rate. By
 * vendor, as previewCodec is: every browser on iOS is WebKit.
 */
export const elementBendsBadly = () => {
  try {
    return navigator.vendor?.startsWith('Apple') ?? false;
  } catch {
    return false;
  }
};

// for the tests: forget the graph
export const resetAudioGraph = () => {
  context = null;
  taps = null;
  level = 1;
  nativeSilenced = false;
};

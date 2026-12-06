import { offers, post as postToApp } from '../desktopApp';

/*
 * The Mac app's player, in the shape of an <audio> element.
 *
 * In the app, the track is played by the app (AVAudioEngine,
 * macos/Sources/cratedig/NativeAudio.swift) rather than by the web view.
 * WebKit lists any playing <audio> in macOS's Now Playing, and in an app's web
 * view the play button on that row does nothing; the app lists the track
 * itself, so with the web view playing there were two rows, one of them dead.
 * With the app playing, there is one. It also changes the tempo without the
 * gap an <audio> has in WebKit, whose rate change empties what it was about
 * to play.
 *
 * The player (components/Player/PlayerContext.jsx) is written against an
 * <audio>, so this offers the part of one it uses: src, load, play, pause,
 * currentTime, duration, paused, ended, error, volume, muted, playbackRate,
 * defaultPlaybackRate, preservesPitch, canPlayType, and the events. It tells
 * the app what the player asks for, and the app tells it what happens
 * (`window.cratedigAudio`): the position, the length, the levels for the
 * meter, and the events the app sees (playing, waiting, the end, an error, a
 * seek done).
 *
 * One thing an element has not: `file`, the download's own file, which the
 * player names when it asks for the file as it is. The app reads that in place
 * where it is inside the downloads folder, and otherwise what `src` sends.
 *
 * The app offers it by listing `audio` in what it takes
 * (`window.cratedigShell`, lib/desktopApp.js; a Mac app older than that set
 * `window.cratedigNativeAudio`); without that, the page plays through its own
 * <audio>, as in a browser.
 */

// what AVFoundation plays of the formats the server sends as they are; Ogg and
// Opus are not among them, and go as a transcode
const PLAYS = new Set([
  'audio/aiff',
  'audio/flac',
  'audio/mp4',
  'audio/mpeg',
  'audio/wav',
]);

/**
 * Whether the app plays the page's tracks: where it takes `audio`
 * (lib/desktopApp.js). The Windows app does not, so there the page plays
 * through its own <audio>, as in a browser.
 */
export const hasNativeAudio = () => offers('audio');

const SILENCE = [0, 0];

// how often the playhead is said to have moved, as an element says it: the
// app reports the position with the levels, far more often
const TIME_UPDATE_MS = 250;

export class NativeAudio extends EventTarget {
  constructor(post = (message) => postToApp(message)) {
    super();
    this.post = (message) => post({ action: 'audio', ...message });
    this.source = '';
    this.file = null;
    this.generation = 0;
    this.seeks = 0;
    this.level = 1;
    this.silenced = false;
    this.rate = 1;
    this.keepsPitch = true;
    this.updated = 0;
    this.reset();

    window.cratedigAudio = (message) => this.receive(message);
  }

  reset() {
    this.paused = true;
    this.ended = false;
    this.error = null;
    this.duration = Number.NaN;
    this.time = 0;
    this.levels = SILENCE;
    this.seeks = 0;
  }

  // events go out after the call that caused them, in order, as an element's
  // do: a handler never runs inside play()
  fire(type) {
    queueMicrotask(() => this.dispatchEvent(new Event(type)));
  }

  get src() {
    return this.source;
  }

  set src(value) {
    this.source = String(value ?? '');
  }

  getAttribute(name) {
    return name === 'src' && this.source ? this.source : null;
  }

  removeAttribute(name) {
    if (name === 'src') {
      this.source = '';
      this.file = null;
    }
  }

  canPlayType(type) {
    return PLAYS.has(String(type).split(';')[0].trim()) ? 'probably' : '';
  }

  /**
   * Points the app's player at `src`, or at nothing; plays nothing yet.
   */
  load() {
    this.generation += 1;
    this.reset();
    this.post({
      file: this.source ? this.file : null,
      generation: this.generation,
      op: 'load',
      src: this.source ? new URL(this.source, window.location.href).href : null,
    });
  }

  play() {
    if (!this.source) {
      return Promise.reject(
        new DOMException('There is nothing to play', 'NotSupportedError'),
      );
    }

    // an ended element plays from the top
    if (this.ended) {
      this.currentTime = 0;
    }

    if (this.paused) {
      this.paused = false;
      this.ended = false;
      this.fire('play');
    }

    this.post({ generation: this.generation, op: 'play' });

    return Promise.resolve();
  }

  pause() {
    this.post({ generation: this.generation, op: 'pause' });

    if (!this.paused) {
      this.paused = true;
      this.fire('pause');
    }
  }

  get currentTime() {
    return this.time;
  }

  // the playhead moves at once; the app's reports of where it is are held off
  // until it says the seek is done, or the playhead would jump back
  set currentTime(value) {
    const seconds = Number(value);

    if (!Number.isFinite(seconds) || seconds < 0) {
      return;
    }

    this.time = seconds;
    this.ended = false;
    this.seeks += 1;
    this.post({ generation: this.generation, op: 'seek', value: seconds });
  }

  get volume() {
    return this.level;
  }

  set volume(value) {
    this.level = Math.min(1, Math.max(0, Number(value) || 0));
    this.sendVolume();
  }

  get muted() {
    return this.silenced;
  }

  set muted(value) {
    this.silenced = Boolean(value);
    this.sendVolume();
  }

  sendVolume() {
    this.post({ op: 'volume', value: this.silenced ? 0 : this.level });
  }

  /*
   * The tempo (components/Player/Tempo.jsx). The app's player has one rate,
   * which it keeps from track to track and plays at whenever it plays, so
   * `playbackRate` and `defaultPlaybackRate` are the same one here: what an
   * element's pair does, a rate that survives a new source. Not tagged with a
   * load, as the volume is not. Sent only when it changes, with Master Tempo
   * (`preservesPitch`) beside it. The app changes both while the track plays,
   * without a gap (NativeAudio.swift).
   */
  get playbackRate() {
    return this.rate;
  }

  set playbackRate(value) {
    this.changeRate(value);
  }

  get defaultPlaybackRate() {
    return this.rate;
  }

  set defaultPlaybackRate(value) {
    this.changeRate(value);
  }

  get preservesPitch() {
    return this.keepsPitch;
  }

  set preservesPitch(value) {
    const keep = Boolean(value);

    if (keep !== this.keepsPitch) {
      this.keepsPitch = keep;
      this.sendRate();
    }
  }

  // a rate the app's player cannot take (outside 1/32 to 32, PlaybackTempo in
  // NativeAudio.swift) is refused as an element refuses one, and the track
  // plays on at the rate it had. 0 above all: it would stop the track
  changeRate(value) {
    const rate = Number(value);

    if (!Number.isFinite(rate) || rate < 1 / 32 || rate > 32) {
      throw new DOMException(
        'The rate is not one it plays',
        'NotSupportedError',
      );
    }

    if (rate !== this.rate) {
      this.rate = rate;
      this.sendRate();
      this.fire('ratechange');
    }
  }

  sendRate() {
    this.post({
      op: 'rate',
      preservesPitch: this.keepsPitch,
      value: this.rate,
    });
  }

  /*
   * What the app reports: `generation` (the load it is about: anything about
   * an earlier one is dropped), `time`, `duration` (null while unknown),
   * `levels` (the peaks since the last report, per channel, 0..1), and
   * `events`, in the order they happened.
   */
  receive(message) {
    if (!message || message.generation !== this.generation) {
      return;
    }

    if (Number.isFinite(message.duration) && message.duration > 0) {
      this.duration = message.duration;
    }

    if (Array.isArray(message.levels)) {
      this.levels = message.levels;
    }

    const events = Array.isArray(message.events) ? message.events : [];
    const done = events.filter((type) => type === 'seeked').length;
    this.seeks = Math.max(0, this.seeks - done);

    if (this.seeks === 0 && Number.isFinite(message.time)) {
      this.time = message.time;
    }

    for (const type of events) {
      if (this.happened(type, message)) {
        this.fire(type);
      }
    }

    const now = Date.now();

    if (
      events.length === 0 &&
      Number.isFinite(message.time) &&
      now - this.updated >= TIME_UPDATE_MS
    ) {
      this.updated = now;
      this.fire('timeupdate');
    }
  }

  // takes in what an event from the app says, and whether it is news here
  happened(type, message) {
    if (type === 'pause') {
      // paused by the app itself (the end, a failure): one already paused
      // here has said so
      const news = !this.paused;
      this.paused = true;
      return news;
    }

    if (type === 'playing') {
      // the app started late, after a pause it has not heard of yet
      return !this.paused;
    }

    if (type === 'ended' || type === 'error') {
      this.paused = true;
      this.levels = SILENCE;
      this.ended = type === 'ended';
    }

    if (type === 'error') {
      this.error = {
        code: 4,
        message: String(message.error ?? 'could not play it'),
      };
    }

    return true;
  }

  /**
   * The peaks for the meter while it plays, or null.
   */
  meterLevels() {
    return this.paused ? null : this.levels;
  }
}

let instance = null;

/**
 * The page's one native player, or null where the app does not offer it.
 */
export const nativeAudio = () => {
  if (!instance && hasNativeAudio()) {
    instance = new NativeAudio();
  }

  return instance;
};

export const isNativeAudio = (element) => element instanceof NativeAudio;

// for the tests
export const resetNativeAudio = () => {
  instance = null;
  delete window.cratedigAudio;
};

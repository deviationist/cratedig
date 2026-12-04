/*
 * The tempo control's sound through Signalsmith Stretch, in place of the
 * player's own time-stretch. An experimental player setting, off by default
 * (stretchSetting.js).
 *
 * Why. Changing an element's rate on Apple's media stack drops the sound for
 * half a second to two seconds each time (Safari, and the Mac app's player);
 * Chromium does better but not cleanly. Signalsmith Stretch is built for
 * music and takes a new rate in its next block, with no gap. The library is
 * `signalsmith-stretch` 1.3.2 on npm: MIT, published by its author, the same
 * four files as the web release in the author's own repository, no
 * dependencies and no install scripts (checked 2026-12-04).
 *
 * The element stays the player. Play, pause, seeking, the clock, the end of a
 * track, previous and next, and Media Session are still the element's,
 * exactly as before; it keeps playing at the tempo, silenced. The stretcher
 * stands in for its sound only: it follows the element (where it is, whether
 * it plays, how fast) and is put back in step if the two drift apart. In the
 * Mac app the element is the app's player in the shape of one
 * (nativeAudio.js).
 *
 * The whole track at once. The element's own address is fetched and decoded
 * whole, at the context's rate, and handed to the stretcher in one piece: no
 * route on the server, and the library's read loop is used as it is (it does
 * not walk from one added buffer to the next, so one piece is the only shape
 * it plays as released). The cost is memory and a wait: about 90 MB per four
 * minutes of stereo at 48 kHz, briefly twice that while it is handed over,
 * and the whole file has to arrive and decode before the stretcher takes
 * over (the player's own stretch is heard until then). Tracks longer than
 * `LONGEST_S` stay with the player's own.
 *
 * Only while it is needed: the setting on and a tempo off 0, and then Master
 * Tempo on, or a player whose own change of speed is the problem whatever
 * Master Tempo says (`standsIn`). Master Tempo off, the key moves with the
 * tempo (`varispeed`), the way a turntable's does.
 *
 * Limited. Stretching sets a loud master's frequencies in new phase, and the
 * peaks rise, by up to 7.5 dB on one measured track. A compressor set as a
 * limiter sits on the stretcher's output only; the element's path is
 * untouched.
 *
 * On Apple's players the stretcher keeps time instead (`leads`). A WebKit
 * element fed to Web Audio stops at any rate but 1: measured in headless
 * WebKit, its clock stood still for as long as the rate was off 1, and the
 * Mac app's player drops its sound at each change. Followed, the stretcher
 * would stop or jump back with it. So there the element is put where the
 * stretcher is whenever the two drift apart, silenced as before: the bar,
 * the waveform, Media Session and the end of the track still read the
 * element, and the element's own stalls are not heard.
 *
 * Through the meter's graph (audioGraph.js). The two meet at its bus, and the
 * switch between them is a short crossfade of two gains, so the meter reads
 * whichever is heard and the volume control sets both.
 *
 * Loaded when first used. The library (about 97 KB, 44 KB compressed, most
 * of it the stretcher's WebAssembly) is its own chunk, fetched the first time the
 * stretcher stands in, not with every page.
 */

/**
 * The pitch shift, in semitones, that makes a change of speed sound like a
 * turntable's: the key moves with the tempo, by exactly its ratio.
 */
export const varispeed = (rate) => 12 * Math.log2(rate);

// how far the stretcher may wander from the element before it is put back. a
// correction is a small jump, so not for less than an ear would notice
export const DRIFT_S = 0.1;

// how long after a correction before drift is judged again: the node takes a
// moment to land where it was sent
export const SETTLE_S = 0.5;

// the limiter on the stretcher's output: a hard knee at LIMIT_DB and a steep
// ratio, quick to act and quick to let go, so it is not heard pumping on a
// kick. below the threshold it passes the sound as it is
export const LIMIT_DB = -1.5;
export const LIMIT_RATIO = 20;

// the make-up gain a DynamicsCompressorNode adds on its own, in dB: fixed by
// the Web Audio spec, not a setting, (1 / gain at full scale) ^ 0.6. at these
// settings +0.86 dB, enough to put limited peaks back over full scale and to
// make the stretched sound louder than the element's; taken off again after
// the limiter, so below the threshold the two paths play at the same level
export const MAKEUP_DB = -0.6 * LIMIT_DB * (1 - 1 / LIMIT_RATIO);

// the crossfade between the element and the stretcher, as a time constant
export const FADE_S = 0.02;

// how often the node reports where it is
export const UPDATE_S = 0.05;

// how often the clock is looked at while the stretcher keeps time
export const TICK_MS = 250;

// how near the element must land to where it was put for its seek to count
// as that one: the Mac app's player reports where it landed, which can be a
// little off
export const PLACED_S = 0.05;

// the longest track decoded whole: about 350 MB at 48 kHz. a longer one (a
// mix, a radio show) stays with the player's own stretch
export const LONGEST_S = 15 * 60;

/**
 * Whether the stretcher stands in for the element: the setting on and a tempo
 * off 0, and then Master Tempo on, or a player whose own change of speed is
 * the problem with Master Tempo off as well (`bendsBadly`, Apple's).
 */
export const standsIn = ({ keepPitch, moved, on }, bendsBadly) =>
  Boolean(on && moved && (keepPitch || bendsBadly));

export class StretchEngine {
  /*
   * `deps`: `context` (the AudioContext), `taps` (`bus`, where the stretcher
   * plays into, and `element`, the element's gain into it), `element` (the
   * <audio>, or the app's stand-in for one), `makeNode` (a promise of the
   * library's node), `fetchAudio` (the bytes of an address) and `leads`
   * (whether the stretcher keeps time, on Apple's players).
   */
  constructor(deps) {
    this.deps = deps;
    this.node = null;
    this.ready = null;
    this.gain = null;
    this.src = '';
    this.loaded = '';
    this.loading = '';
    this.failed = '';
    this.token = 0;
    this.on = false;
    // Master Tempo: the key kept. off, it moves with the tempo
    this.keepPitch = true;
    this.engaged = false;
    // where the node last said it was, and when (context time)
    this.heard = { at: 0, input: 0 };
    // how far ahead of what is heard the node's own reports run: they give
    // the input it is about to play, its own delay later (about 0.12 s).
    // judged raw, that is a standing drift right at DRIFT_S, and every check
    // would put the audio back by it
    this.ahead = 0;
    // the last report as it came. the node also reports when it is sent a
    // change, and that one is where it is now, with no delay to take off:
    // corrected as well, a burst of tempo changes read as 0.11 s of drift and
    // was put back three times in a second and a half (measured in Chromium)
    this.reported = null;
    // corrections made by the drift check, for a look from the console
    this.resyncs = 0;
    this.settleUntil = 0;
    this.listener = () => {};
    this.said = '';
    // where the element was last put while the stretcher leads, so the seek
    // that makes is not taken for one asked for
    this.placed = null;
    this.timer = null;
    this.events = [
      ['play', () => this.sync()],
      ['playing', () => this.unlessLeading(() => this.sync())],
      ['pause', () => this.sync()],
      ['ended', () => this.sync()],
      ['seeking', () => this.moved()],
      ['seeked', () => this.moved()],
      // buffering: the element stands still, so the stretcher must too.
      // unless it leads: then it is the element's stall, not the track's
      ['waiting', () => this.unlessLeading(() => this.hold())],
      // a fader move is a rate, not a position: re-sending the position on
      // every step of a drag would be a stream of small jumps
      ['ratechange', () => this.rate()],
      ['durationchange', () => this.want()],
      ['timeupdate', () => this.tick()],
    ];

    for (const [type, listener] of this.events) {
      deps.element.addEventListener(type, listener);
    }
  }

  listen(listener) {
    this.listener = listener;
    this.said = '';
    this.report();
  }

  dispose() {
    for (const [type, listener] of this.events) {
      this.deps.element.removeEventListener(type, listener);
    }

    this.set({ on: false, src: '' });
  }

  /**
   * What the player wants now: which address, whether to stand in for it,
   * and whether the key is kept.
   */
  set({ keepPitch = true, on, src }) {
    this.on = Boolean(on);

    if (keepPitch !== this.keepPitch) {
      this.keepPitch = keepPitch;

      if (this.engaged) {
        this.tell({ semitones: this.semitones() });
      }
    }

    if (src !== this.src) {
      this.src = src;
      this.forget();
    }

    if (this.on) {
      this.want();
    } else {
      this.disengage();
    }

    this.report();
  }

  status() {
    if (!this.on) {
      return { phase: 'off' };
    }

    if (this.failed) {
      return { error: this.failed, phase: 'failed' };
    }

    return { phase: this.engaged ? 'active' : 'loading' };
  }

  // told only when it changes: asked on every tick, and a new object each
  // time would be a render of the player four times a second for nothing
  report() {
    const status = this.status();
    const key = `${status.phase}|${status.error ?? ''}`;

    if (key !== this.said) {
      this.said = key;
      this.listener(status);
    }
  }

  // stand in if the track is in, or start loading it
  want() {
    if (!this.on || !this.src || this.failed) {
      return;
    }

    if (this.loaded === this.src) {
      this.engage();
    } else if (this.loading !== this.src) {
      this.load(this.src);
    }

    this.report();
  }

  ensureNode() {
    this.node ??= (async () => {
      const node = await this.deps.makeNode();
      const { context, taps } = this.deps;

      // the limiter: peaks past full scale pulled back in, the level below
      // them left alone, its own make-up gain taken off again (MAKEUP_DB)
      const limit = context.createDynamicsCompressor();
      limit.threshold.value = LIMIT_DB;
      limit.knee.value = 0;
      limit.ratio.value = LIMIT_RATIO;
      limit.attack.value = 0.002;
      limit.release.value = 0.08;
      const unmakeup = context.createGain();
      unmakeup.gain.value = 10 ** (-MAKEUP_DB / 20);
      const gain = context.createGain();
      gain.gain.value = 0;
      node.connect(limit);
      limit.connect(unmakeup);
      unmakeup.connect(gain);
      gain.connect(taps.bus);

      try {
        this.ahead = await node.latency();
      } catch {
        this.ahead = 0;
      }

      await node.setUpdateInterval(UPDATE_S, (input) => {
        this.reported = { at: context.currentTime, input };
        this.heard = {
          at: context.currentTime,
          input: input - this.ahead * this.deps.element.playbackRate,
        };
      });

      this.ready = node;
      this.gain = gain;

      return node;
    })();

    return this.node;
  }

  // the track the element plays, decoded whole, into the node
  async load(src) {
    const { element } = this.deps;

    // the length is known once the element has its metadata; until then this
    // waits (durationchange, or the next tick, asks again)
    if (!Number.isFinite(element.duration) || element.duration <= 0) {
      return;
    }

    if (element.duration > LONGEST_S) {
      this.failed = 'too long to decode whole';
      return;
    }

    this.token += 1;
    const token = this.token;
    this.loading = src;
    this.failed = '';

    try {
      const node = await this.ensureNode();
      const bytes = await this.deps.fetchAudio(src);

      if (token !== this.token) {
        return;
      }

      const audio = await this.deps.context.decodeAudioData(bytes);

      if (token !== this.token) {
        return;
      }

      await node.dropBuffers();

      // two channels whatever the file has: a mono track is its one channel
      // twice, as the element plays it. copied out of the decoded track and
      // transferred, so the node's copy is the only one left once `audio`
      // goes; a buffer listed twice for transfer would throw
      const left = audio.getChannelData(0).slice();
      const right =
        audio.numberOfChannels > 1 ? audio.getChannelData(1).slice() : left;
      await node.addBuffers(
        [left, right],
        left === right ? [left.buffer] : [left.buffer, right.buffer],
      );

      if (token !== this.token) {
        return;
      }

      this.loaded = src;
      this.loading = '';

      if (this.on && this.src === src) {
        this.engage();
      }
    } catch (error) {
      if (token !== this.token) {
        return;
      }

      this.loading = '';
      this.failed = error instanceof Error ? error.message : String(error);
    }

    this.report();
  }

  // another track: what the node holds is the old one's
  forget() {
    this.token += 1;
    this.disengage();
    this.loaded = '';
    this.loading = '';
    this.failed = '';
    this.ready?.dropBuffers();
  }

  // start standing in. only the change: the position is sent once here and
  // then on the element's own events
  engage() {
    if (!this.ready || !this.gain || this.engaged) {
      return;
    }

    this.engaged = true;
    const now = this.deps.context.currentTime;
    this.gain.gain.setTargetAtTime(1, now, FADE_S);
    this.deps.taps.element.gain.setTargetAtTime(0, now, FADE_S);
    this.sync();

    // a stalled element says nothing, so the clock is the stretcher's own
    if (this.deps.leads) {
      this.timer = setInterval(() => this.tick(), TICK_MS);
    }
  }

  disengage() {
    if (!this.engaged) {
      return;
    }

    this.engaged = false;
    clearInterval(this.timer);
    this.timer = null;
    this.placed = null;
    const now = this.deps.context.currentTime;
    this.deps.taps.element.gain.setTargetAtTime(1, now, FADE_S);
    this.gain?.gain.setTargetAtTime(0, now, FADE_S);
    // after the fade, not before it: stopped at once, the fade would be of
    // silence
    this.tell({ active: false, outputTime: now + 6 * FADE_S });
  }

  // put the node where the element is, doing what it does
  sync() {
    if (!this.engaged || !this.ready) {
      return;
    }

    const { context, element } = this.deps;

    // another track on the element, before the player has said so: what the
    // node holds is the last one's, and is not to be heard at this one's time
    if (element.src !== this.src) {
      this.disengage();
      this.report();
      return;
    }

    const input = element.currentTime;
    this.tell({
      active: !element.paused && !element.ended,
      input,
      rate: element.playbackRate,
      semitones: this.semitones(),
    });
    this.heard = { at: context.currentTime, input };
    this.settleUntil = context.currentTime + SETTLE_S;
  }

  unlessLeading(action) {
    if (!this.deps.leads) {
      action();
    }
  }

  // a seek: followed, unless it is the element being put where the
  // stretcher is
  moved() {
    const { element } = this.deps;

    if (
      this.placed !== null &&
      Math.abs(element.currentTime - this.placed) < PLACED_S
    ) {
      return;
    }

    this.placed = null;
    this.sync();
  }

  hold() {
    if (this.engaged) {
      this.tell({ active: false });
    }
  }

  rate() {
    if (this.engaged) {
      this.tell({
        rate: this.deps.element.playbackRate,
        semitones: this.semitones(),
      });
    }
  }

  // a change sent to the node. its answer comes straight after its own
  // report of where it is, with nothing between, so that report is the one
  // in hand when the answer arrives, and it is taken as it is
  async tell(change) {
    const node = this.ready;

    if (!node) {
      return;
    }

    await node.schedule(change);

    if (node === this.ready && this.reported) {
      this.heard = { ...this.reported };
    }
  }

  // none with the key kept; the tempo's own ratio without
  semitones() {
    return this.keepPitch ? 0 : varispeed(this.deps.element.playbackRate);
  }

  // on the element's clock: the track loaded if it was waiting for its
  // length, and back in step if the two have drifted apart
  tick() {
    if (!this.on) {
      return;
    }

    if (!this.engaged) {
      this.want();
      return;
    }

    const { context, element } = this.deps;

    if (element.paused || context.currentTime < this.settleUntil) {
      return;
    }

    if (Math.abs(this.drift()) > DRIFT_S) {
      this.resyncs += 1;

      if (this.deps.leads) {
        this.place();
      } else {
        this.sync();
      }
    }
  }

  // the element put where the stretcher is: the other way round from sync,
  // where the stretcher keeps time. at the end of the track, the end, so
  // the element ends as the stretcher runs out
  place() {
    const { context, element } = this.deps;
    const at =
      this.heard.input +
      (context.currentTime - this.heard.at) * element.playbackRate;
    const end = element.duration;
    this.placed = Number.isFinite(end) ? Math.min(at, end) : at;
    element.currentTime = this.placed;
    this.settleUntil = context.currentTime + SETTLE_S;
  }

  /**
   * How far the node is from the element now, in seconds: where it last said
   * it was, carried forward at the rate while playing.
   */
  drift() {
    const { context, element } = this.deps;
    const moving = element.paused
      ? 0
      : (context.currentTime - this.heard.at) * element.playbackRate;

    return this.heard.input + moving - element.currentTime;
  }
}

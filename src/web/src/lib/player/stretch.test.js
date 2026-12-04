import {
  DRIFT_S,
  FADE_S,
  LONGEST_S,
  MAKEUP_DB,
  SETTLE_S,
  standsIn,
  StretchEngine,
  TICK_MS,
  varispeed,
} from './stretch';

// the tempo's sound through Signalsmith Stretch: the engine that makes the
// stretcher follow the player's element, without a browser's audio. the
// element stays the player, so what is asserted is what the stretcher is told
// (where, whether, how fast) and which of the two the bus hears

class Param {
  constructor(value = 1) {
    this.value = value;
  }

  setTargetAtTime(value) {
    this.value = value;
  }
}

const gainNode = () => ({ connect: jest.fn(), gain: new Param() });

const compressor = () => ({
  attack: new Param(),
  connect: jest.fn(),
  knee: new Param(),
  ratio: new Param(),
  release: new Param(),
  threshold: new Param(),
});

class FakeNode {
  constructor() {
    this.calls = [];
    this.pieces = [];
    this.transfers = [];
    this.dropped = 0;
    this.ahead = 0;
    this.report = null;
  }

  connect() {
    return this;
  }

  // as the library does, a change is answered with a report of where the
  // node is now, just before the answer itself
  schedule(change) {
    this.calls.push(change);

    if (this.now !== undefined) {
      this.report?.(this.now);
    }

    return Promise.resolve();
  }

  addBuffers(buffers, transfer) {
    this.pieces.push(buffers);
    this.transfers.push(transfer);
    return Promise.resolve(0);
  }

  dropBuffers() {
    this.dropped++;
    return Promise.resolve();
  }

  setUpdateInterval(seconds, callback) {
    this.report = callback;
    return Promise.resolve();
  }

  latency() {
    return Promise.resolve(this.ahead);
  }

  last() {
    return this.calls.at(-1);
  }
}

class FakeElement extends EventTarget {
  constructor() {
    super();
    this.currentTime = 0;
    this.duration = 70;
    this.paused = true;
    this.ended = false;
    this.playbackRate = 1;
    this.pauses = 0;
    this.loads = 0;
    this.src = '/a';
  }

  fire(type) {
    this.dispatchEvent(new Event(type));
  }

  // counted: a tempo change must never call either
  pause() {
    this.pauses++;
  }

  load() {
    this.loads++;
  }
}

// a decoded track, `seconds` long at 1 kHz, each channel filled with its own
// number so a piece says which channel it came from
const decoded = (seconds, channels = 2) => ({
  getChannelData: (channel) =>
    new Float32Array(seconds * 1_000).fill(channel + 1),
  length: seconds * 1_000,
  numberOfChannels: channels,
  sampleRate: 1_000,
});

const rig = ({
  ahead = 0,
  channels = 2,
  leads = false,
  fetchAudio = () => Promise.resolve(new ArrayBuffer(8)),
  seconds = 70,
} = {}) => {
  const node = new FakeNode();
  node.ahead = ahead;
  const element = new FakeElement();
  const own = gainNode();
  const gains = [];
  const context = {
    createDynamicsCompressor: compressor,
    createGain: () => {
      const made = gainNode();
      gains.push(made);
      return made;
    },
    currentTime: 10,
    decodeAudioData: jest.fn(() => Promise.resolve(decoded(seconds, channels))),
  };
  const engine = new StretchEngine({
    context,
    element,
    fetchAudio,
    leads,
    makeNode: () => Promise.resolve(node),
    taps: { bus: {}, element: own },
  });
  const seen = [];
  engine.listen((status) => seen.push(status));
  // the stretcher's own gain into the bus: the last one made
  const stretchGain = () => gains.at(-1)?.gain.value;

  return { context, element, engine, gains, node, own, seen, stretchGain };
};

const flush = async () => {
  for (let index = 0; index < 10; index++) {
    await new Promise((resolve) => {
      setTimeout(resolve, 0);
    });
  }
};

describe('when it stands in', () => {
  it('needs the setting, a moved tempo, and Master Tempo or an Apple player', () => {
    expect.hasAssertions();
    expect(standsIn({ keepPitch: true, moved: true, on: true }, false)).toBe(
      true,
    );
    expect(standsIn({ keepPitch: true, moved: true, on: false }, true)).toBe(
      false,
    );
    expect(standsIn({ keepPitch: true, moved: false, on: true }, true)).toBe(
      false,
    );
    // Master Tempo off is a plain resample in Chromium, which stays
    expect(standsIn({ keepPitch: false, moved: true, on: true }, false)).toBe(
      false,
    );
    expect(standsIn({ keepPitch: false, moved: true, on: true }, true)).toBe(
      true,
    );
  });

  it('moves the key by the tempo’s own ratio with Master Tempo off', () => {
    expect.hasAssertions();
    expect(varispeed(1)).toBe(0);
    expect(varispeed(2)).toBeCloseTo(12);
    expect(varispeed(0.94)).toBeCloseTo(-1.071, 3);
  });
});

describe('standing in', () => {
  it('only once the track is in it, crossfading the element out', async () => {
    expect.hasAssertions();

    const { engine, own, seen, stretchGain } = rig();
    engine.set({ on: true, src: '/a' });

    expect(seen.at(-1).phase).toBe('loading');
    // meanwhile the element is heard: the player's own stretch, never silence
    expect(own.gain.value).toBe(1);

    await flush();

    expect(seen.at(-1).phase).toBe('active');
    expect(own.gain.value).toBe(0);
    expect(stretchGain()).toBe(1);
  });

  it('sends the whole track over in one piece, transferred rather than copied', async () => {
    expect.hasAssertions();

    const { engine, node } = rig({ seconds: 70 });
    engine.set({ on: true, src: '/a' });
    await flush();

    expect(node.pieces).toHaveLength(1);
    expect(node.pieces[0][0]).toHaveLength(70 * 1_000);
    expect(node.transfers[0]).toStrictEqual(
      node.pieces[0].map((piece) => piece.buffer),
    );
  });

  it('plays a mono track as its one channel twice, transferred once', async () => {
    expect.hasAssertions();

    const { engine, node } = rig({ channels: 1 });
    engine.set({ on: true, src: '/a' });
    await flush();

    expect(node.pieces[0][1]).toBe(node.pieces[0][0]);
    expect(node.transfers[0]).toHaveLength(1);
  });

  it('limits its output and takes the make-up gain off again', async () => {
    expect.hasAssertions();

    const { engine, gains } = rig();
    engine.set({ on: true, src: '/a' });
    await flush();

    // the gain after the limiter undoes the compressor's own make-up gain
    expect(MAKEUP_DB).toBeCloseTo(0.855, 3);
    expect(gains[0].gain.value).toBeCloseTo(10 ** (-MAKEUP_DB / 20));
  });

  it('waits for the track’s length before loading it', async () => {
    expect.hasAssertions();

    const fetchAudio = jest.fn(() => Promise.resolve(new ArrayBuffer(8)));
    const { element, engine, seen } = rig({ fetchAudio });
    element.duration = Number.NaN;
    engine.set({ on: true, src: '/a' });
    await flush();

    expect(fetchAudio).not.toHaveBeenCalled();
    expect(seen.at(-1).phase).toBe('loading');

    element.duration = 70;
    element.fire('durationchange');
    await flush();

    expect(fetchAudio).toHaveBeenCalledTimes(1);
    expect(seen.at(-1).phase).toBe('active');
  });

  it('leaves a track too long to decode whole with the player’s own', async () => {
    expect.hasAssertions();

    const fetchAudio = jest.fn(() => Promise.resolve(new ArrayBuffer(8)));
    const { element, engine, own, seen } = rig({ fetchAudio });
    element.duration = LONGEST_S + 1;
    engine.set({ on: true, src: '/a' });
    await flush();

    expect(fetchAudio).not.toHaveBeenCalled();
    expect(seen.at(-1)).toStrictEqual({
      error: 'too long to decode whole',
      phase: 'failed',
    });
    expect(own.gain.value).toBe(1);
  });

  it('switches back: the element heard again, the stretcher stopped after the fade', async () => {
    expect.hasAssertions();

    const { context, engine, node, own, seen, stretchGain } = rig();
    engine.set({ on: true, src: '/a' });
    await flush();
    engine.set({ on: false, src: '/a' });

    expect(own.gain.value).toBe(1);
    expect(stretchGain()).toBe(0);
    expect(node.last()).toStrictEqual({
      active: false,
      outputTime: context.currentTime + 6 * FADE_S,
    });
    expect(seen.at(-1).phase).toBe('off');

    // and back on at once: the track is still in it
    engine.set({ on: true, src: '/a' });

    expect(seen.at(-1).phase).toBe('active');
    expect(own.gain.value).toBe(0);
  });

  it('leaves a track that will not load with the player’s own, and says why', async () => {
    expect.hasAssertions();

    const { engine, own, seen } = rig({
      fetchAudio: () => Promise.reject(new Error('HTTP 404')),
    });
    engine.set({ on: true, src: '/a' });
    await flush();

    expect(seen.at(-1)).toStrictEqual({ error: 'HTTP 404', phase: 'failed' });
    expect(own.gain.value).toBe(1);
  });
});

describe('another track', () => {
  it('drops the old one at once, and a late arrival of it is ignored', async () => {
    expect.hasAssertions();

    let releaseA;
    const fetchAudio = jest
      .fn()
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            releaseA = resolve;
          }),
      )
      .mockResolvedValue(new ArrayBuffer(8));
    const { element, engine, node, seen } = rig({ fetchAudio });
    engine.set({ on: true, src: '/a' });
    await flush();
    element.src = '/b';
    engine.set({ on: true, src: '/b' });
    await flush();

    expect(seen.at(-1).phase).toBe('active');
    expect(node.pieces).toHaveLength(1);

    releaseA(new ArrayBuffer(8));
    await flush();

    // still only b's
    expect(node.pieces).toHaveLength(1);
  });
});

// a track playing at 12 s, with the stretcher standing in
const playing = async (options) => {
  const made = rig(options);
  made.element.paused = false;
  made.element.currentTime = 12;
  made.engine.set({ on: true, src: '/a' });
  await flush();

  return made;
};

describe('following the element', () => {
  it('starts where the element is, at its rate, playing as it plays', async () => {
    expect.hasAssertions();

    const { element, engine, node } = rig();
    element.currentTime = 12;
    element.playbackRate = 0.96;
    element.paused = false;
    engine.set({ on: true, src: '/a' });
    await flush();

    expect(node.last()).toStrictEqual({
      active: true,
      input: 12,
      rate: 0.96,
      semitones: 0,
    });
  });

  it('is told the new rate on a tempo change, and nothing about the position', async () => {
    expect.hasAssertions();

    const { element, node } = await playing();
    element.playbackRate = 1.05;
    element.fire('ratechange');

    expect(node.last()).toStrictEqual({ rate: 1.05, semitones: 0 });
  });

  it('never pauses or reloads the element on a burst of tempo changes', async () => {
    expect.hasAssertions();

    const { element, node } = await playing();
    const before = node.calls.length;

    // thirty changes, +5% and -5% in turn
    for (let index = 0; index < 30; index++) {
      element.playbackRate = 1 + 0.05 * (-1) ** index;
      element.fire('ratechange');
    }

    expect(element.pauses).toBe(0);
    expect(element.loads).toBe(0);
    expect(node.calls.slice(before)).toHaveLength(30);
    // each one a rate alone: never stopped, never sent somewhere else
    for (const call of node.calls.slice(before)) {
      expect(Object.keys(call).sort()).toStrictEqual(['rate', 'semitones']);
    }
  });

  it('moves the key with the tempo when Master Tempo is switched off', async () => {
    expect.hasAssertions();

    const { element, engine, node } = await playing();
    element.playbackRate = 0.94;
    engine.set({ keepPitch: false, on: true, src: '/a' });

    expect(node.last().semitones).toBeCloseTo(varispeed(0.94));
  });

  it('follows a seek and a pause', async () => {
    expect.hasAssertions();

    const { element, node } = await playing();
    element.currentTime = 40;
    element.fire('seeked');

    expect(node.last()).toMatchObject({ active: true, input: 40 });

    element.paused = true;
    element.fire('pause');

    expect(node.last()).toMatchObject({ active: false });
  });

  it('steps back at once when the element has another track', async () => {
    expect.hasAssertions();

    const { element, engine, node, own } = await playing();
    element.src = '/b';
    element.fire('play');

    expect(own.gain.value).toBe(1);
    expect(node.last()).toMatchObject({ active: false });
    expect(engine.status().phase).toBe('loading');
  });

  it('stops with the element at the end of the track', async () => {
    expect.hasAssertions();

    const { element, node } = await playing();
    element.paused = true;
    element.ended = true;
    element.fire('ended');

    expect(node.last()).toMatchObject({ active: false });
  });

  it('is put back in step past DRIFT_S, and not while it settles', async () => {
    expect.hasAssertions();

    const { context, element, engine, node } = await playing();
    // inside the settling time: no judgement
    node.report(element.currentTime + 1);
    element.fire('timeupdate');

    expect(engine.resyncs).toBe(0);

    context.currentTime += SETTLE_S + 0.01;
    node.report(element.currentTime + DRIFT_S * 2);
    element.fire('timeupdate');

    expect(engine.resyncs).toBe(1);
    expect(node.last()).toMatchObject({ input: element.currentTime });
  });

  it('takes the report that answers a change as it is, with no delay off it', async () => {
    expect.hasAssertions();

    const { context, element, engine, node } = await playing({ ahead: 0.12 });
    context.currentTime += SETTLE_S + 0.01;
    node.now = element.currentTime;

    // a burst of tempo changes, each answered with where the node is
    for (const rate of [1.05, 0.95, 1.05, 0.95]) {
      element.playbackRate = rate;
      element.fire('ratechange');
      await flush();
      element.fire('timeupdate');
    }

    expect(engine.drift()).toBeCloseTo(0);
    expect(engine.resyncs).toBe(0);
  });

  it('takes its own delay off its reports, so it is not corrected for it', async () => {
    expect.hasAssertions();

    const { context, element, engine, node } = await playing({ ahead: 0.12 });
    context.currentTime += SETTLE_S + 0.01;
    node.report(element.currentTime + 0.12);
    element.fire('timeupdate');

    expect(engine.resyncs).toBe(0);
    expect(engine.drift()).toBeCloseTo(0);
  });
});

describe('keeping time, on Apple’s players', () => {
  // a WebKit element fed to Web Audio stands still at any rate but 1, and the
  // Mac app's player drops its sound at each change: there the stretcher
  // keeps time, and the element is put where it is

  afterEach(() => {
    jest.useRealTimers();
  });

  it('puts the element where the stretcher is, rather than the other way round', async () => {
    expect.hasAssertions();

    const { context, element, engine, node } = await playing({ leads: true });
    const sent = node.calls.length;
    context.currentTime += SETTLE_S + 0.01;
    // the element stalled at 12 s while the stretcher played on to 13
    node.report(13);
    element.fire('timeupdate');

    expect(element.currentTime).toBeCloseTo(13);
    // and the stretcher was not sent back to the stalled element
    expect(node.calls).toHaveLength(sent);

    engine.dispose();
  });

  it('does not take the element’s own stall for buffering', async () => {
    expect.hasAssertions();

    const { element, engine, node } = await playing({ leads: true });
    const sent = node.calls.length;
    element.fire('waiting');
    element.fire('playing');

    expect(node.calls).toHaveLength(sent);

    engine.dispose();
  });

  it('ignores the seek it made, and follows one asked for', async () => {
    expect.hasAssertions();

    const { context, element, engine, node } = await playing({ leads: true });
    context.currentTime += SETTLE_S + 0.01;
    node.report(13);
    element.fire('timeupdate');
    const sent = node.calls.length;
    element.fire('seeking');
    element.fire('seeked');

    expect(node.calls).toHaveLength(sent);

    element.currentTime = 60;
    element.fire('seeking');

    expect(node.last()).toMatchObject({ active: true, input: 60 });

    engine.dispose();
  });

  it('puts the element at its end when the stretcher runs out, so it ends', async () => {
    expect.hasAssertions();

    const { context, element, engine, node } = await playing({ leads: true });
    context.currentTime += SETTLE_S + 0.01;
    node.report(element.duration + 0.5);
    element.fire('timeupdate');

    expect(element.currentTime).toBe(element.duration);

    engine.dispose();
  });

  it('looks at the clock on its own while the element says nothing', async () => {
    expect.hasAssertions();

    jest.useFakeTimers();
    const { context, element, engine, node } = rig({ leads: true });
    element.paused = false;
    element.currentTime = 12;
    engine.set({ on: true, src: '/a' });

    for (let index = 0; index < 20; index++) {
      await Promise.resolve();
    }

    context.currentTime += SETTLE_S + 0.01;
    node.report(14);
    jest.advanceTimersByTime(TICK_MS);

    expect(element.currentTime).toBeCloseTo(14);

    engine.dispose();
  });
});

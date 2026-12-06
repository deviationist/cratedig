import { primeAudio } from './audioGraph';
import {
  hasNativeAudio,
  isNativeAudio,
  NativeAudio,
  nativeAudio,
  resetNativeAudio,
} from './nativeAudio';
import { applyTempo } from './tempoControl';

// the Mac app's player, as the page's player sees it: an <audio> that tells
// the app what it is asked, and hears back what happened

const settle = () =>
  new Promise((resolve) => {
    setTimeout(resolve, 0);
  });

const make = () => {
  const sent = [];
  const audio = new NativeAudio((message) => sent.push(message));
  const heard = [];

  for (const type of [
    'ended',
    'error',
    'loadedmetadata',
    'pause',
    'play',
    'playing',
    'seeked',
    'timeupdate',
    'waiting',
  ]) {
    audio.addEventListener(type, () => heard.push(type));
  }

  return { audio, heard, sent };
};

const loaded = () => {
  const made = make();
  made.audio.src = '/api/v0/player/1/audio?ticket=t';
  made.audio.load();
  made.sent.length = 0;

  return made;
};

describe('the Mac app player', () => {
  afterEach(() => {
    resetNativeAudio();
    delete window.webkit;
    delete window.cratedigNativeAudio;
  });

  it('is there only where the app offers it', () => {
    expect.hasAssertions();
    expect(hasNativeAudio()).toBe(false);
    expect(nativeAudio()).toBeNull();

    window.webkit = { messageHandlers: { cratedig: { postMessage() {} } } };
    expect(hasNativeAudio()).toBe(false);

    window.cratedigNativeAudio = true;
    expect(hasNativeAudio()).toBe(true);
    expect(isNativeAudio(nativeAudio())).toBe(true);
    expect(nativeAudio()).toBe(nativeAudio());
  });

  it('follows what the app declares, not its platform', () => {
    expect.hasAssertions();

    window.webkit = { messageHandlers: { cratedig: { postMessage() {} } } };
    window.cratedigShell = { offers: ['audio'], platform: 'mac' };
    expect(hasNativeAudio()).toBe(true);

    window.cratedigShell = { offers: ['showInFinder'], platform: 'mac' };
    expect(hasNativeAudio()).toBe(false);

    delete window.webkit;
    window.chrome = { webview: { postMessage() {} } };
    window.cratedigShell = { offers: ['showInFinder'], platform: 'windows' };
    expect(hasNativeAudio()).toBe(false);

    delete window.chrome;
    delete window.cratedigShell;
  });

  it('loads the address in full, and nothing for no source', () => {
    expect.hasAssertions();
    const { audio, sent } = make();
    audio.src = '/api/v0/player/1/audio?ticket=t';
    audio.load();

    expect(audio.getAttribute('src')).toBe('/api/v0/player/1/audio?ticket=t');
    expect(sent.at(-1)).toStrictEqual({
      action: 'audio',
      file: null,
      generation: 1,
      op: 'load',
      src: `${window.location.origin}/api/v0/player/1/audio?ticket=t`,
    });

    audio.removeAttribute('src');
    audio.load();

    expect(audio.getAttribute('src')).toBeNull();
    expect(sent.at(-1)).toMatchObject({ generation: 2, op: 'load', src: null });
  });

  it('names the download itself, for the app to read in place, and forgets it with the source', () => {
    expect.hasAssertions();
    const { audio, sent } = make();
    audio.file = '/downloads/Artist/01 Track.flac';
    audio.src = '/api/v0/player/1/audio?ticket=t&original=true';
    audio.load();

    expect(sent.at(-1)).toMatchObject({
      file: '/downloads/Artist/01 Track.flac',
      op: 'load',
    });

    audio.removeAttribute('src');
    audio.load();

    expect(sent.at(-1)).toMatchObject({ file: null, src: null });
  });

  it('plays and pauses at once, the events after the call', async () => {
    expect.hasAssertions();
    const { audio, heard, sent } = loaded();

    const started = audio.play();

    expect(audio.paused).toBe(false);
    expect(heard).toStrictEqual([]);
    await expect(started).resolves.toBeUndefined();
    expect(sent).toStrictEqual([
      { action: 'audio', generation: 1, op: 'play' },
    ]);

    await settle();
    audio.pause();
    await settle();

    expect(audio.paused).toBe(true);
    expect(heard).toStrictEqual(['play', 'pause']);
    expect(sent.at(-1)).toMatchObject({ op: 'pause' });
  });

  it('refuses to play with no source', async () => {
    expect.hasAssertions();
    const { audio } = make();

    await expect(audio.play()).rejects.toMatchObject({
      name: 'NotSupportedError',
    });
  });

  it('takes the position and length the app reports', async () => {
    expect.hasAssertions();
    const { audio, heard } = loaded();
    audio.receive({
      duration: 300,
      events: ['loadedmetadata'],
      generation: 1,
      time: 0,
    });
    audio.receive({ generation: 1, levels: [0.5, 0.25], time: 12.5 });
    await settle();

    expect(audio.duration).toBe(300);
    expect(audio.currentTime).toBe(12.5);
    expect(heard).toStrictEqual(['loadedmetadata', 'timeupdate']);
  });

  it('says the playhead moved four times a second, not on every report', async () => {
    expect.hasAssertions();
    const { audio, heard } = loaded();

    for (let step = 0; step < 10; step++) {
      audio.receive({ generation: 1, time: step / 30 });
    }

    await settle();

    expect(audio.currentTime).toBeCloseTo(9 / 30);
    expect(heard).toStrictEqual(['timeupdate']);
  });

  it('drops what the app says about an earlier load', async () => {
    expect.hasAssertions();
    const { audio, heard } = loaded();
    audio.load();
    audio.receive({ events: ['ended'], generation: 1, time: 99 });
    await settle();

    expect(audio.currentTime).toBe(0);
    expect(audio.ended).toBe(false);
    expect(heard).toStrictEqual([]);
  });

  it('holds the playhead where it was sent until the seek is done', () => {
    expect.hasAssertions();
    const { audio, sent } = loaded();
    audio.currentTime = 120;

    expect(sent.at(-1)).toMatchObject({ op: 'seek', value: 120 });

    // a report from before the seek
    audio.receive({ generation: 1, time: 3 });
    expect(audio.currentTime).toBe(120);

    audio.receive({ events: ['seeked'], generation: 1, time: 120.2 });
    expect(audio.currentTime).toBe(120.2);
  });

  it('ends paused, and plays from the top after', async () => {
    expect.hasAssertions();
    const { audio, heard, sent } = loaded();
    audio.play();
    audio.receive({
      events: ['timeupdate', 'pause', 'ended'],
      generation: 1,
      time: 300,
    });
    await settle();

    expect(audio.paused).toBe(true);
    expect(audio.ended).toBe(true);
    expect(heard).toStrictEqual(['play', 'timeupdate', 'pause', 'ended']);

    audio.play();

    expect(sent.slice(-2)).toStrictEqual([
      { action: 'audio', generation: 1, op: 'seek', value: 0 },
      { action: 'audio', generation: 1, op: 'play' },
    ]);
    expect(audio.ended).toBe(false);
  });

  it('says nothing of a pause the page asked for itself', async () => {
    expect.hasAssertions();
    const { audio, heard } = loaded();
    audio.play();
    audio.pause();
    audio.receive({ events: ['pause'], generation: 1, time: 4 });
    // the app started before it heard of the pause
    audio.receive({ events: ['playing'], generation: 1, time: 4 });
    await settle();

    expect(heard).toStrictEqual(['play', 'pause']);
    expect(audio.paused).toBe(true);
  });

  it('fails with a reason', async () => {
    expect.hasAssertions();
    const { audio, heard } = loaded();
    audio.play();
    audio.receive({
      error: 'unsupported',
      events: ['error'],
      generation: 1,
      time: 0,
    });
    await settle();

    expect(audio.error).toStrictEqual({ code: 4, message: 'unsupported' });
    expect(audio.paused).toBe(true);
    expect(heard).toStrictEqual(['play', 'error']);
  });

  it('sends the volume, and none while muted', () => {
    expect.hasAssertions();
    const { audio, sent } = loaded();
    audio.volume = 0.4;
    audio.muted = true;
    audio.muted = false;

    expect(sent).toStrictEqual([
      { action: 'audio', op: 'volume', value: 0.4 },
      { action: 'audio', op: 'volume', value: 0 },
      { action: 'audio', op: 'volume', value: 0.4 },
    ]);
  });

  it('sends the tempo once per change, with Master Tempo, and keeps it across loads', async () => {
    expect.hasAssertions();
    const { audio, sent } = loaded();
    const changed = jest.fn();
    audio.addEventListener('ratechange', changed);

    // as the player puts a tempo on an element: both rates, then the pitch
    applyTempo(audio, 1.04, true);
    applyTempo(audio, 1.04, false);
    await settle();

    expect(sent).toStrictEqual([
      { action: 'audio', op: 'rate', preservesPitch: true, value: 1.04 },
      { action: 'audio', op: 'rate', preservesPitch: false, value: 1.04 },
    ]);
    expect(audio.playbackRate).toBe(1.04);
    expect(audio.defaultPlaybackRate).toBe(1.04);
    expect(audio.preservesPitch).toBe(false);
    expect(changed).toHaveBeenCalledTimes(1);

    // a new source keeps it, as an element's default rate does: the app's
    // player holds it, so nothing is sent again
    audio.src = '/api/v0/player/2/audio?ticket=t';
    audio.load();

    expect(audio.playbackRate).toBe(1.04);
    expect(sent.filter((message) => message.op === 'rate')).toHaveLength(2);
  });

  it('refuses a rate the app cannot play, and keeps the one it had', () => {
    expect.hasAssertions();
    const { audio, sent } = loaded();

    // 0 above all, which would stop the track; and nothing past what the app
    // plays, 1/32 to 32
    for (const rate of [0, 1 / 64, 33]) {
      expect(() => {
        audio.playbackRate = rate;
      }).toThrow('The rate is not one it plays');
    }

    applyTempo(audio, Number.NaN, true);

    expect(audio.playbackRate).toBe(1);
    expect(sent).toStrictEqual([]);

    // WIDE's ends are taken
    applyTempo(audio, 1 / 16, true);
    applyTempo(audio, 2, true);

    expect(sent.map((message) => message.value)).toStrictEqual([1 / 16, 2]);
  });

  it('gives the meter its levels only while it plays', () => {
    expect.hasAssertions();
    const { audio } = loaded();
    audio.receive({ generation: 1, levels: [0.5, 0.4], time: 1 });

    expect(audio.meterLevels()).toBeNull();

    audio.play();
    audio.receive({ generation: 1, levels: [0.5, 0.4], time: 1 });

    expect(audio.meterLevels()).toStrictEqual([0.5, 0.4]);
  });

  it('plays what AVFoundation plays as it is, and the rest transcoded', () => {
    expect.hasAssertions();
    const { audio } = make();

    expect(audio.canPlayType('audio/flac')).toBe('probably');
    expect(audio.canPlayType('audio/mp4')).toBe('probably');
    expect(audio.canPlayType('audio/ogg; codecs=opus')).toBe('');
    expect(audio.canPlayType('audio/ogg')).toBe('');
  });

  it('builds no Web Audio graph for it', () => {
    expect.hasAssertions();
    const before = window.AudioContext;
    const made = jest.fn();
    window.AudioContext = made;
    primeAudio(make().audio);

    expect(made).not.toHaveBeenCalled();

    window.AudioContext = before;
  });
});

import * as api from '../../lib/player/api';
import { liveGraph } from '../../lib/player/audioGraph';
import { resetNativeAudio } from '../../lib/player/nativeAudio';
import {
  MASTER_TEMPO_KEY,
  settingOn,
  SETTINGS,
  TEMPO_KEY,
} from '../../lib/player/remember';
import { trackOf } from '../../lib/player/rows';
import { STRETCH_KEY, STRETCH_SETTING } from '../../lib/player/stretchSetting';
import { PlayerProvider, usePlayer } from './PlayerContext';
import { changeSetting } from './settings';
import { resetStretch } from './useStretch';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import SignalsmithStretch from 'signalsmith-stretch';

jest.mock('../../lib/player/api', () => ({
  ...jest.requireActual('../../lib/player/api'),
  getTags: jest.fn(),
  getTicket: jest.fn(),
}));

jest.mock('../../lib/player/audioGraph', () => ({
  ...jest.requireActual('../../lib/player/audioGraph'),
  liveGraph: jest.fn(),
}));

jest.mock('signalsmith-stretch', () => ({
  __esModule: true,
  default: jest.fn(),
}));

// the time-stretch setting as the player uses it: off, nothing of
// Signalsmith is made; on, a moved tempo plays through it while the element
// goes on keeping time, and no change of tempo pauses or reloads the track

class Param {
  constructor(value = 1) {
    this.value = value;
  }

  setTargetAtTime(value) {
    this.value = value;
  }
}

const gainNode = () => ({ connect: () => {}, gain: new Param() });

const fakeNode = () => ({
  addBuffers: jest.fn(() => Promise.resolve(0)),
  calls: [],
  connect: () => {},
  dropBuffers: () => Promise.resolve(),
  latency: () => Promise.resolve(0),
  schedule(change) {
    this.calls.push(change);
    return Promise.resolve();
  },
  setUpdateInterval: () => Promise.resolve(),
});

const row = {
  direction: 'Download',
  filename: '@@share\\Artist\\one.flac',
  id: '11111111-1111-1111-1111-111111111111',
  state: 'Completed, Succeeded',
  username: 'peer',
};

const flush = async () => {
  for (let index = 0; index < 10; index++) {
    await act(
      () =>
        new Promise((resolve) => {
          setTimeout(resolve, 0);
        }),
    );
  }
};

describe('the time-stretch setting', () => {
  it('is in the player settings as the Signalsmith player, on unless switched off', () => {
    expect.hasAssertions();

    localStorage.clear();

    expect(
      SETTINGS.find((setting) => setting.key === STRETCH_KEY),
    ).toMatchObject({ label: 'Signalsmith player', on: true });
    expect(settingOn(STRETCH_KEY)).toBe(true);

    changeSetting(STRETCH_KEY, false);

    expect(settingOn(STRETCH_KEY)).toBe(false);
  });

  it('is shown in a browser only: the Mac app plays every tempo itself', () => {
    expect(STRETCH_SETTING.shown()).toBe(true);

    window.webkit = { messageHandlers: { cratedig: { postMessage() {} } } };
    window.cratedigNativeAudio = true;

    try {
      expect(STRETCH_SETTING.shown()).toBe(false);
    } finally {
      delete window.webkit;
      delete window.cratedigNativeAudio;
    }
  });
});

// the Mac app plays the track and every tempo itself (NativeAudio.swift,
// AVAudioEngine): Signalsmith is never built there, the setting on or off, and
// the tempo goes to the app as a rate
describe('the player in the Mac app', () => {
  let container;
  let player;
  let postMessage;

  const moveTo = async (pct) => {
    await act(async () => {
      player.setTempo(pct);
    });
    await flush();
  };

  const Probe = () => {
    player = usePlayer();
    return null;
  };

  beforeEach(async () => {
    localStorage.clear();
    resetStretch();
    resetNativeAudio();
    localStorage.setItem(TEMPO_KEY, 'on');
    localStorage.setItem(MASTER_TEMPO_KEY, 'on');
    localStorage.setItem(STRETCH_KEY, 'on');
    postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    window.cratedigNativeAudio = true;
    api.getTags.mockResolvedValue({});
    api.getTicket.mockResolvedValue({ analysis: false, ticket: 't' });
    // a graph that is there, so only the app's own rule keeps Signalsmith out
    liveGraph.mockReturnValue({
      context: { createGain: gainNode, currentTime: 0 },
      taps: { bus: {}, element: { gain: new Param() } },
    });
    window.fetch = () => {};
    jest.spyOn(window, 'fetch');
    SignalsmithStretch.mockResolvedValue(fakeNode());

    container = document.createElement('div');
    document.body.append(container);

    await act(async () => {
      ReactDOM.render(
        <PlayerProvider>
          <Probe />
        </PlayerProvider>,
        container,
      );
    });

    await act(async () => {
      player.toggle(trackOf(row));
    });
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    resetStretch();
    resetNativeAudio();
    jest.restoreAllMocks();
    delete window.fetch;
    delete window.webkit;
    delete window.cratedigNativeAudio;
  });

  it('never builds Signalsmith, and sends the tempo to the app as a rate', async () => {
    expect.hasAssertions();

    await moveTo(4);
    await moveTo(-3);
    await moveTo(0);
    await moveTo(8);

    expect(SignalsmithStretch).not.toHaveBeenCalled();
    expect(window.fetch).not.toHaveBeenCalled();

    const sent = postMessage.mock.calls.map(([message]) => message);
    const rates = sent
      .filter((message) => message.op === 'rate')
      .map((message) => message.value);

    expect(rates.at(-1)).toBeCloseTo(1.08);
    // and the app's player is never silenced for it
    expect(sent).not.toContainEqual(
      expect.objectContaining({ op: 'volume', value: 0 }),
    );
  });
});

describe('the player with the time-stretch setting', () => {
  let container;
  let player;
  let node;
  let element;
  let plays;
  let loads;
  let pauses;

  const Probe = () => {
    player = usePlayer();
    return null;
  };

  const audio = () => container.querySelector('audio');

  const tempo = async (pct) => {
    await act(async () => {
      player.setTempo(pct);
    });
    // a browser says so when the rate changes; jsdom does not
    act(() => {
      audio().dispatchEvent(new Event('ratechange'));
    });
    await flush();
  };

  beforeEach(async () => {
    localStorage.clear();
    resetStretch();
    localStorage.setItem(TEMPO_KEY, 'on');
    localStorage.setItem(MASTER_TEMPO_KEY, 'on');
    // each test starts from the player's own and switches Signalsmith on
    // itself: the setting is on by default, so "on" would change nothing
    localStorage.setItem(STRETCH_KEY, 'off');
    api.getTags.mockResolvedValue({});
    api.getTicket.mockResolvedValue({ analysis: false, ticket: 't' });
    plays = jest
      .spyOn(window.HTMLMediaElement.prototype, 'play')
      .mockImplementation(async () => {});
    loads = jest
      .spyOn(window.HTMLMediaElement.prototype, 'load')
      .mockImplementation(() => {});
    pauses = jest
      .spyOn(window.HTMLMediaElement.prototype, 'pause')
      .mockImplementation(() => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'duration', 'get')
      .mockReturnValue(200);

    node = fakeNode();
    SignalsmithStretch.mockResolvedValue(node);
    element = { gain: new Param() };
    liveGraph.mockReturnValue({
      context: {
        createDynamicsCompressor: () => ({
          attack: new Param(),
          connect: () => {},
          knee: new Param(),
          ratio: new Param(),
          release: new Param(),
          threshold: new Param(),
        }),
        createGain: gainNode,
        currentTime: 0,
        decodeAudioData: async () => ({
          getChannelData: () => new Float32Array(4),
          length: 4,
          numberOfChannels: 2,
          sampleRate: 48_000,
        }),
      },
      taps: { bus: {}, element },
    });
    // jsdom has no fetch: a stand-in to spy on
    window.fetch = () => {};
    jest.spyOn(window, 'fetch').mockImplementation(async () => ({
      arrayBuffer: async () => new ArrayBuffer(8),
      ok: true,
    }));

    container = document.createElement('div');
    document.body.append(container);

    await act(async () => {
      ReactDOM.render(
        <PlayerProvider>
          <Probe />
        </PlayerProvider>,
        container,
      );
    });

    await act(async () => {
      player.toggle(trackOf(row));
    });
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    resetStretch();
    jest.restoreAllMocks();
    delete window.fetch;
  });

  it('makes nothing of Signalsmith while the setting is off', async () => {
    expect.hasAssertions();

    await tempo(4);

    expect(SignalsmithStretch).not.toHaveBeenCalled();
    expect(window.fetch).not.toHaveBeenCalled();
    expect(element.gain.value).toBe(1);
    expect(audio().playbackRate).toBeCloseTo(1.04);
  });

  it('plays a moved tempo through Signalsmith, and the element again at 0', async () => {
    expect.hasAssertions();

    act(() => changeSetting(STRETCH_KEY, true));
    await tempo(4);

    expect(SignalsmithStretch).toHaveBeenCalledTimes(1);
    expect(window.fetch).toHaveBeenCalledWith(
      audio().src,
      expect.objectContaining({ credentials: 'same-origin' }),
    );
    expect(element.gain.value).toBe(0);
    // the element still keeps time at the tempo
    expect(audio().playbackRate).toBeCloseTo(1.04);

    await tempo(0);

    expect(element.gain.value).toBe(1);
    expect(node.calls.at(-1)).toMatchObject({ active: false });
  });

  it('switches back to the player’s own when the setting goes off', async () => {
    expect.hasAssertions();

    act(() => changeSetting(STRETCH_KEY, true));
    await tempo(-3);

    expect(element.gain.value).toBe(0);

    act(() => changeSetting(STRETCH_KEY, false));
    await flush();

    expect(element.gain.value).toBe(1);
  });

  it('never pauses or reloads the track on a change of tempo', async () => {
    expect.hasAssertions();

    act(() => changeSetting(STRETCH_KEY, true));
    const played = plays.mock.calls.length;
    const loaded = loads.mock.calls.length;

    for (const pct of [2, -2, 5, -5, 0, 3, -1]) {
      await tempo(pct);
    }

    expect(plays.mock.calls).toHaveLength(played);
    expect(loads.mock.calls).toHaveLength(loaded);
    expect(pauses).not.toHaveBeenCalled();
    // and the track went over once, however often the tempo moved
    expect(window.fetch).toHaveBeenCalledTimes(1);
    expect(node.calls.some((call) => call.rate === 0.99)).toBe(true);
  });
});

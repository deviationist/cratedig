import * as api from '../../lib/player/api';
import { STRIP_H } from '../../lib/player/mixerMeter';
import { resetNativeAudio } from '../../lib/player/nativeAudio';
import {
  MIXER_METER_KEY,
  settingOn,
  SETTINGS,
  TEMPO_KEY,
} from '../../lib/player/remember';
import { trackOf } from '../../lib/player/rows';
import { MIXER_SIZE } from './MixerMeter';
import PlayerBar from './PlayerBar';
import { PlayerProvider, usePlayer } from './PlayerContext';
import { PlayList, resetPlayLists, usePlayList } from './PlayList';
import { changeSetting } from './settings';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

jest.mock('../../lib/player/api', () => ({
  ...jest.requireActual('../../lib/player/api'),
  getAnalysis: jest.fn(),
  getPeaks: jest.fn(),
  getTags: jest.fn(),
  getTicket: jest.fn(),
}));

// the meter's look: a club mixer's LED columns by default, standing up in the
// wide bar and lying across the drawer on a phone; the ladder one switch away

const row = {
  direction: 'Download',
  filename: '@@share\\Artist\\One.flac',
  id: '00000000-0000-4000-8000-000000000001',
  localFilename: '/downloads/Artist/One.flac',
  state: 'Completed, Succeeded',
  username: 'peer',
};

let container;
let player;
let list;

const Probe = () => {
  player = usePlayer();
  list = usePlayList();
  return null;
};

// a phone or not, as the player's media query asks
const screenIs = (phone) => {
  window.matchMedia = (query) => ({
    addEventListener() {},
    matches: phone,
    media: query,
    removeEventListener() {},
  });
};

const open = async ({ phone = false } = {}) => {
  screenIs(phone);
  await act(async () => {
    ReactDOM.render(
      <PlayerProvider>
        <PlayList rows={[row]}>
          <Probe />
          <PlayerBar />
        </PlayList>
      </PlayerProvider>,
      container,
    );
  });
  await act(async () => {
    player.toggle(trackOf(row), { list });
  });
};

const region = () =>
  container.querySelector('.player-full') ?? container.querySelector('.player');
const ladder = () => container.querySelector('canvas.player-meter');
const mixer = () => container.querySelector('canvas.player-mixer');

describe('the mixer-style meter', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    resetPlayLists();
    resetNativeAudio();
    api.getTags.mockResolvedValue({});
    api.getTicket.mockResolvedValue({ analysis: false, ticket: 't' });
    api.getPeaks.mockResolvedValue({ duration: 300, peaks: [0.5] });
    api.getAnalysis.mockResolvedValue({ state: 'none' });
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'load')
      .mockImplementation(() => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'play')
      .mockImplementation(async () => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'pause')
      .mockImplementation(() => {});
    // a canvas this DOM has not got: nothing is drawn, the element is still there
    jest
      .spyOn(window.HTMLCanvasElement.prototype, 'getContext')
      .mockImplementation(() => null);
    window.ResizeObserver = class {
      disconnect() {}

      observe() {}
    };

    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    jest.restoreAllMocks();
    resetNativeAudio();
    delete window.ResizeObserver;
    delete window.matchMedia;
  });

  it('is the default look, its setting right under the meter it restyles', () => {
    expect(settingOn(MIXER_METER_KEY)).toBe(true);
    const keys = SETTINGS.map((setting) => setting.key);
    expect(keys.indexOf(MIXER_METER_KEY)).toBe(
      keys.indexOf('slskd-player-meter') + 1,
    );
    // the label describes the look; it names no brand
    const { label } = SETTINGS.find(
      (setting) => setting.key === MIXER_METER_KEY,
    );
    expect(label).not.toMatch(/pioneer|djm|xdj/iu);
  });

  it('stands up in the wide bar, inside the bar’s height', async () => {
    expect.hasAssertions();
    await open();

    expect(region().classList.contains('player-wide')).toBe(true);
    expect(mixer().dataset.shape).toBe('bar');
    expect(mixer().style.width).toBe(`${MIXER_SIZE.bar.w}px`);
    expect(mixer().style.height).toBe(`${MIXER_SIZE.bar.h}px`);
    expect(ladder()).toBeNull();
    expect(mixer().title).toMatch(/MASTER: the left and right/u);
  });

  it('gives way to the ladder when switched off, and comes back when on', async () => {
    expect.hasAssertions();
    await open();

    await act(async () => changeSetting(MIXER_METER_KEY, false));
    expect(mixer()).toBeNull();
    expect([ladder().width, ladder().height]).toEqual([34, 56]);
    expect(localStorage.getItem(MIXER_METER_KEY)).toBe('off');

    await act(async () => changeSetting(MIXER_METER_KEY, true));
    expect(mixer()).not.toBeNull();
    expect(ladder()).toBeNull();
  });

  it('draws neither look with the output meter off', async () => {
    expect.hasAssertions();
    localStorage.setItem('slskd-player-meter', 'off');
    await open();

    expect(mixer()).toBeNull();
    expect(ladder()).toBeNull();
  });

  it('lies across the drawer on a phone, on a row of its own under the clock', async () => {
    expect.hasAssertions();
    await open({ phone: true });

    // the mini bar has no meter either way
    expect(mixer()).toBeNull();
    expect(ladder()).toBeNull();

    await act(async () => {
      container.querySelector('button[aria-label="Open the player"]').click();
    });

    expect(region().classList.contains('player-full')).toBe(true);
    expect(region().classList.contains('player-has-deck')).toBe(true);
    expect(mixer().dataset.shape).toBe('strip');
    // its width is the row's (Player.css), its height its own
    expect(mixer().style.width).toBe('');
    expect(mixer().style.height).toBe(`${STRIP_H}px`);
    expect(mixer().parentElement.classList.contains('player-deck')).toBe(true);
    // the ladder's corner beside the transport is left empty
    expect(ladder()).toBeNull();
    expect(container.querySelector('.player-meter-space')).not.toBeNull();
  });

  it('keeps the tempo control on its own row in the drawer', async () => {
    expect.hasAssertions();
    localStorage.setItem(TEMPO_KEY, 'on');
    await open({ phone: true });
    await act(async () => {
      container.querySelector('button[aria-label="Open the player"]').click();
    });

    expect(region().classList.contains('player-has-deck')).toBe(true);
    expect(region().classList.contains('player-has-tempo')).toBe(true);
    expect(container.querySelectorAll('.player-tempo')).toHaveLength(1);
  });
});

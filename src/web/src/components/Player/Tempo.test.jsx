import * as api from '../../lib/player/api';
import {
  LAST_KEY,
  MASTER_TEMPO_KEY,
  TEMPO_KEY,
} from '../../lib/player/remember';
import { trackOf } from '../../lib/player/rows';
import PlayerBar from './PlayerBar';
import { PlayerProvider, usePlayer } from './PlayerContext';
import { PlayList, resetPlayLists, usePlayList } from './PlayList';
import { changeSetting } from './settings';
import { readFileSync } from 'node:fs';
import path from 'node:path';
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

// the tempo control on the player bar, asserted on the <audio> element: a
// readout that says +4.00% over an element at rate 1 is the bug this is for

const uuid = (n) => `00000000-0000-4000-8000-00000000000${n}`;

const row = (n, name) => ({
  direction: 'Download',
  filename: `@@share\\Artist\\${name}.flac`,
  id: uuid(n),
  state: 'Completed, Succeeded',
  username: 'peer',
});

const rows = [row(1, 'One'), row(2, 'Two'), row(3, 'NoBpm')];

// a measured tempo for the first two, none for the third
const analysisOf = (id) => ({
  findings: [],
  lanes: [],
  provider: { name: 'cratedig', version: 'cratedig-v1+t1' },
  summary: '',
  tempo:
    id === uuid(1)
      ? { bpm: 128, constant: true, segments: [{ bpm: 128, from: 0, to: 30 }] }
      : id === uuid(2)
        ? {
            bpm: 120,
            constant: true,
            segments: [{ bpm: 120, from: 0, to: 30 }],
          }
        : undefined,
  verdict: { headline: 'Clean', level: 'ok' },
});

let container;
let player;
let list;

const Probe = () => {
  player = usePlayer();
  list = usePlayList();
  return null;
};

const audio = () => container.querySelector('audio');
const button = () => container.querySelector('.player-tempo-button');
const fader = () => container.querySelector('.player-tempo-fader');
const panel = () => container.querySelector('.player-tempo-panel');
const byText = (text) =>
  [...container.querySelectorAll('button')].find(
    (element) => element.textContent === text,
  );

const render = async () => {
  await act(async () => {
    ReactDOM.render(
      <PlayerProvider>
        <PlayList rows={rows}>
          <Probe />
          <PlayerBar />
        </PlayList>
      </PlayerProvider>,
      container,
    );
  });
};

const play = async (index) => {
  await act(async () => {
    player.toggle(trackOf(rows[index]), { list });
  });
};

const openPanel = async () => {
  await act(async () => {
    button().click();
  });
};

// a range moved as a hand moves it: React hears the input event, not a
// value set from a script
const move = async (value) => {
  await act(async () => {
    Object.getOwnPropertyDescriptor(
      window.HTMLInputElement.prototype,
      'value',
    ).set.call(fader(), String(value));
    fader().dispatchEvent(new Event('input', { bubbles: true }));
  });
};

const press = async (key, target = document.body) => {
  await act(async () => {
    target.dispatchEvent(
      new KeyboardEvent('keydown', { bubbles: true, cancelable: true, key }),
    );
  });
};

describe('the tempo control on the bar', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    resetPlayLists();
    // the meter draws on a canvas, which this DOM has not got
    localStorage.setItem('slskd-player-meter', 'off');
    api.getTags.mockResolvedValue({});
    api.getTicket.mockResolvedValue({ analysis: true, ticket: 't' });
    api.getPeaks.mockResolvedValue({ duration: 300, peaks: [0.5] });
    api.getAnalysis.mockImplementation(async (id) => ({
      analysis: analysisOf(id),
      state: 'ready',
    }));
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'load')
      .mockImplementation(() => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'play')
      .mockImplementation(async () => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'pause')
      .mockImplementation(() => {});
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
    delete window.ResizeObserver;
    delete window.webkit;
  });

  describe('behind its setting', () => {
    it('is off by default: no control, and the track plays at its own speed', async () => {
      expect.hasAssertions();
      await render();
      await play(0);

      expect(container.querySelector('[aria-label="Player"]')).not.toBeNull();
      expect(button()).toBeNull();
      expect(audio().playbackRate).toBe(1);
    });

    it('turned off, a tempo left on is not played', async () => {
      expect.hasAssertions();
      localStorage.setItem(TEMPO_KEY, 'on');
      await render();
      await play(0);
      await openPanel();
      await move(4);

      expect(audio().playbackRate).toBeCloseTo(1.04);

      await act(async () => changeSetting(TEMPO_KEY, false));

      expect(button()).toBeNull();
      expect(audio().playbackRate).toBe(1);
      expect(audio().defaultPlaybackRate).toBe(1);
      expect(audio().preservesPitch).toBe(true);
    });
  });

  describe('the fader', () => {
    beforeEach(() => localStorage.setItem(TEMPO_KEY, 'on'));

    it('sets the rate and the default rate, so a new source keeps it', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      await move(4);

      expect(audio().playbackRate).toBeCloseTo(1.04);
      expect(audio().defaultPlaybackRate).toBeCloseTo(1.04);
      expect(fader().getAttribute('aria-valuetext')).toBe('+4.00%');
    });

    it('starts at 0 on each new track, and on one heard before', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      await move(4);
      await play(1);

      expect(player.current.id).toBe(uuid(2));
      expect(audio().playbackRate).toBe(1);
      expect(audio().defaultPlaybackRate).toBe(1);
      expect(button().textContent).toContain('0.00%');

      await play(0);

      expect(audio().playbackRate).toBe(1);
    });

    it('keeps its tempo through a pause and a seek of the same track', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      await move(-3);
      await play(0);
      await act(async () => player.seek(42));

      expect(audio().playbackRate).toBeCloseTo(0.97);
    });

    it('is remembered with the track, for a reload', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      await move(2.5);

      expect(JSON.parse(sessionStorage.getItem(LAST_KEY))).toMatchObject({
        id: uuid(1),
        tempo: 2.5,
      });
    });

    it('goes to ±16, and narrowing to ±8 brings it inside', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();

      expect(fader().max).toBe('8');

      await act(async () => byText('±16%').click());
      await move(12);

      expect(audio().playbackRate).toBeCloseTo(1.12);

      await act(async () => byText('±8%').click());

      expect(audio().playbackRate).toBeCloseTo(1.08);
      expect(fader().max).toBe('8');
    });

    it('resets to the track as recorded', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      await move(-2);
      await act(async () => byText('Reset').click());

      expect(audio().playbackRate).toBe(1);
      expect(byText('Reset').disabled).toBe(true);
    });
  });

  describe('Master Tempo', () => {
    beforeEach(() => localStorage.setItem(TEMPO_KEY, 'on'));

    it('keeps the key by default, and off lets the pitch follow the tempo', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();

      const master = byText('Master Tempo');

      expect(audio().preservesPitch).toBe(true);
      expect(master.getAttribute('aria-pressed')).toBe('true');

      await act(async () => master.click());

      expect(audio().preservesPitch).toBe(false);
      expect(master.getAttribute('aria-pressed')).toBe('false');
      expect(localStorage.getItem(MASTER_TEMPO_KEY)).toBe('off');
    });
  });

  describe('the readout', () => {
    beforeEach(() => localStorage.setItem(TEMPO_KEY, 'on'));

    it('says the change with its sign, and the BPM it plays at', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();

      expect(panel().textContent).toContain('128.00 BPM');

      await move(4);

      expect(button().textContent).toBe('+4.00%133.12 BPM');
      expect(button().classList).toContain('player-tempo-up');
      expect(panel().textContent).toContain('128.00 → 133.12 BPM');

      await move(-2);

      expect(button().textContent).toBe('−2.00%125.44 BPM');
      expect(button().classList).toContain('player-tempo-down');
    });

    it('says only the change for a track with no measured tempo', async () => {
      expect.hasAssertions();
      await render();
      await play(2);
      await openPanel();
      await move(1);

      expect(button().textContent).toBe('+1.00%');
      expect(panel().textContent).not.toContain('BPM');
    });

    it('colours faster and slower with the theme’s own colours', () => {
      expect.hasAssertions();
      const css = readFileSync(path.join(__dirname, 'Player.css'), 'utf8');

      expect(css).toMatch(
        /\.player-tempo-change\.player-tempo-up,[^{]*\{\s*color: var\(--player-ok\)/u,
      );
      expect(css).toMatch(
        /\.player-tempo-change\.player-tempo-down,[^{]*\{\s*color: var\(--player-bad\)/u,
      );
    });
  });

  describe('Escape, innermost first', () => {
    beforeEach(() => localStorage.setItem(TEMPO_KEY, 'on'));

    it('closes the panel, then the player', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();

      expect(panel()).not.toBeNull();

      await press('Escape');

      expect(panel()).toBeNull();
      expect(player.current).not.toBeNull();

      await press('Escape');

      expect(player.current).toBeNull();
    });

    it('on its button, closes the panel and leaves the focus there', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      button().focus();
      await press('Escape', button());

      expect(panel()).toBeNull();
      expect(document.activeElement).toBe(button());
      expect(player.current).not.toBeNull();
    });

    it('in the fader, closes the panel and gives the focus back to its button', async () => {
      expect.hasAssertions();
      await render();
      await play(0);
      await openPanel();
      fader().focus();
      await press('Escape', fader());

      expect(panel()).toBeNull();
      expect(document.activeElement).toBe(button());
      expect(player.current).not.toBeNull();
    });
  });

  describe('what the system is told', () => {
    beforeEach(() => localStorage.setItem(TEMPO_KEY, 'on'));

    it('gives the lock screen the rate it plays at', async () => {
      expect.hasAssertions();
      const setPositionState = jest.fn();
      Object.defineProperty(window.navigator, 'mediaSession', {
        configurable: true,
        value: { setActionHandler() {}, setPositionState },
      });

      try {
        await render();
        await play(0);
        Object.defineProperty(audio(), 'duration', {
          configurable: true,
          value: 300,
        });
        await openPanel();
        await move(4);

        expect(setPositionState).toHaveBeenLastCalledWith({
          duration: 300,
          playbackRate: 1.04,
          position: 0,
        });
      } finally {
        delete window.navigator.mediaSession;
      }
    });

    it('gives the Mac app’s Now Playing the rate it plays at', async () => {
      expect.hasAssertions();
      const postMessage = jest.fn();
      window.webkit = { messageHandlers: { cratedig: { postMessage } } };
      await render();
      await play(0);
      await openPanel();
      await move(-4);

      const reports = postMessage.mock.calls
        .map(([message]) => message)
        .filter((message) => message.action === 'nowPlaying');

      expect(reports.at(-1).state.rate).toBeCloseTo(0.96);
    });
  });

  describe('a finger’s size', () => {
    const css = readFileSync(path.join(__dirname, 'Player.css'), 'utf8');
    const rule = (selector) => {
      const start = css.indexOf(`${selector} {`);

      return css.slice(start, css.indexOf('}', start));
    };

    it('for the close of every sheet the player opens', () => {
      expect.hasAssertions();
      const sheets = css.slice(
        css.indexOf('.ui.modal.player-settings > .close,'),
        css.indexOf('}', css.indexOf('.ui.modal.player-settings > .close,')),
      );

      for (const sheet of [
        'player-settings',
        'player-findings',
        'player-lightbox',
      ]) {
        expect(sheets).toContain(`.ui.modal.${sheet} > .close`);
      }

      expect(sheets).toContain('width: 44px;');
      expect(sheets).toContain('height: 44px;');
    });

    it('for the tempo panel’s close and its fader', () => {
      expect.hasAssertions();
      expect(rule('.player-tempo-panel .player-tempo-close')).toContain(
        'height: 44px;',
      );
      expect(rule('.player-tempo-fader')).toContain('height: 44px;');
      expect(rule('.player-tempo-fader')).toContain('touch-action: none;');
    });
  });
});

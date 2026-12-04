import * as api from '../../lib/player/api';
import { resetNativeAudio } from '../../lib/player/nativeAudio';
import {
  LAST_KEY,
  MASTER_TEMPO_KEY,
  MATCH_BPM_KEY,
  MATCH_KEY,
  TEMPO_KEY,
  TEMPO_RANGE_KEY,
} from '../../lib/player/remember';
import { trackOf } from '../../lib/player/rows';
import { forgetAnalysis } from './analysis';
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

// the tempo control on the player bar, laid out and moved as a Pioneer deck's,
// asserted on the <audio> element (or the Mac app's stand-in): a readout that
// says +4.00% over an element at rate 1 is the bug this is for

const uuid = (n) => `00000000-0000-4000-8000-00000000000${n}`;

const row = (n, name) => ({
  direction: 'Download',
  filename: `@@share\\Artist\\${name}.flac`,
  id: uuid(n),
  localFilename: `/downloads/Artist/${name}.flac`,
  state: 'Completed, Succeeded',
  username: 'peer',
});

const rows = [row(1, 'One'), row(2, 'Two'), row(3, 'NoBpm'), row(4, 'Far')];

// a measured tempo for each but the third
const TEMPOS = { [uuid(1)]: 128, [uuid(2)]: 120, [uuid(4)]: 174 };

const analysisOf = (id) => ({
  findings: [],
  lanes: [],
  provider: { name: 'cratedig', version: 'cratedig-v1+t1' },
  summary: '',
  tempo: TEMPOS[id]
    ? {
        bpm: TEMPOS[id],
        constant: true,
        segments: [{ bpm: TEMPOS[id], from: 0, to: 30 }],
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
const field = () => container.querySelector('.player-tempo-field');
const byText = (text) =>
  [...container.querySelectorAll('button')].find(
    (element) => element.textContent === text,
  );
const byLabel = (label) =>
  container.querySelector(`button[aria-label="${label}"]`);

// the readout's parts, by what they are rather than where they sit
const readout = () => ({
  bpm: button().querySelector('.player-tempo-bpm').textContent,
  change: button().querySelector('.player-tempo-change').textContent,
  way: ['up', 'down', 'zero'].find((way) =>
    button().classList.contains(`player-tempo-${way}`),
  ),
});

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

// an input changed as a hand changes it: React hears the input event, not a
// value set from a script
const setValue = async (element, value) => {
  await act(async () => {
    Object.getOwnPropertyDescriptor(
      window.HTMLInputElement.prototype,
      'value',
    ).set.call(element, String(value));
    element.dispatchEvent(new Event('input', { bubbles: true }));
  });
};

const move = (value) => setValue(fader(), value);

const press = async (key, target = document.body) => {
  await act(async () => {
    target.dispatchEvent(
      new KeyboardEvent('keydown', { bubbles: true, cancelable: true, key }),
    );
  });
};

const click = async (element) => {
  await act(async () => {
    element.click();
  });
};

// a BPM typed into the field and entered
const type = async (text) => {
  await act(async () => {
    field().focus();
  });
  await setValue(field(), text);
  await press('Enter', field());
};

// on, playing `index`, the panel open
const playing = async (index = 0) => {
  localStorage.setItem(TEMPO_KEY, 'on');
  await render();
  await play(index);
  await openPanel();
};

// the element as a browser's: paused follows play() and pause(), each with its
// event, and it is playing to begin with
const realistic = async () => {
  const element = audio();
  let paused = false;
  Object.defineProperty(element, 'paused', {
    configurable: true,
    get: () => paused,
  });
  window.HTMLMediaElement.prototype.play.mockImplementation(async () => {
    paused = false;
    element.dispatchEvent(new Event('play'));
  });
  window.HTMLMediaElement.prototype.pause.mockImplementation(() => {
    paused = true;
    element.dispatchEvent(new Event('pause'));
  });
  await act(async () => {
    element.dispatchEvent(new Event('play'));
    element.dispatchEvent(new Event('playing'));
  });
  window.HTMLMediaElement.prototype.play.mockClear();
  window.HTMLMediaElement.prototype.pause.mockClear();
  return () => paused;
};

// Match on, then the BPM typed into the one field, which with Match on is the
// BPM every track is matched to
const matchTo = async (bpm) => {
  await click(byLabel('Match'));
  await type(bpm);
};

// every control in the panel, as a hand uses it
const everything = async () => {
  for (let step = 0; step < 40; step++) {
    await move(-4 + step * 0.2);
  }

  for (const kind of [
    'pointerdown',
    'mousedown',
    'pointerup',
    'mouseup',
    'click',
  ]) {
    await act(async () => {
      fader().dispatchEvent(
        new MouseEvent(kind, { bubbles: true, cancelable: true }),
      );
    });
  }

  await press('ArrowRight', fader());
  await press(' ', fader());
  await click(byLabel('Faster'));
  await click(byLabel('Slower'));
  await click(byLabel('Master Tempo'));
  await click(byLabel('Master Tempo'));
  await click(byText('WIDE'));
  // the slowest that plays: −100% itself stops the track, as a CDJ's does,
  // which is tested on its own
  await move(-99.5);
  await move(100);
  await click(byText('±6%'));
  await type('126');
  await click(byLabel('Match'));
  await type('124');
  await click(byText('Reset'));
};

describe('the tempo control on the bar', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    resetPlayLists();
    resetNativeAudio();

    for (const each of rows) {
      forgetAnalysis(each.id);
    }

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
    resetNativeAudio();
    delete window.ResizeObserver;
    delete window.webkit;
    delete window.cratedigNativeAudio;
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
      await playing();
      await move(4);

      expect(audio().playbackRate).toBeCloseTo(1.04);

      await act(async () => changeSetting(TEMPO_KEY, false));

      expect(button()).toBeNull();
      expect(audio().playbackRate).toBe(1);
      expect(audio().defaultPlaybackRate).toBe(1);
      expect(audio().preservesPitch).toBe(true);
    });
  });

  describe('the readout on the bar', () => {
    it('at 0: the BPM it plays at to one decimal, the change dim, the range and MT under them', async () => {
      expect.hasAssertions();
      await playing();

      expect(readout()).toEqual({ bpm: '128.0', change: '0.00%', way: 'zero' });
      expect(
        [...button().querySelectorAll('.player-tempo-label')].map(
          (label) => label.textContent,
        ),
      ).toEqual(['BPM', '±10% MT']);
      // the change is raised beside the BPM, as on a deck's display
      expect(button().querySelector('sup.player-tempo-change')).not.toBeNull();
    });

    it('faster is green, slower is red', async () => {
      expect.hasAssertions();
      await playing();
      await move(2.5);

      expect(readout()).toEqual({ bpm: '131.2', change: '+2.50%', way: 'up' });

      await move(-3);

      expect(readout()).toEqual({
        bpm: '124.2',
        change: '−3.00%',
        way: 'down',
      });
    });

    it('shows dashes for a track with no measured BPM, and the change', async () => {
      expect.hasAssertions();
      await playing(2);
      await move(1);

      expect(audio().playbackRate).toBeCloseTo(1.01);
      expect(readout()).toEqual({ bpm: '--.-', change: '+1.00%', way: 'up' });
      // nothing to type a BPM against: the field is off, and says why
      expect(field().disabled).toBe(true);
      expect(field().value).toBe('');
      expect(field().title).toBe('This track has no measured BPM');
      expect(panel().querySelector('.player-tempo-from')).toBeNull();
    });

    it('works from the file’s own BPM tag where nothing was measured, and says so', async () => {
      expect.hasAssertions();
      rows[2].bpmTag = 124;

      try {
        await playing(2);
        await move(1);

        expect(readout()).toEqual({
          bpm: '125.2',
          change: '+1.00%',
          way: 'up',
        });
        expect(panel().querySelector('.player-tempo-from').textContent).toBe(
          'from 124, the file’s tag',
        );
        expect(field().disabled).toBe(false);
      } finally {
        delete rows[2].bpmTag;
      }
    });

    it('prefers the measured BPM to the file’s tag, as the measured one is exact', async () => {
      expect.hasAssertions();
      rows[0].bpmTag = 130;

      try {
        await playing(0);

        expect(panel().querySelector('.player-tempo-from').textContent).toBe(
          'from 128.00',
        );
      } finally {
        delete rows[0].bpmTag;
      }
    });

    it('holds the range and MT as wide as the longest of them, whatever the font is measured with', async () => {
      expect.hasAssertions();
      await playing();
      const label = button().querySelectorAll('.player-tempo-label')[1];

      expect(label.classList.contains('player-tempo-range-label')).toBe(true);
      // seven characters ("WIDE MT", "±10% MT") of a monospace face's 0.6em,
      // each with the label's 0.06em spacing; no wider, or the right padding
      // grows past the left
      const css = readFileSync(path.join(__dirname, 'Player.css'), 'utf8');
      const rule = css.slice(css.indexOf('.player-tempo-range-label {'));
      const em = Number(
        /min-width: ([\d.]+)em/u.exec(rule.slice(0, rule.indexOf('}')))[1],
      );

      expect(em).toBeGreaterThanOrEqual(7 * 0.66);
      expect(em).toBeLessThan(7 * 0.66 + 0.1);
    });

    it('colours the change with the theme’s own green and red', () => {
      expect.hasAssertions();
      const css = readFileSync(path.join(__dirname, 'Player.css'), 'utf8');

      expect(css).toMatch(
        /\.player-tempo-button\.player-tempo-up \.player-tempo-change,[^{]*\{\s*color: var\(--player-ok\)/u,
      );
      expect(css).toMatch(
        /\.player-tempo-button\.player-tempo-down \.player-tempo-change,[^{]*\{\s*color: var\(--player-bad\)/u,
      );
    });
  });

  describe('the panel', () => {
    beforeEach(() => localStorage.setItem(TEMPO_KEY, 'on'));

    it('is laid out as the deck’s: the BPM largest, then the change and where it is from, the fader, the range, MT, Match, Reset', async () => {
      expect.hasAssertions();
      await playing();

      const parts = [...panel().children].map((part) =>
        part.className.replace('player-icon-button ', ''),
      );

      expect(parts).toEqual([
        'player-tempo-close',
        'player-tempo-head',
        'player-tempo-sub',
        'player-tempo-row',
        'player-tempo-scale',
        'player-tempo-ranges',
        'player-tempo-buttons',
      ]);
      expect(field().value).toBe('128.00');
      expect(panel().querySelector('.player-tempo-head').textContent).toBe(
        'BPM',
      );
      expect(panel().querySelector('.player-tempo-sub').textContent).toBe(
        '0.00%from 128.00',
      );
      expect(
        [...panel().querySelector('.player-tempo-row').children].map((part) =>
          part.getAttribute('aria-label'),
        ),
      ).toEqual(['Slower', 'Tempo fader', 'Faster']);
      expect(panel().querySelector('.player-tempo-scale').textContent).toBe(
        '−100+10',
      );
      expect(
        [...panel().querySelectorAll('.player-tempo-buttons > button')].map(
          (each) => each.textContent,
        ),
      ).toEqual(['MT', 'Match', 'Reset']);
      // at 0 there is nothing to reset
      expect(byText('Reset').disabled).toBe(true);
      // no sentences: the words are in tooltips
      expect(panel().querySelector('.player-tempo-why')).toBeNull();
    });

    it('follows the fader: the BPM it plays at, the change, the BPM it is from', async () => {
      expect.hasAssertions();
      await playing();
      await move(-2);

      expect(field().value).toBe('125.44');
      expect(panel().querySelector('.player-tempo-sub').textContent).toBe(
        '−2.00%from 128.00',
      );
    });

    it('has its close in the top right corner, first', async () => {
      expect.hasAssertions();
      await playing();

      expect(panel().firstElementChild).toBe(byLabel('Close tempo'));

      await click(byLabel('Close tempo'));

      expect(panel()).toBeNull();
      expect(player.current).not.toBeNull();
    });
  });

  describe('the fader', () => {
    it('sets the rate and the default rate, so a new source keeps it', async () => {
      expect.hasAssertions();
      await playing();
      await move(4);

      expect(audio().playbackRate).toBeCloseTo(1.04);
      expect(audio().defaultPlaybackRate).toBeCloseTo(1.04);
      expect(fader().getAttribute('aria-valuetext')).toBe('+4.00%');
    });

    it('starts at 0 on each new track, and on one heard before', async () => {
      expect.hasAssertions();
      await playing();
      await move(4);
      await play(1);

      expect(player.current.id).toBe(uuid(2));
      expect(audio().playbackRate).toBe(1);
      expect(audio().defaultPlaybackRate).toBe(1);
      expect(readout()).toEqual({ bpm: '120.0', change: '0.00%', way: 'zero' });

      await play(0);

      expect(audio().playbackRate).toBe(1);
    });

    it('keeps its tempo through a pause and a seek of the same track', async () => {
      expect.hasAssertions();
      await playing();
      await move(-3);
      await play(0);
      await act(async () => player.seek(42));

      expect(audio().playbackRate).toBeCloseTo(0.97);
    });

    it('is remembered with the track, for a reload', async () => {
      expect.hasAssertions();
      await playing();
      await move(2.5);

      expect(JSON.parse(sessionStorage.getItem(LAST_KEY))).toMatchObject({
        file: '/downloads/Artist/One.flac',
        id: uuid(1),
        tempo: 2.5,
      });
    });

    it('− and + move it one step of the range, as a CDJ’s tempo buttons do', async () => {
      expect.hasAssertions();
      await playing();
      await click(byLabel('Faster'));
      await click(byLabel('Faster'));

      // 2 × 0.05 at ±10
      expect(audio().playbackRate).toBeCloseTo(1.001, 6);

      await click(container.querySelector('[role="radio"]'));
      await click(byLabel('Slower'));

      // − 0.02 at ±6
      expect(audio().playbackRate).toBeCloseTo(1.000_8, 6);
      expect(fader().step).toBe('0.02');
    });

    it('− and + held keep stepping until let go, as a CDJ’s do', async () => {
      expect.hasAssertions();
      await playing();
      jest.useFakeTimers();

      try {
        const faster = byLabel('Faster');
        const touch = (kind, detail = 0) =>
          act(() => {
            faster.dispatchEvent(
              new MouseEvent(kind, { bubbles: true, button: 0, detail }),
            );
          });

        // one step at the press, then one per 80 ms once held past 400 ms
        touch('pointerdown');
        act(() => {
          jest.advanceTimersByTime(650);
        });
        touch('pointerup');
        // the click that ends the press is not a step of its own
        touch('click', 1);

        // 4 × 0.05 at ±10
        expect(audio().playbackRate).toBeCloseTo(1.002, 6);

        act(() => {
          jest.advanceTimersByTime(1_000);
        });

        expect(audio().playbackRate).toBeCloseTo(1.002, 6);
      } finally {
        jest.useRealTimers();
      }
    });

    it('− and + stop at the range’s ends', async () => {
      expect.hasAssertions();
      await playing();
      await move(10);

      expect(byLabel('Faster').disabled).toBe(true);

      await move(-10);

      expect(byLabel('Slower').disabled).toBe(true);
    });

    it('Reset puts the track back as recorded', async () => {
      expect.hasAssertions();
      await playing();
      await move(-2);

      expect(byText('Reset').disabled).toBe(false);

      await click(byText('Reset'));

      expect(audio().playbackRate).toBe(1);
      expect(byText('Reset').disabled).toBe(true);
    });
  });

  describe('the range, as a CDJ’s four', () => {
    it('is ±6, ±10, ±16 and WIDE, and starts on ±10', async () => {
      expect.hasAssertions();
      await playing();

      const ranges = [...container.querySelectorAll('[role="radio"]')];

      expect(ranges.map((each) => each.textContent)).toEqual([
        '±6%',
        '±10%',
        '±16%',
        'WIDE',
      ]);
      expect(ranges.map((each) => each.getAttribute('aria-checked'))).toEqual([
        'false',
        'true',
        'false',
        'false',
      ]);
      expect(fader().max).toBe('10');
      expect(fader().step).toBe('0.05');
    });

    it('narrowing it brings the fader inside', async () => {
      expect.hasAssertions();
      await playing();
      await click(byText('±16%'));
      await move(12);

      expect(audio().playbackRate).toBeCloseTo(1.12);

      await click(byText('±6%'));

      expect(audio().playbackRate).toBeCloseTo(1.06);
      expect(fader().max).toBe('6');
      expect(localStorage.getItem(TEMPO_RANGE_KEY)).toBe('6');
    });

    it('WIDE goes to ±100 in half-percent steps', async () => {
      expect.hasAssertions();
      await playing();
      await click(byText('WIDE'));

      expect(fader().max).toBe('100');
      expect(fader().step).toBe('0.5');
      expect(panel().querySelector('.player-tempo-scale').textContent).toBe(
        '−1000+100',
      );

      await move(-50);

      expect(audio().playbackRate).toBeCloseTo(0.5);
      expect(readout()).toEqual({ bpm: '64.0', change: '−50.0%', way: 'down' });
      expect(button().textContent).toContain('WIDE');
    });

    it('WIDE’s bottom stops the track, as a CDJ’s does, and its top plays at twice the speed', async () => {
      expect.hasAssertions();
      await playing();
      await click(byText('WIDE'));
      await move(-100);

      expect(readout()).toEqual({ bpm: '0.0', change: '−100.0%', way: 'down' });
      expect(byLabel('Slower').disabled).toBe(true);

      // the slowest that plays: 1/16, the fader's own figure in the readout
      await move(-99.5);

      expect(audio().playbackRate).toBe(1 / 16);
      expect(audio().defaultPlaybackRate).toBe(1 / 16);
      expect(readout()).toEqual({ bpm: '0.6', change: '−99.5%', way: 'down' });

      await move(100);

      expect(audio().playbackRate).toBe(2);
      expect(readout()).toEqual({ bpm: '256.0', change: '+100.0%', way: 'up' });
      expect(byLabel('Faster').disabled).toBe(true);
    });

    describe('stopped at −100%', () => {
      it('holds the track: paused underneath, playing on the bar, and up from there it plays on', async () => {
        expect.hasAssertions();
        await playing();
        const paused = await realistic();
        await click(byText('WIDE'));
        await move(-100);

        expect(window.HTMLMediaElement.prototype.pause).toHaveBeenCalledTimes(
          1,
        );
        expect(paused()).toBe(true);
        // held, not paused: the bar still offers pause
        expect(player.playing).toBe(true);

        await move(-99.5);

        expect(window.HTMLMediaElement.prototype.play).toHaveBeenCalledTimes(1);
        expect(paused()).toBe(false);
        expect(player.playing).toBe(true);
      });

      it('a pause pressed while held pauses the player, and play holds it again', async () => {
        expect.hasAssertions();
        await playing();
        await realistic();
        await click(byText('WIDE'));
        await move(-100);
        await act(async () => {
          player.toggle();
        });

        expect(player.playing).toBe(false);
        expect(window.HTMLMediaElement.prototype.play).not.toHaveBeenCalled();

        // played at −100%, it is held at once: nothing starts
        await act(async () => {
          player.toggle();
        });

        expect(player.playing).toBe(true);
        expect(window.HTMLMediaElement.prototype.play).not.toHaveBeenCalled();

        // and paused at −100%, moving the fader up does not start it
        await act(async () => {
          player.toggle();
        });
        await move(-50);

        expect(player.playing).toBe(false);
        expect(window.HTMLMediaElement.prototype.play).not.toHaveBeenCalled();
      });
    });

    it('starts on ±10 where an earlier version stored ±8', async () => {
      expect.hasAssertions();
      localStorage.setItem(TEMPO_RANGE_KEY, '8');
      await playing();

      expect(fader().max).toBe('10');
    });
  });

  describe('Master Tempo', () => {
    it('keeps the key by default, and off lets the pitch follow the tempo', async () => {
      expect.hasAssertions();
      await playing();

      const master = byLabel('Master Tempo');

      expect(master.textContent).toBe('MT');
      expect(master.title).toMatch(/keep the key/u);
      expect(audio().preservesPitch).toBe(true);
      expect(master.getAttribute('aria-pressed')).toBe('true');

      await click(master);

      expect(audio().preservesPitch).toBe(false);
      expect(master.getAttribute('aria-pressed')).toBe('false');
      expect(localStorage.getItem(MASTER_TEMPO_KEY)).toBe('off');
      // the lamp on the readout goes out with it
      expect(button().textContent).not.toContain('MT');
    });
  });

  describe('Match', () => {
    it('plays each track at the BPM asked for, from its own', async () => {
      expect.hasAssertions();
      await playing();
      await matchTo('124');

      expect(audio().playbackRate).toBeCloseTo(124 / 128, 6);
      expect(readout().bpm).toBe('124.0');
      expect(byLabel('Match').getAttribute('aria-pressed')).toBe('true');
      expect(localStorage.getItem(MATCH_KEY)).toBe('on');
      expect(localStorage.getItem(MATCH_BPM_KEY)).toBe('124');
      // the fader shows what Match chose, and is not a second way to set it
      expect(fader().disabled).toBe(true);
      expect(byLabel('Faster').disabled).toBe(true);

      await play(1);

      expect(audio().playbackRate).toBeCloseTo(124 / 120, 6);
    });

    it('with Match on, the field is the BPM every track is matched to', async () => {
      expect.hasAssertions();
      await playing();
      await click(byLabel('Match'));

      expect(field().getAttribute('aria-label')).toBe(
        'Tempo every track is matched to, in BPM',
      );
      expect(field().value).toBe('124.00');
    });

    it('a track it cannot reach plays as recorded, and says why', async () => {
      expect.hasAssertions();
      await playing(3);
      await matchTo('124');

      expect(audio().playbackRate).toBe(1);
      expect(panel().querySelector('[role="status"]').textContent).toBe(
        'Plays as recorded: it would need −28.74%, beyond ±10%',
      );

      // WIDE reaches it
      await click(byText('WIDE'));

      expect(audio().playbackRate).toBeCloseTo(124 / 174, 6);
    });

    it('a track with no BPM plays as recorded, and says why', async () => {
      expect.hasAssertions();
      await playing(2);
      await matchTo('124');

      expect(audio().playbackRate).toBe(1);
      expect(panel().querySelector('[role="status"]').textContent).toBe(
        'Plays as recorded: this track has no BPM',
      );
    });

    it('Reset turns it off, and the track plays as recorded', async () => {
      expect.hasAssertions();
      await playing();
      await matchTo('124');

      expect(byText('Reset').disabled).toBe(false);

      await click(byText('Reset'));

      expect(audio().playbackRate).toBe(1);
      expect(byLabel('Match').getAttribute('aria-pressed')).toBe('false');
      expect(localStorage.getItem(MATCH_KEY)).toBe('off');
    });
  });

  describe('the BPM field', () => {
    it('plays a typed BPM exactly, not at the nearest step', async () => {
      expect.hasAssertions();
      await playing();
      await type('125.5');

      expect(audio().playbackRate).toBeCloseTo(125.5 / 128, 9);
      expect(field().value).toBe('125.50');
      expect(readout().bpm).toBe('125.5');
      expect(JSON.parse(sessionStorage.getItem(LAST_KEY)).tempo).toBeCloseTo(
        (125.5 / 128 - 1) * 100,
        5,
      );
    });

    it('takes a comma as the decimal point', async () => {
      expect.hasAssertions();
      await playing();
      await type('125,25');

      expect(audio().playbackRate).toBeCloseTo(125.25 / 128, 6);
    });

    it('marks what is not a BPM, and plays nothing of it', async () => {
      expect.hasAssertions();
      await playing();
      await act(async () => {
        field().focus();
      });
      await setValue(field(), '125.255');

      expect(field().getAttribute('aria-invalid')).toBe('true');

      await press('Enter', field());

      expect(audio().playbackRate).toBe(1);
      expect(field().value).toBe('128.00');
    });

    it('plays nothing while typing, only on Enter or leaving the field', async () => {
      expect.hasAssertions();
      await playing();
      await act(async () => {
        field().focus();
      });
      await setValue(field(), '12');
      await setValue(field(), '124');

      expect(audio().playbackRate).toBe(1);

      await act(async () => {
        field().blur();
      });

      expect(audio().playbackRate).toBeCloseTo(124 / 128, 9);
    });

    it('Escape puts the tempo back, and leaves the panel and the player open', async () => {
      expect.hasAssertions();
      await playing();
      await act(async () => {
        field().focus();
      });
      await setValue(field(), '130');
      await press('Escape', field());

      expect(field().value).toBe('128.00');
      expect(panel()).not.toBeNull();
      expect(player.current).not.toBeNull();

      await act(async () => {
        field().blur();
      });

      expect(audio().playbackRate).toBe(1);
    });

    it('out of the range’s reach: set to its edge, and one line says so', async () => {
      expect.hasAssertions();
      await playing();
      await type('150');

      expect(audio().playbackRate).toBeCloseTo(1.1);
      expect(panel().querySelector('[role="status"]').textContent).toBe(
        '150.00 is beyond ±10%: set to the edge',
      );
    });

    it('the fader steps again from a typed tempo onto its grid', async () => {
      expect.hasAssertions();
      await playing();
      // −1.953125%
      await type('125.5');
      await click(byLabel('Faster'));

      expect(readout().change).toBe('−1.90%');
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
      await playing();
      button().focus();
      await press('Escape', button());

      expect(panel()).toBeNull();
      expect(document.activeElement).toBe(button());
      expect(player.current).not.toBeNull();
    });

    it('in the fader, closes the panel and gives the focus back to its button', async () => {
      expect.hasAssertions();
      await playing();
      fader().focus();
      await press('Escape', fader());

      expect(panel()).toBeNull();
      expect(document.activeElement).toBe(button());
      expect(player.current).not.toBeNull();
    });
  });

  // moving the tempo in the Mac app silenced the track: that was AVPlayer,
  // which the app's player no longer is (NativeAudio.swift). this is that
  // nothing the page does with the tempo asks for a pause, a stop or a new
  // source
  describe('no tempo change stops the track', () => {
    it('in a browser: no pause, no load, no new source', async () => {
      expect.hasAssertions();
      await playing();
      const source = audio().src;
      const { load, pause } = window.HTMLMediaElement.prototype;
      pause.mockClear();
      load.mockClear();
      window.HTMLMediaElement.prototype.play.mockClear();

      await everything();

      expect(pause).not.toHaveBeenCalled();
      expect(load).not.toHaveBeenCalled();
      expect(window.HTMLMediaElement.prototype.play).not.toHaveBeenCalled();
      expect(audio().src).toBe(source);
      expect(player.current.id).toBe(uuid(1));
      expect(panel()).not.toBeNull();
    });

    it('in the Mac app: only rates go to the app, none of them 0 or out of its range', async () => {
      expect.hasAssertions();
      const postMessage = jest.fn();
      window.webkit = { messageHandlers: { cratedig: { postMessage } } };
      window.cratedigNativeAudio = true;
      await playing();

      const sent = () =>
        postMessage.mock.calls
          .map(([message]) => message)
          .filter((message) => message.action === 'audio');

      // the download itself is named for the app to read in place
      expect(sent().find((message) => message.op === 'load')).toMatchObject({
        file: '/downloads/Artist/One.flac',
      });

      postMessage.mockClear();
      await everything();

      const ops = new Set(sent().map((message) => message.op));
      const rates = sent()
        .filter((message) => message.op === 'rate')
        .map((message) => message.value);

      expect([...ops]).toEqual(['rate']);
      expect(rates.length).toBeGreaterThan(40);
      // WIDE's ends, and nothing past them
      expect(Math.min(...rates)).toBe(1 / 16);
      expect(Math.max(...rates)).toBe(2);
    });
  });

  describe('what the system is told', () => {
    it('gives the lock screen the rate it plays at', async () => {
      expect.hasAssertions();
      const setPositionState = jest.fn();
      Object.defineProperty(window.navigator, 'mediaSession', {
        configurable: true,
        value: { setActionHandler() {}, setPositionState },
      });

      try {
        localStorage.setItem(TEMPO_KEY, 'on');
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
      await playing();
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

    it('for the tempo panel’s close and its fader, whose cap is a square to hold', () => {
      expect.hasAssertions();
      expect(rule('.player-tempo-panel .player-tempo-close')).toContain(
        'height: 44px;',
      );
      expect(rule('.player-tempo-fader')).toContain('height: 44px;');
      expect(rule('.player-tempo-fader')).toContain('touch-action: none;');

      for (const thumb of ['-webkit-slider-thumb', '-moz-range-thumb']) {
        expect(rule(`.player-tempo-fader::${thumb}`)).toContain('width: 30px;');
        expect(rule(`.player-tempo-fader::${thumb}`)).toContain(
          'height: 30px;',
        );
      }
    });
  });
});

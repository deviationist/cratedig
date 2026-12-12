import * as api from '../../lib/player/api';
import { resetNativeAudio } from '../../lib/player/nativeAudio';
import {
  FIXED_BPM_KEY,
  FIXED_KEY,
  LAST_KEY,
  MASTER_TEMPO_KEY,
  TEMPO_KEY,
  TEMPO_RANGE_KEY,
} from '../../lib/player/remember';
import { trackOf } from '../../lib/player/rows';
import { forgetAnalysis } from './analysis';
import PlayerBar from './PlayerBar';
import { PlayerProvider, usePlayer } from './PlayerContext';
import { PlayList, resetPlayLists, usePlayList } from './PlayList';
import { SETTLE_MS } from './quietDismiss';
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

// a BPM typed into a field and entered: the top one unless another is named
const type = async (text, into = field) => {
  await act(async () => {
    into().focus();
  });
  await setValue(into(), text);
  await press('Enter', into());
};

// Fixed: its button, named by what it reads ("Fixed", "Fixed 126"), its field,
// and the clear and the pencil beside it
const fixedButton = () =>
  container.querySelector('.player-tempo-fixed > button:first-child');
const fixedField = () =>
  container.querySelector('input[aria-label="Fixed tempo in BPM"]');
const pencil = () => byLabel('Change the fixed tempo');
const clear = () => byLabel('Clear the fixed tempo');

// a tempo set from scratch: Fixed pressed with none asks for one, and the one
// entered turns it on
const fixAt = async (bpm) => {
  await click(fixedButton());
  await type(bpm, fixedField);
};

// a tempo stored, Fixed off: as a browser that set one earlier
const stored = (bpm) => localStorage.setItem(FIXED_BPM_KEY, bpm);

// which range is lit (*), and which cannot be pressed (-)
const rangeStates = () =>
  [...container.querySelectorAll('[role="radio"]')].map(
    (each) =>
      `${each.textContent}${each.getAttribute('aria-checked') === 'true' ? '*' : ''}${each.disabled ? '-' : ''}`,
  );

const status = () => panel().querySelector('[role="status"]');

// typed one after another, as keystrokes: each change is the text so far
const keys = async (element, text) => {
  for (const key of text) {
    await setValue(element, element.value + key);
  }
};

// a pointer event as the platform sends one, the primary button's
const pointer = async (kind, element) => {
  await act(async () => {
    element.dispatchEvent(
      new MouseEvent(kind, { bubbles: true, button: 0, cancelable: true }),
    );
  });
};

// a mouse press as the platform sends it: down, up, then the click
const pressOn = async (element) => {
  await pointer('pointerdown', element);
  await pointer('pointerup', element);
  await pointer('click', element);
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
  await fixAt('124');
  await click(fixedButton());
  await click(fixedButton());
  await click(pencil());
  await type('20', fixedField);
  await click(clear());
  await fixAt('124');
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
    it('is on by default, and the track starts at its own speed', async () => {
      expect.hasAssertions();
      await render();
      await play(0);

      expect(container.querySelector('[aria-label="Player"]')).not.toBeNull();
      expect(button()).not.toBeNull();
      expect(audio().playbackRate).toBe(1);
    });

    it('stays off for whoever turned it off', async () => {
      expect.hasAssertions();
      localStorage.setItem(TEMPO_KEY, 'off');
      await render();
      await play(0);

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

    it('is laid out as the deck’s: the BPM largest, then the change and where it is from, the fader, the range, MT, Fixed, Reset', async () => {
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
      // three columns; Fixed alone while no tempo is set
      expect(
        [...panel().querySelector('.player-tempo-buttons').children].map(
          (each) => each.textContent,
        ),
      ).toEqual(['MT', 'Fixed', 'Reset']);
      expect(
        panel().querySelector('.player-tempo-fixed').children,
      ).toHaveLength(1);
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

  describe('Fixed', () => {
    it('plays each track at the BPM asked for, from its own', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('124');

      expect(audio().playbackRate).toBeCloseTo(124 / 128, 6);
      expect(readout().bpm).toBe('124.0');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('true');
      expect(localStorage.getItem(FIXED_KEY)).toBe('on');
      expect(localStorage.getItem(FIXED_BPM_KEY)).toBe('124');
      // the fader shows what Fixed chose, and is not a second way to set it
      expect(fader().disabled).toBe(true);
      expect(byLabel('Faster').disabled).toBe(true);

      await play(1);

      expect(audio().playbackRate).toBeCloseTo(124 / 120, 6);
    });

    it('works from the file’s own BPM tag where nothing was measured', async () => {
      expect.hasAssertions();
      rows[2].bpmTag = 124;

      try {
        await playing(2);
        await fixAt('120');

        expect(audio().playbackRate).toBeCloseTo(120 / 124, 6);
        expect(status()).toBeNull();
      } finally {
        delete rows[2].bpmTag;
      }
    });

    it('carries over what Match was set to', async () => {
      expect.hasAssertions();
      // the keys Match wrote, which Fixed keeps
      localStorage.setItem('slskd-player-tempo-match', 'on');
      localStorage.setItem('slskd-player-tempo-match-bpm', '126');
      await playing();

      expect(fixedButton().textContent).toBe('Fixed 126');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('true');
      expect(audio().playbackRate).toBeCloseTo(126 / 128, 6);
    });

    it('on with no tempo stored is off', async () => {
      expect.hasAssertions();
      // a browser that turned Match on while 124 stood in for a tempo nobody
      // typed
      localStorage.setItem(FIXED_KEY, 'on');
      await playing();

      expect(fixedButton().textContent).toBe('Fixed');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('false');
      expect(audio().playbackRate).toBe(1);
      expect(fader().disabled).toBe(false);
    });

    it('with no tempo set it is the button alone, and pressing it asks for one', async () => {
      expect.hasAssertions();
      await playing();

      expect(fixedButton().textContent).toBe('Fixed');
      expect(pencil()).toBeNull();
      expect(clear()).toBeNull();

      await click(fixedButton());

      // the whole control is the field now, with the cursor in it
      expect(document.activeElement).toBe(fixedField());
      expect(fixedField().value).toBe('');
      expect(fixedButton()).toBeNull();
      expect(audio().playbackRate).toBe(1);
    });

    it('set, it reads its tempo, with a clear and a pencil beside it', async () => {
      expect.hasAssertions();
      stored('126.5');
      await playing();

      expect(fixedButton().textContent).toBe('Fixed 126.5');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('false');
      expect(clear().querySelector('svg')).not.toBeNull();
      expect(pencil().querySelector('svg')).not.toBeNull();
      // set is not on: the track plays as recorded until Fixed is pressed
      expect(audio().playbackRate).toBe(1);

      await click(fixedButton());

      expect(audio().playbackRate).toBeCloseTo(126.5 / 128, 6);
    });

    it('the pencil changes the tempo without turning Fixed on or off', async () => {
      expect.hasAssertions();
      stored('126');
      await playing();
      await click(pencil());

      expect(document.activeElement).toBe(fixedField());
      expect(fixedField().value).toBe('126.00');

      await type('125', fixedField);

      expect(fixedButton().textContent).toBe('Fixed 125');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('false');
      expect(audio().playbackRate).toBe(1);
    });

    it('its tempo set while it is on moves the track at once', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('124');
      await click(pencil());
      await type('126', fixedField);

      expect(audio().playbackRate).toBeCloseTo(126 / 128, 6);
    });

    it('Enter sets it and hands the cursor back to Fixed', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('128');

      expect(fixedField()).toBeNull();
      expect(document.activeElement).toBe(fixedButton());
      expect(localStorage.getItem(FIXED_BPM_KEY)).toBe('128');
    });

    it('leaving the field sets it', async () => {
      expect.hasAssertions();
      stored('126');
      await playing();
      await click(pencil());
      await setValue(fixedField(), '127.25');
      await act(async () => {
        fixedField().blur();
      });

      expect(fixedField()).toBeNull();
      expect(fixedButton().textContent).toBe('Fixed 127.25');
    });

    it('what is not a number puts the last tempo back', async () => {
      expect.hasAssertions();
      // "." alone is the only thing the field lets be typed that is no number
      stored('126');
      await playing();
      await click(pencil());
      await setValue(fixedField(), '.');

      expect(fixedField().getAttribute('aria-invalid')).toBe('true');

      await act(async () => {
        fixedField().blur();
      });

      expect(fixedButton().textContent).toBe('Fixed 126');
      expect(localStorage.getItem(FIXED_BPM_KEY)).toBe('126');
    });

    it('asked for and given no tempo, Fixed stays off and unset', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('.');

      expect(fixedButton().textContent).toBe('Fixed');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('false');
      expect(audio().playbackRate).toBe(1);
    });

    it('Escape puts the last tempo back, hands the cursor to Fixed, and leaves the panel open', async () => {
      expect.hasAssertions();
      stored('126');
      await playing();
      await click(pencil());
      await setValue(fixedField(), '130');
      await press('Escape', fixedField());

      expect(fixedField()).toBeNull();
      expect(fixedButton().textContent).toBe('Fixed 126');
      expect(document.activeElement).toBe(fixedButton());
      expect(panel()).not.toBeNull();
    });

    it('a tempo being typed is set as the panel closes', async () => {
      expect.hasAssertions();
      stored('126');
      await playing();
      await click(pencil());
      await setValue(fixedField(), '127');
      await click(byLabel('Close tempo'));

      expect(panel()).toBeNull();
      expect(localStorage.getItem(FIXED_BPM_KEY)).toBe('127');

      await openPanel();

      // opened again, it is drawn as it was, not mid-edit
      expect(fixedField()).toBeNull();
      expect(fixedButton().textContent).toBe('Fixed 127');
    });

    it('the clear takes the tempo away and turns Fixed off', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('124');

      expect(audio().playbackRate).toBeCloseTo(124 / 128, 6);

      await click(clear());

      expect(audio().playbackRate).toBe(1);
      expect(fixedButton().textContent).toBe('Fixed');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('false');
      expect(clear()).toBeNull();
      expect(document.activeElement).toBe(fixedButton());
      expect(localStorage.getItem(FIXED_BPM_KEY)).toBe('');
      expect(localStorage.getItem(FIXED_KEY)).toBe('off');
    });

    it('with Fixed on, the top field shows the tempo playing and takes nothing', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('124');

      expect(field().value).toBe('124.00');
      expect(field().getAttribute('aria-label')).toBe('Tempo in BPM');
      expect(field().disabled).toBe(true);
      expect(field().classList.contains('player-tempo-held')).toBe(true);

      // a track Fixed cannot move shows its own tempo there -- here none --
      // not Fixed's
      await play(2);

      expect(field().value).toBe('');
    });

    it('Fixed off gives the field back to the track, at the fader kept', async () => {
      expect.hasAssertions();
      await playing();
      await move(2);
      await fixAt('124');
      await click(fixedButton());

      expect(audio().playbackRate).toBeCloseTo(1.02, 6);
      expect(field().disabled).toBe(false);
      expect(field().classList.contains('player-tempo-held')).toBe(false);
    });

    it('a tempo beyond the chosen range widens it while Fixed is on, and Fixed off puts it back', async () => {
      expect.hasAssertions();
      // ±10 chosen, a 174 track fixed at 124 is −28.74%: it was refused, and
      // now plays in WIDE
      await playing(3);
      await fixAt('124');

      expect(audio().playbackRate).toBeCloseTo(124 / 174, 6);
      expect(rangeStates()).toEqual(['±6%-', '±10%-', '±16%-', 'WIDE*']);
      expect(button().textContent).toContain('WIDE');
      expect(fader().max).toBe('100');
      expect(status()).toBeNull();
      // the chosen range was never written
      expect(localStorage.getItem(TEMPO_RANGE_KEY)).toBeNull();
      expect(container.querySelector('[role="radio"]:disabled').title).toBe(
        'Fixed needs WIDE for this track',
      );

      await click(fixedButton());

      expect(audio().playbackRate).toBe(1);
      expect(rangeStates()).toEqual(['±6%', '±10%*', '±16%', 'WIDE']);
      expect(button().textContent).toContain('±10%');
    });

    it('widens only as far as needed, and only for the track that needs it', async () => {
      expect.hasAssertions();
      await playing();
      // −10.16% from 128: ±16
      await fixAt('115');

      expect(audio().playbackRate).toBeCloseTo(115 / 128, 6);
      expect(rangeStates()).toEqual(['±6%-', '±10%-', '±16%*', 'WIDE']);

      // −4.17% from 120: the chosen ±10 reaches it
      await play(1);

      expect(audio().playbackRate).toBeCloseTo(115 / 120, 6);
      expect(rangeStates()).toEqual(['±6%', '±10%*', '±16%', 'WIDE']);
    });

    it('a range Fixed can use is still chosen, and stays chosen after', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('115');
      await click(byText('WIDE'));

      expect(rangeStates()).toEqual(['±6%-', '±10%-', '±16%', 'WIDE*']);

      await click(fixedButton());

      expect(rangeStates()).toEqual(['±6%', '±10%', '±16%', 'WIDE*']);
      expect(localStorage.getItem(TEMPO_RANGE_KEY)).toBe('wide');
    });

    it('a fixed tempo far below the track plays, as the fader could take it', async () => {
      expect.hasAssertions();
      // a fixed 20 was put back as a typo while the fader in WIDE went to the
      // bottom. here 20 on 128 is −84.38%
      await playing();
      await fixAt('20');

      expect(audio().playbackRate).toBeCloseTo(20 / 128, 6);
      expect(fixedButton().textContent).toBe('Fixed 20');
      expect(rangeStates()).toEqual(['±6%-', '±10%-', '±16%-', 'WIDE*']);
    });

    it('a fixed 0 is WIDE’s bottom, and stops the track as the fader’s does', async () => {
      expect.hasAssertions();
      await playing();
      const paused = await realistic();
      await fixAt('0');

      expect(fixedButton().textContent).toBe('Fixed 0');
      expect(fixedButton().getAttribute('aria-pressed')).toBe('true');
      expect(readout().bpm).toBe('0.0');
      expect(status()).toBeNull();
      // held, as at the fader's bottom: paused underneath, playing on the bar
      expect(paused()).toBe(true);
      expect(player.playing).toBe(true);
    });

    it('only a tempo beyond WIDE plays as recorded, and says why', async () => {
      expect.hasAssertions();
      await playing();
      // +103.13% from 128
      await fixAt('260');

      expect(audio().playbackRate).toBe(1);
      expect(status().textContent).toBe(
        'Plays as recorded: it would need +103.13%, beyond WIDE',
      );
      // nothing to widen for: the chosen range, all of it offered
      expect(rangeStates()).toEqual(['±6%', '±10%*', '±16%', 'WIDE']);
    });

    it('a track with no BPM plays as recorded, and says why', async () => {
      expect.hasAssertions();
      await playing(2);
      await fixAt('124');

      expect(audio().playbackRate).toBe(1);
      expect(status().textContent).toBe(
        'Plays as recorded: this track has no BPM',
      );
    });

    it('Reset turns it off, keeps its tempo, and the track plays as recorded', async () => {
      expect.hasAssertions();
      await playing();
      await fixAt('124');

      expect(byText('Reset').disabled).toBe(false);

      await click(byText('Reset'));

      expect(audio().playbackRate).toBe(1);
      expect(fixedButton().getAttribute('aria-pressed')).toBe('false');
      expect(fixedButton().textContent).toBe('Fixed 124');
      expect(localStorage.getItem(FIXED_KEY)).toBe('off');
    });

    it('draws the fader’s cap locked while it is on', () => {
      expect.hasAssertions();
      // disabled, the fader only faded, and the fade did not show on the cap:
      // it still looked ready to drag
      const css = readFileSync(path.join(__dirname, 'Player.css'), 'utf8');

      for (const thumb of ['::-webkit-slider-thumb', '::-moz-range-thumb']) {
        const start = css.indexOf(`.player-tempo-fader:disabled${thumb} {`);
        const rule = css.slice(start, css.indexOf('}', start));

        expect(start).toBeGreaterThan(-1);
        expect(rule).toContain('box-shadow: none;');
        // a flat grey face, with the grip dim rather than in the text colour
        expect(rule).toMatch(
          /linear-gradient\(var\(--player-dim\), var\(--player-dim\)\)[^;]*var\(--player-border\);/u,
        );
        // and no light on hover while it is locked
        expect(css).toContain(
          `.player-tempo-fader:hover:not(:disabled)${thumb}`,
        );
      }

      expect(css).toMatch(
        /\.player-tempo-fader:disabled \{[^}]*cursor: not-allowed;/u,
      );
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

    it('a third decimal cannot be typed; what is not a number is marked and not played', async () => {
      expect.hasAssertions();
      await playing();
      await act(async () => {
        field().focus();
      });
      await setValue(field(), '125.25');
      await setValue(field(), '125.255');

      expect(field().value).toBe('125.25');

      await setValue(field(), '.');

      expect(field().getAttribute('aria-invalid')).toBe('true');

      await press('Enter', field());

      expect(audio().playbackRate).toBe(1);
      expect(field().value).toBe('128.00');
    });

    it('lets only digits and one point be typed', async () => {
      expect.hasAssertions();
      await playing();
      await act(async () => {
        field().focus();
      });
      await setValue(field(), '');
      await keys(field(), '1a2-5. 5.3e');

      expect(field().value).toBe('125.53');
    });

    it('lets only digits and one point be typed in Fixed’s field too', async () => {
      expect.hasAssertions();
      stored('126');
      await playing();
      await click(pencil());
      await setValue(fixedField(), '');
      await keys(fixedField(), '1a2-5. 5.3e');

      expect(fixedField().value).toBe('125.53');
    });

    it('takes a comma as the point as it is typed', async () => {
      expect.hasAssertions();
      await playing();
      await act(async () => {
        field().focus();
      });
      await setValue(field(), '');
      await keys(field(), '125,5');

      expect(field().value).toBe('125.5');
    });

    it('takes any tempo from 0; the range, not a list of tempos, bounds it', async () => {
      expect.hasAssertions();
      await playing();
      // past ±10 it goes to the edge and says so, as 150 does
      await type('20');

      expect(audio().playbackRate).toBeCloseTo(0.9, 9);
      expect(status().textContent).toBe(
        '20.00 is beyond ±10%: set to the edge',
      );

      // in WIDE it is played
      await click(byText('WIDE'));
      await type('20');

      expect(audio().playbackRate).toBeCloseTo(20 / 128, 9);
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

  // the panel lies over the page, and a press outside closes it; that same
  // press used to go on to the row under it, opening or playing it
  describe('a press outside the open panel', () => {
    let under;
    let heard;

    beforeEach(() => {
      heard = jest.fn();
      under = document.createElement('button');
      under.textContent = 'a row under the panel';
      under.addEventListener('click', heard);
      document.body.append(under);
    });

    afterEach(() => under.remove());

    it('closes it and reaches nothing under it', async () => {
      expect.hasAssertions();
      await playing();
      await pressOn(under);

      expect(panel()).toBeNull();
      expect(heard).not.toHaveBeenCalled();
      expect(player.current.id).toBe(uuid(1));
    });

    it('the press after it is an ordinary one', async () => {
      expect.hasAssertions();
      await playing();
      await pressOn(under);
      await pressOn(under);

      expect(heard).toHaveBeenCalledTimes(1);
    });

    it('with the panel closed nothing is stopped', async () => {
      expect.hasAssertions();
      localStorage.setItem(TEMPO_KEY, 'on');
      await render();
      await play(0);
      await pressOn(under);

      expect(heard).toHaveBeenCalledTimes(1);
    });

    it('a press inside the panel, or on the readout that opens it, is its own', async () => {
      expect.hasAssertions();
      await playing();
      const master = byLabel('Master Tempo');
      await pressOn(master);

      expect(master.getAttribute('aria-pressed')).toBe('false');
      expect(panel()).not.toBeNull();

      // the readout closes the panel by its own click, so that click lands
      await pressOn(button());

      expect(panel()).toBeNull();
    });

    it('a press that ends in no click leaves nothing to stop a later one', async () => {
      expect.hasAssertions();
      // a scroll on a phone: the pointer is cancelled, and no click comes.
      // the next click -- Enter on a focused row -- is the person's
      await playing();
      await pointer('pointerdown', under);
      await pointer('pointercancel', under);
      await pointer('click', under);

      expect(heard).toHaveBeenCalledTimes(1);
    });

    it('a click long after the release is not that press’s', async () => {
      expect.hasAssertions();
      await playing();
      jest.useFakeTimers();

      try {
        act(() => {
          for (const kind of ['pointerdown', 'pointerup']) {
            under.dispatchEvent(
              new MouseEvent(kind, { bubbles: true, button: 0 }),
            );
          }
        });

        expect(panel()).toBeNull();

        act(() => {
          jest.advanceTimersByTime(SETTLE_MS + 1);
        });
      } finally {
        jest.useRealTimers();
      }

      await pointer('click', under);

      expect(heard).toHaveBeenCalledTimes(1);
    });

    it('a tempo being typed is set as it closes', async () => {
      expect.hasAssertions();
      stored('126');
      await playing();
      await click(pencil());
      await setValue(fixedField(), '127');
      await pressOn(under);

      expect(panel()).toBeNull();
      expect(localStorage.getItem(FIXED_BPM_KEY)).toBe('127');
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

    it('in the Windows app, which leaves Now Playing to the page, tells the Media Session and not the app', async () => {
      expect.hasAssertions();
      const postMessage = jest.fn();
      const setPositionState = jest.fn();
      window.chrome = { webview: { postMessage } };
      window.cratedigShell = {
        offers: ['showInFinder', 'sections', 'dropFiles'],
        platform: 'windows',
      };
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
        expect(
          postMessage.mock.calls.filter(([message]) =>
            ['audio', 'nowPlaying'].includes(message.action),
          ),
        ).toEqual([]);
      } finally {
        delete window.navigator.mediaSession;
        delete window.chrome;
        delete window.cratedigShell;
      }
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

import api from '../../lib/api';
import { CHOICES_KEY } from '../../lib/conversionChoices';
import { ConvertDialog } from './Conversion';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { toast } from 'react-toastify';

/*
 * The Convert dialog driven as a person drives it, with the API mocked: where
 * each group starts, switching ways, the selects, Skip, Choose for each file,
 * saving choices, the Convert button and the before and after boxes. The
 * server here answers each preview from what a file is and what it is asked
 * for, and keeps a log of what it was asked.
 */

jest.mock('../../lib/api', () => ({
  get: jest.fn(),
  post: jest.fn(),
}));

jest.mock('react-toastify', () => ({
  toast: { error: jest.fn(), success: jest.fn(), warning: jest.fn() },
}));

const LOSSLESS = new Set(['aiff', 'alac', 'flac', 'wav']);

const SOURCES = {
  'a.flac': {
    bitDepth: 24,
    format: 'flac',
    lossless: true,
    sampleRate: 96_000,
  },
  'a2.flac': {
    bitDepth: 16,
    format: 'flac',
    lossless: true,
    sampleRate: 44_100,
  },
  'b.wav': {
    bitDepth: 24,
    format: 'wav',
    lossless: true,
    sampleRate: 48_000,
  },
  'c.m4a': {
    bitrate: 320,
    format: 'aac',
    lossless: false,
    sampleRate: 44_100,
  },
  'd.m4a': {
    bitDepth: 16,
    format: 'alac',
    lossless: true,
    sampleRate: 44_100,
  },
  'e.mp3': {
    bitrate: 320,
    format: 'mp3',
    lossless: false,
    sampleRate: 44_100,
  },
  'f.mp3': {
    bitrate: 320,
    format: 'mp3',
    lossless: false,
    sampleRate: 44_100,
  },
};

const PROFILES = [
  { label: 'Serato DJ Pro', name: 'serato-dj-pro' },
  { label: 'Pioneer DJ XDJ-RX2', name: 'pioneer-xdj-rx2' },
];

const noop = () => {};

const toAiff24 = {
  bitDepth: 24,
  bitrate: null,
  format: 'aiff',
  sampleRate: null,
};

const rule = (from, change = {}) => ({
  bitDepth: 24,
  bitrate: null,
  format: 'aiff',
  from,
  ...change,
});

const rulesOptions = (rulesInEffect) => ({
  transfers: {
    conversion: {
      enabled: true,
      rulesInEffect,
      target: 'custom',
      usesProfile: false,
    },
  },
});

const deviceOptions = (profile) => ({
  transfers: {
    conversion: {
      enabled: true,
      rulesInEffect: [],
      target: profile,
      usesProfile: true,
    },
  },
});

// the copy the server would describe for a target
const copyOf = (source, target) => {
  const format = target.format ?? 'aiff';
  const lossless = LOSSLESS.has(format);

  return {
    bitDepth: lossless ? target.bitDepth ?? source.bitDepth ?? 16 : null,
    bitrate: lossless ? null : target.bitrate ?? 320,
    format,
    lossless,
    sampleRate: target.sampleRate ?? source.sampleRate,
  };
};

// what the server says of one file for a target, or of what it is for none
const answerFor = (id, target, sources = SOURCES) => {
  const source = sources[id];

  if (!target) {
    return { copy: null, id, outcome: 'leave', reason: 'by the rules', source };
  }

  const copy = copyOf(source, target);
  const extension = copy.format === 'alac' ? 'm4a' : copy.format;

  return {
    copy,
    copyName: `${id.slice(0, id.lastIndexOf('.'))}.${extension}`,
    id,
    outcome: 'convert',
    reason: 'asked for',
    source,
  };
};

const rowsOf = (names) =>
  names.map((name) => ({
    direction: 'Download',
    filename: `@@peer\\Album\\${name}`,
    id: name,
    localFilename: `/downloads/Album/${name}`,
    state: 'Completed, Succeeded',
  }));

let container = null;

// the delays a press waits for: one for each of the dialog's asks
const settle = async () => {
  for (let round = 0; round < 4; round++) {
    // eslint-disable-next-line no-await-in-loop
    await act(async () => {
      await new Promise((resolve) => {
        setTimeout(resolve, 0);
      });
    });
  }
};

/**
 * Opens the dialog for some files, the server mocked.
 * @param {object} params
 * @param {Function} [params.answer] - Answers a preview: `(ids, target)`, a
 * list of answers, or a promise of one.
 * @param {Function} [params.convert] - Answers a request to convert.
 * @param {string[]} [params.names] - The files.
 * @param {Function} [params.onClose] - Told the dialog is closed.
 * @param {object} [params.options] - The server's options.
 * @param {object[]} [params.profiles] - The device profiles.
 * @param {object[]} [params.rows] - The rows, where not made from the names.
 * @param {object} [params.sources] - What each file is, by name.
 * @returns {Promise} Done once the dialog has settled.
 */
const mount = async ({
  answer = (ids, target, known) =>
    ids.map((id) => answerFor(id, target, known)),
  convert = (ids) => ({ queued: ids, refused: [] }),
  names = ['a.flac'],
  onClose = noop,
  options = rulesOptions([]),
  profiles = PROFILES,
  rows = null,
  sources = SOURCES,
} = {}) => {
  api.get.mockResolvedValue({ data: profiles });
  api.post.mockImplementation(async (url, body) => ({
    data:
      url === '/conversions/preview'
        ? await answer(body.ids, body.target, sources)
        : await convert(body.ids, body.target),
  }));

  await act(async () => {
    ReactDOM.render(
      <ConvertDialog
        files={rows ?? rowsOf(names)}
        onClose={onClose}
        options={options}
      />,
      container,
    );
  });
  await settle();
};

// the dialog's parts, found in the page's body (a modal draws through a portal)
const groups = () => [...document.querySelectorAll('.conversion-group')];

const groupWith = (words, index = 0) =>
  groups().filter((each) =>
    each.querySelector('.conversion-group-head').textContent.includes(words),
  )[index];

const buttonIn = (scope, words) =>
  [...scope.querySelectorAll('button')].find(
    (each) => each.textContent === words,
  );

const press = async (scope, words) => {
  const button = buttonIn(scope, words);

  await act(async () => {
    button.click();
  });
  await settle();
};

const itemsOf = (scope, label) => [
  ...scope.querySelectorAll(`[aria-label="${label}"] .item`),
];

const textsOf = (scope, label) =>
  itemsOf(scope, label).map((item) => item.querySelector('.text').textContent);

const pick = async (scope, label, words) => {
  const item = itemsOf(scope, label).find(
    (each) => each.querySelector('.text').textContent === words,
  );

  await act(async () => {
    item.click();
  });
  await settle();
};

const shown = (scope, label) =>
  scope.querySelector(`[aria-label="${label}"] .divider.text`)?.textContent;

const hasField = (scope, label) =>
  scope.querySelector(`[aria-label="${label}"]`) !== null;

const pressedIn = (scope) =>
  [...scope.querySelectorAll('button[aria-pressed="true"]')].map(
    (each) => each.textContent,
  );

const tick = async (scope, className) => {
  await act(async () => {
    scope.querySelector(`.${className} input`).click();
  });
};

const ticked = (scope, className) =>
  scope.querySelector(`.${className} input`)?.checked;

const submit = () => document.body.querySelector('.conversion-submit');

const cancel = () =>
  [...document.body.querySelectorAll('.actions button')].find(
    (each) => each.textContent === 'Cancel',
  );

const press1 = async (button) => {
  await act(async () => {
    button.click();
  });
  await settle();
};

const previews = () =>
  api.post.mock.calls
    .filter(([url]) => url === '/conversions/preview')
    .map(([, body]) => body);

// what was asked of the server for exactly these files, in order
const askedFor = (...ids) =>
  previews().filter(
    (body) => body.target && body.ids.join(',') === ids.join(','),
  );

const lastTarget = (...ids) => askedFor(...ids).at(-1)?.target;

const conversions = () =>
  api.post.mock.calls
    .filter(([url]) => url === '/conversions')
    .map(([, body]) => body);

const saved = () => JSON.parse(window.localStorage.getItem(CHOICES_KEY));

const save = (choices) =>
  window.localStorage.setItem(CHOICES_KEY, JSON.stringify(choices));

const rowOf = (name) =>
  [...document.querySelectorAll('.conversion-preview')].find(
    (each) =>
      each.querySelector('.conversion-before .conversion-name').textContent ===
      name,
  );

// answers for the dialog's previews, built outside the tests that use them
const typesOnly = (ids) => ids.map((id) => answerFor(id));

const holding = (waiting) => (ids, target) =>
  target
    ? new Promise((resolve) => {
        waiting.push({ ids, resolve, target });
      })
    : typesOnly(ids);

const neverAnswering = (ids, target) =>
  target ? new Promise(noop) : typesOnly(ids);

const failing = (message) => (ids, target) =>
  target ? Promise.reject(new Error(message)) : typesOnly(ids);

// the answer changed for each file asked for a target; what the types are is not
const changing = (change) => (ids, target) =>
  ids.map((id) => (target ? change(answerFor(id, target)) : answerFor(id)));

const refused = (reason, only) =>
  changing((answer) =>
    !only || only.includes(answer.id)
      ? { ...answer, copy: null, outcome: 'refuse', reason }
      : answer,
  );

const left = (reason) =>
  changing((answer) => ({ ...answer, copy: null, outcome: 'leave', reason }));

const after = (name) => rowOf(name).querySelector('.conversion-after');

const part = (name, className) => rowOf(name).querySelector(`.${className}`);

const flac = () => groupWith('.flac');

describe('the Convert dialog', () => {
  beforeEach(() => {
    window.localStorage.clear();
    api.get.mockReset();
    api.post.mockReset();
    toast.error.mockReset();
    toast.success.mockReset();
    toast.warning.mockReset();
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  describe('where each group starts', () => {
    it('starts a type with no rule from its saved choice, and says so, its box ticked; one with none is left', async () => {
      expect.hasAssertions();

      save({ mp3: { format: 'aac', mode: 'format' } });

      await mount({
        names: ['a.flac', 'd.m4a', 'e.mp3'],
        options: rulesOptions([rule(['flac'])]),
      });

      const mp3 = groupWith('.mp3');
      const alac = groupWith('M4A (ALAC)');

      expect(pressedIn(groupWith('.flac'))).toEqual(['Your rule']);
      expect(groupWith('.flac').textContent).not.toContain('Your saved choice');
      expect(
        groupWith('.flac').querySelector('.conversion-remember'),
      ).toBeNull();

      expect(pressedIn(mp3)).toEqual(['Exact format']);
      expect(shown(mp3, 'Format')).toBe('AAC');
      expect(mp3.textContent).toContain('Your saved choice');
      expect(ticked(mp3, 'conversion-remember')).toBe(true);

      // nothing saved, no rule: left as it is, no way pressed, box unticked
      expect(pressedIn(alac)).toEqual([]);
      expect(alac.textContent).not.toContain('Your saved choice');
      expect(hasField(alac, 'Format')).toBe(false);
      expect(ticked(alac, 'conversion-remember')).toBe(false);
    });

    it('starts from the device when the server converts for one, and from a saved choice where there is one', async () => {
      expect.hasAssertions();

      save({ flac: { format: 'flac', mode: 'format' } });

      await mount({
        names: ['a.flac', 'e.mp3'],
        options: deviceOptions('serato-dj-pro'),
      });

      const flacs = groupWith('.flac');
      const mp3 = groupWith('.mp3');

      expect(pressedIn(flacs)).toEqual(['Exact format']);
      expect(shown(flacs, 'Format')).toBe('FLAC');
      expect(flacs.textContent).toContain('Your saved choice');
      expect(pressedIn(mp3)).toEqual(['Compatible with']);
      expect(shown(mp3, 'Device')).toBe('Serato DJ Pro');
      expect(mp3.textContent).not.toContain('Your saved choice');
      expect(lastTarget('e.mp3')).toEqual({ profile: 'serato-dj-pro' });
      expect(lastTarget('a.flac').format).toBe('flac');
    });
  });

  describe('switching ways', () => {
    const ruled = rulesOptions([rule(['flac'])]);

    it('keeps the rule’s values as a one-off when Exact format is pressed under Your rule', async () => {
      expect.hasAssertions();

      await mount({ options: ruled });

      expect(askedFor('a.flac')).toHaveLength(1);

      await press(groupWith('.flac'), 'Exact format');

      expect(pressedIn(groupWith('.flac'))).toEqual(['Exact format']);
      // asked again, for the same values
      expect(askedFor('a.flac')).toHaveLength(2);
      expect(lastTarget('a.flac')).toEqual(toAiff24);
      expect(shown(groupWith('.flac'), 'Format')).toBe('AIFF');
    });

    it('makes a value changed under Your rule an Exact format, and Your rule puts the rule back', async () => {
      expect.hasAssertions();

      await mount({ options: ruled });
      await pick(groupWith('.flac'), 'Sample rate', '48 kHz');

      expect(pressedIn(groupWith('.flac'))).toEqual(['Exact format']);
      expect(lastTarget('a.flac')).toEqual({ ...toAiff24, sampleRate: 48_000 });

      await press(groupWith('.flac'), 'Your rule');

      expect(pressedIn(groupWith('.flac'))).toEqual(['Your rule']);
      expect(lastTarget('a.flac')).toEqual(toAiff24);
    });

    it('keeps nothing of a one-off: no rule group is saved or forgotten on Convert', async () => {
      expect.hasAssertions();

      await mount({ options: ruled });
      await pick(groupWith('.flac'), 'Sample rate', '48 kHz');
      await press1(submit());

      expect(conversions()).toHaveLength(1);
      expect(window.localStorage.getItem(CHOICES_KEY)).toBeNull();
    });

    it('keeps what Exact format and Compatible with each had, while the dialog is open', async () => {
      expect.hasAssertions();

      await mount({ options: rulesOptions([]) });

      await press(flac(), 'Exact format');
      await pick(flac(), 'Format', 'FLAC');
      await pick(flac(), 'Bit depth', '16-bit');

      const exact = {
        bitDepth: 16,
        bitrate: null,
        format: 'flac',
        sampleRate: null,
      };

      expect(lastTarget('a.flac')).toEqual(exact);

      // with no device configured, the first one
      await press(flac(), 'Compatible with');

      expect(lastTarget('a.flac')).toEqual({ profile: 'serato-dj-pro' });

      await pick(flac(), 'Device', 'Pioneer DJ XDJ-RX2');

      expect(lastTarget('a.flac')).toEqual({ profile: 'pioneer-xdj-rx2' });

      await press(flac(), 'Exact format');

      expect(lastTarget('a.flac')).toEqual(exact);
      expect(shown(flac(), 'Format')).toBe('FLAC');

      await press(flac(), 'Compatible with');

      expect(lastTarget('a.flac')).toEqual({ profile: 'pioneer-xdj-rx2' });
      expect(shown(flac(), 'Device')).toBe('Pioneer DJ XDJ-RX2');
    });

    it('asks nothing for a type with no rule until it is given a way, then asks for that target', async () => {
      expect.hasAssertions();

      await mount({ names: ['d.m4a'], options: rulesOptions([]) });

      // the types, once, and no group preview: left as it is
      expect(previews()).toEqual([{ ids: ['d.m4a'], target: undefined }]);

      await press(groupWith('M4A (ALAC)'), 'Compatible with');

      expect(lastTarget('d.m4a')).toEqual({ profile: 'serato-dj-pro' });
    });

    it('drops the answer to a choice no longer made', async () => {
      expect.hasAssertions();

      const waiting = [];

      await mount({ answer: holding(waiting) });
      await press(groupWith('.flac'), 'Exact format');
      await pick(groupWith('.flac'), 'Format', 'MP3');

      // AIFF was asked, then MP3; MP3 answers first, then the late AIFF
      expect(waiting.map(({ target }) => target.format)).toEqual([
        'aiff',
        'mp3',
      ]);

      await act(async () => {
        waiting[1].resolve([answerFor('a.flac', waiting[1].target)]);
      });
      await act(async () => {
        waiting[0].resolve([answerFor('a.flac', waiting[0].target)]);
      });
      await settle();

      expect(after('a.flac').textContent).toContain('MP3');
      expect(after('a.flac').textContent).not.toContain('AIFF');
      expect(submit().textContent).toBe('Convert 1 file');
    });
  });

  describe('the selects', () => {
    it('offers nothing above what the group’s files have, the shared value as unchanged', async () => {
      expect.hasAssertions();

      await mount({ names: ['b.wav'] });
      await press(groupWith('.wav'), 'Exact format');

      const wav = groupWith('.wav');

      expect(textsOf(wav, 'Sample rate')).toEqual([
        '48 kHz (unchanged)',
        '32 kHz',
        '44.1 kHz',
      ]);
      expect(textsOf(wav, 'Bit depth')).toEqual([
        '24-bit (unchanged)',
        '16-bit',
      ]);
    });

    it('offers up to the highest of several files, with no value unchanged where they differ', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'a2.flac'] });
      await press(groupWith('.flac'), 'Exact format');

      const rates = textsOf(groupWith('.flac'), 'Sample rate');

      expect(rates).toContain('96 kHz');
      expect(rates).not.toContain('192 kHz');
      expect(rates).not.toContain('88.2 kHz (unchanged)');
      expect(rates.join(',')).not.toContain('unchanged');
    });

    it('offers a lossy group only MP3 and AAC, and a lossless one every format', async () => {
      expect.hasAssertions();

      await mount({
        names: ['a.flac', 'c.m4a'],
        options: rulesOptions([]),
      });
      await press(groupWith('M4A (AAC)'), 'Exact format');
      await press(groupWith('.flac'), 'Exact format');

      expect(textsOf(groupWith('M4A (AAC)'), 'Format')).toEqual(['MP3', 'AAC']);
      expect(textsOf(groupWith('.flac'), 'Format')).toEqual([
        'AIFF',
        'WAV',
        'FLAC',
        'ALAC',
        'MP3',
        'AAC',
      ]);
    });

    it('starts a lossy group switched to Exact format at MP3, with a bitrate and no depth', async () => {
      expect.hasAssertions();

      const sources = {
        ...SOURCES,
        'c.m4a': { ...SOURCES['c.m4a'], bitrate: 192 },
      };

      await mount({
        names: ['a.flac', 'c.m4a'],
        options: rulesOptions([]),
        sources,
      });
      await press(groupWith('M4A (AAC)'), 'Exact format');

      const aac = groupWith('M4A (AAC)');

      expect(shown(aac, 'Format')).toBe('MP3');
      expect(lastTarget('c.m4a').format).toBe('mp3');
      expect(hasField(aac, 'Bitrate')).toBe(true);
      expect(hasField(aac, 'Bit depth')).toBe(false);
      // nothing above the file's own, and the highest shown for a choice above it
      expect(textsOf(aac, 'Bitrate')).toEqual([
        '192 kbps',
        '160 kbps',
        '128 kbps',
        '96 kbps',
      ]);
      expect(shown(aac, 'Bitrate')).toBe('192 kbps');
    });

    it('gives a lossless format a bit depth and a lossy one a bitrate, as the format is changed', async () => {
      expect.hasAssertions();

      await mount({ options: rulesOptions([]) });
      await press(groupWith('.flac'), 'Exact format');

      expect(hasField(flac(), 'Bit depth')).toBe(true);
      expect(hasField(flac(), 'Bitrate')).toBe(false);

      await pick(flac(), 'Format', 'AAC');

      expect(hasField(flac(), 'Bit depth')).toBe(false);
      expect(textsOf(flac(), 'Bitrate')).toEqual([
        '320 kbps',
        '256 kbps',
        '224 kbps',
        '192 kbps',
        '160 kbps',
        '128 kbps',
        '96 kbps',
      ]);

      await pick(flac(), 'Format', 'WAV');

      expect(hasField(flac(), 'Bit depth')).toBe(true);
      expect(hasField(flac(), 'Bitrate')).toBe(false);
    });
  });

  describe('skipping a group', () => {
    const options = rulesOptions([rule(['flac', 'wav'])]);

    it('is offered only with more than one group, counting the files', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'a2.flac'], options });

      expect(document.body.textContent).not.toContain('Skip');

      ReactDOM.unmountComponentAtNode(container);
      await mount({ names: ['a.flac', 'a2.flac', 'b.wav'], options });

      expect(buttonIn(groupWith('.flac'), 'Skip these 2 files')).toBeDefined();
      expect(buttonIn(groupWith('.wav'), 'Skip this file')).toBeDefined();
    });

    it('asks nothing and converts nothing for a skipped group, and bringing it back asks again', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'b.wav'], options });

      expect(submit().textContent).toBe('Convert 2 files');

      const before = askedFor('a.flac').length;

      await press(groupWith('.flac'), 'Skip this file');

      expect(
        groupWith('.flac').querySelector('.conversion-skipped'),
      ).not.toBeNull();
      expect(askedFor('a.flac')).toHaveLength(before);
      expect(submit().textContent).toBe('Convert 1 file');

      await press1(submit());

      expect(conversions()).toEqual([{ ids: ['b.wav'], target: toAiff24 }]);
    });

    it('brings a skipped group back when its way is pressed again', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'b.wav'], options });
      await press(groupWith('.flac'), 'Skip this file');

      expect(pressedIn(groupWith('.flac'))).toEqual(['Skip this file']);

      await press(groupWith('.flac'), 'Your rule');

      expect(
        groupWith('.flac').querySelector('.conversion-skipped'),
      ).toBeNull();
      expect(pressedIn(groupWith('.flac'))).toEqual(['Your rule']);
      expect(lastTarget('a.flac')).toEqual(toAiff24);
      expect(submit().textContent).toBe('Convert 2 files');
    });

    it('keeps its settings as they were, greyed out', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'b.wav'], options });
      await pick(groupWith('.flac'), 'Sample rate', '48 kHz');
      await press(groupWith('.flac'), 'Skip this file');

      expect(
        groupWith('.flac').querySelector('.conversion-skipped'),
      ).not.toBeNull();
      expect(shown(groupWith('.flac'), 'Sample rate')).toBe('48 kHz');
    });

    it('changes no saved choice, neither saving nor forgetting', async () => {
      expect.hasAssertions();

      save({ mp3: { format: 'wav', mode: 'format' } });

      await mount({ names: ['a.flac', 'e.mp3'], options });

      // the box is ticked for the saved choice; skipped, it is not forgotten
      await press(groupWith('.mp3'), 'Skip this file');
      await press1(submit());

      expect(saved()).toEqual({ mp3: { format: 'wav', mode: 'format' } });
      expect(conversions().map(({ ids }) => ids)).toEqual([['a.flac']]);
    });
  });

  describe('choosing for each file', () => {
    const options = rulesOptions([rule(['flac'])]);

    it('is offered only on a group of several files', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'a2.flac', 'b.wav'], options });

      expect(groupWith('.flac').textContent).toContain('Choose for each file');
      expect(groupWith('.wav').textContent).not.toContain(
        'Choose for each file',
      );
    });

    it('gives each file its own item, starting from the group’s choice, and asks for each', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'a2.flac'], options });
      await pick(groupWith('.flac'), 'Sample rate', '48 kHz');

      const whole = { ...toAiff24, sampleRate: 48_000 };

      expect(lastTarget('a.flac', 'a2.flac')).toEqual(whole);

      await tick(document.body, 'conversion-split');
      await settle();

      expect(groups()).toHaveLength(2);
      expect(groups().map((each) => pressedIn(each))).toEqual([
        ['Exact format'],
        ['Exact format'],
      ]);
      expect(lastTarget('a.flac')).toEqual(whole);
      expect(lastTarget('a2.flac')).toEqual(whole);
    });

    it('sends a choice made for one file for that file only', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'a2.flac'], options });
      await tick(document.body, 'conversion-split');
      await settle();
      await pick(groups()[0], 'Format', 'WAV');

      expect(lastTarget('a.flac').format).toBe('wav');
      expect(lastTarget('a2.flac')).toEqual(toAiff24);
      expect(submit().textContent).toBe('Convert 2 files');

      await press1(submit());

      expect(conversions()).toEqual([
        { ids: ['a.flac'], target: { ...toAiff24, format: 'wav' } },
        { ids: ['a2.flac'], target: toAiff24 },
      ]);
    });

    it('puts them back together on the group’s earlier choice when unticked', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'a2.flac'], options });
      await pick(groupWith('.flac'), 'Format', 'WAV');
      await tick(document.body, 'conversion-split');
      await settle();
      await pick(groups()[0], 'Format', 'FLAC');
      await tick(document.body, 'conversion-split');
      await settle();

      expect(groups()).toHaveLength(1);
      expect(shown(groups()[0], 'Format')).toBe('WAV');

      await press1(submit());

      expect(conversions()).toEqual([
        {
          ids: ['a.flac', 'a2.flac'],
          target: { ...toAiff24, format: 'wav' },
        },
      ]);
    });

    it('never saves a single file’s choice, nor offers to', async () => {
      expect.hasAssertions();

      await mount({
        names: ['e.mp3', 'f.mp3'],
        options: rulesOptions([]),
      });
      await press(groupWith('.mp3'), 'Exact format');

      expect(groupWith('.mp3').textContent).toContain(
        'Remember this choice for .mp3 files',
      );

      await tick(document.body, 'conversion-split');
      await settle();

      expect(document.body.textContent).not.toContain('Remember this choice');

      await press1(submit());

      expect(conversions()).toHaveLength(2);
      expect(window.localStorage.getItem(CHOICES_KEY)).toBeNull();
    });
  });

  describe('saving choices', () => {
    it('saves a choice when its box is ticked and Convert is pressed', async () => {
      expect.hasAssertions();

      await mount({ names: ['e.mp3'], options: rulesOptions([]) });
      await press(groupWith('.mp3'), 'Exact format');
      await pick(groupWith('.mp3'), 'Format', 'AAC');

      expect(ticked(groupWith('.mp3'), 'conversion-remember')).toBe(false);

      await tick(groupWith('.mp3'), 'conversion-remember');

      expect(
        groupWith('.mp3').querySelector('.conversion-remember').textContent,
      ).toBe('Remember this choice for .mp3 files');
      // nothing is saved until Convert is pressed
      expect(window.localStorage.getItem(CHOICES_KEY)).toBeNull();

      await press1(submit());

      expect(saved().mp3).toMatchObject({ format: 'aac', mode: 'format' });
    });

    it('saves nothing for a box left unticked', async () => {
      expect.hasAssertions();

      await mount({ names: ['e.mp3'], options: rulesOptions([]) });
      await press(groupWith('.mp3'), 'Exact format');
      await press1(submit());

      expect(conversions()).toHaveLength(1);
      expect(window.localStorage.getItem(CHOICES_KEY)).toBeNull();
    });

    it('forgets a saved choice when its box is unticked and Convert is pressed', async () => {
      expect.hasAssertions();

      save({
        flac: { format: 'flac', mode: 'format' },
        mp3: { format: 'wav', mode: 'format' },
      });

      await mount({ names: ['e.mp3'], options: rulesOptions([]) });

      expect(ticked(groupWith('.mp3'), 'conversion-remember')).toBe(true);

      await tick(groupWith('.mp3'), 'conversion-remember');
      await press1(submit());

      expect(saved()).toEqual({ flac: { format: 'flac', mode: 'format' } });
    });

    it('has no box on a group with a rule, and saves nothing for it', async () => {
      expect.hasAssertions();

      await mount({ options: rulesOptions([rule(['flac'])]) });

      expect(
        groupWith('.flac').querySelector('.conversion-remember'),
      ).toBeNull();
      expect(document.body.textContent).not.toContain('Remember this choice');
    });

    it('saves for every group where the server converts for a device', async () => {
      expect.hasAssertions();

      await mount({
        names: ['a.flac'],
        options: deviceOptions('serato-dj-pro'),
      });

      expect(groupWith('.flac').textContent).toContain(
        'Remember this choice for .flac files',
      );

      await tick(groupWith('.flac'), 'conversion-remember');
      await press1(submit());

      expect(saved().flac).toEqual({
        mode: 'device',
        profile: 'serato-dj-pro',
      });
    });

    it('saves or forgets nothing on Cancel', async () => {
      expect.hasAssertions();

      const onClose = jest.fn();

      save({ flac: { format: 'flac', mode: 'format' } });

      await mount({
        names: ['e.mp3', 'a.flac'],
        onClose,
        options: rulesOptions([]),
      });
      await press(groupWith('.mp3'), 'Exact format');
      await tick(groupWith('.mp3'), 'conversion-remember');
      // the saved FLAC choice is unticked, to be forgotten on Convert
      await tick(groupWith('.flac'), 'conversion-remember');
      await press1(cancel());

      expect(onClose).toHaveBeenCalledTimes(1);
      expect(conversions()).toEqual([]);
      expect(saved()).toEqual({ flac: { format: 'flac', mode: 'format' } });
    });
  });

  describe('the Convert button', () => {
    const options = rulesOptions([rule(['flac', 'wav'])]);

    it('says Checking files, disabled, while a group’s answer is awaited', async () => {
      expect.hasAssertions();

      await mount({
        answer: neverAnswering,
        options,
      });

      expect(submit().textContent).toBe('Checking files');
      expect(submit().disabled).toBe(true);
    });

    it('says Nothing to convert, disabled, where every file is refused', async () => {
      expect.hasAssertions();

      await mount({
        answer: refused('no way to meet it'),
        options,
      });

      expect(submit().textContent).toBe('Nothing to convert');
      expect(submit().disabled).toBe(true);
    });

    it('counts the files the server would convert, not the files shown', async () => {
      expect.hasAssertions();

      await mount({
        answer: refused('no way to meet it', ['a2.flac']),
        names: ['a.flac', 'a2.flac', 'b.wav'],
        options,
      });

      expect(submit().textContent).toBe('Convert 2 files');
    });

    it('sends one request per group, with only the ids its preview converts and its own target', async () => {
      expect.hasAssertions();

      await mount({
        answer: refused('no way to meet it', ['a2.flac']),
        names: ['a.flac', 'a2.flac', 'b.wav'],
        options,
      });
      await press(groupWith('.wav'), 'Exact format');
      await pick(groupWith('.wav'), 'Format', 'FLAC');
      await press1(submit());

      expect(conversions()).toEqual([
        { ids: ['a.flac'], target: toAiff24 },
        {
          ids: ['b.wav'],
          target: { ...toAiff24, format: 'flac' },
        },
      ]);
    });

    it('sends nothing for a group that converts nothing', async () => {
      expect.hasAssertions();

      await mount({ names: ['a.flac', 'e.mp3'], options });
      await press1(submit());

      expect(conversions()).toEqual([{ ids: ['a.flac'], target: toAiff24 }]);
    });

    it('shows a failed preview’s error in its group, and converts nothing there', async () => {
      expect.hasAssertions();

      await mount({
        answer: failing('The target is not one the server meets'),
        options,
      });

      expect(
        groupWith('.flac').querySelector('.conversion-failed').textContent,
      ).toBe('The target is not one the server meets');
      expect(submit().textContent).toBe('Nothing to convert');
      expect(submit().disabled).toBe(true);
    });

    it('shows a failed conversion as a toast, keeps the dialog open and the button usable', async () => {
      expect.hasAssertions();

      const onClose = jest.fn();

      await mount({
        convert: () => Promise.reject(new Error('The disk is full')),
        onClose,
        options,
      });
      await press1(submit());

      expect(toast.error).toHaveBeenCalledWith('The disk is full');
      expect(onClose).not.toHaveBeenCalled();
      expect(submit().disabled).toBe(false);
      expect(submit().textContent).toBe('Convert 1 file');
    });

    it('closes with a toast naming what was queued when it succeeds', async () => {
      expect.hasAssertions();

      const onClose = jest.fn();

      await mount({
        names: ['a.flac', 'a2.flac', 'b.wav'],
        onClose,
        options,
      });
      await press1(submit());

      expect(toast.success).toHaveBeenCalledWith(
        'Converting 3 files, one at a time',
      );
      expect(onClose).toHaveBeenCalledTimes(1);
    });

    it('warns, with the first reason, when the server refuses some', async () => {
      expect.hasAssertions();

      const onClose = jest.fn();

      await mount({
        convert: (ids) => ({
          queued: ids.slice(1),
          refused: [{ id: ids[0], reason: 'the file is gone' }],
        }),
        names: ['a.flac', 'a2.flac'],
        onClose,
        options,
      });
      await press1(submit());

      expect(toast.warning).toHaveBeenCalledWith(
        'Converting 1 file; 1 file refused: the file is gone',
      );
      expect(onClose).toHaveBeenCalledTimes(1);
    });
  });

  describe('before and after', () => {
    it('shows each file by what the server says: the copy named, changes marked, the left and the refused with why', async () => {
      expect.hasAssertions();

      await mount({
        answer: refused('a rate the format has only above the file’s', [
          'b.wav',
        ]),
        names: ['a.flac', 'b.wav', 'e.mp3'],
        options: rulesOptions([rule(['flac', 'wav'])]),
      });

      // converted: the copy's name, and only what changes marked
      expect(
        after('a.flac').querySelector('.conversion-name').textContent,
      ).toBe('a.aiff');
      expect(after('a.flac').querySelector('.conversion-name').title).toBe(
        'a.aiff',
      );
      expect(
        [...after('a.flac').querySelectorAll('.conversion-changed')].map(
          (each) => each.textContent,
        ),
      ).toEqual(['AIFF']);
      expect(part('a.flac', 'conversion-sr').textContent).toBe(
        'FLAC, lossless, 24-bit, 96 kHz, becomes AIFF, lossless, 24-bit, 96 kHz, as a.aiff',
      );

      // refused: the source alone, with the reason
      expect(after('b.wav').textContent).toBe('Not converted');
      expect(part('b.wav', 'conversion-reason').textContent).toBe(
        'a rate the format has only above the file’s',
      );
      expect(part('b.wav', 'conversion-sr').textContent).toBe(
        'WAV, lossless, 24-bit, 48 kHz, not converted: a rate the format has only above the file’s',
      );

      // left, by no rule
      expect(after('e.mp3').textContent).toBe('Left as it is');
      expect(part('e.mp3', 'conversion-reason').textContent).toBe(
        'no rule converts MP3',
      );
      expect(part('e.mp3', 'conversion-sr').textContent).toBe(
        'MP3, lossy, 320 kbps, 44.1 kHz, left as it is: no rule converts MP3',
      );
    });

    it('says a file chosen to be converted but left by the server was left, with its reason', async () => {
      expect.hasAssertions();

      await mount({
        answer: left('it is already AIFF, lossless, 24-bit, 96 kHz'),
        options: rulesOptions([rule(['flac'])]),
      });

      expect(
        rowOf('a.flac').querySelector('.conversion-after').textContent,
      ).toBe('Left as it is');
      expect(
        rowOf('a.flac').querySelector('.conversion-reason').textContent,
      ).toBe('it is already AIFF, lossless, 24-bit, 96 kHz');
    });

    it('shows the before as the file’s own name and audio, and hides the drawn pair from a screen reader', async () => {
      expect.hasAssertions();

      await mount({ options: rulesOptions([rule(['flac'])]) });

      const before = rowOf('a.flac').querySelector('.conversion-before');

      expect(before.textContent).toBe('a.flacFLAClossless24-bit, 96 kHz');
      expect(
        rowOf('a.flac')
          .querySelector('.conversion-before-after')
          .getAttribute('aria-hidden'),
      ).toBe('true');
    });
  });

  describe('a file converted before', () => {
    // a FLAC a conversion replaced with an AIFF: the dialog is given the row
    const replaced = {
      conversionHistory: [
        {
          at: '2026-12-01T10:00:00Z',
          from: { format: 'flac', lossless: true, name: 'r.flac' },
          target: { chosen: 'format', format: 'aiff' },
          to: { format: 'aiff', lossless: true, name: 'r.aiff' },
        },
      ],
      direction: 'Download',
      filename: '@@peer\\Album\\r.flac',
      id: 'r.aiff',
      localFilename: '/downloads/Album/r.aiff',
      state: 'Completed, Succeeded',
    };

    const sources = {
      ...SOURCES,
      'r.aiff': {
        bitDepth: 24,
        format: 'aiff',
        lossless: true,
        sampleRate: 48_000,
      },
    };

    it('groups it by the type it is now and says, in its before box, that the original is gone', async () => {
      expect.hasAssertions();

      await mount({
        options: rulesOptions([rule(['flac'])]),
        rows: [replaced, ...rowsOf(['a.flac'])],
        sources,
      });

      expect(groupWith('.aiff')).toBeDefined();
      expect(
        groupWith('.flac').querySelector('.conversion-count').textContent,
      ).toBe('1 file');

      const before = rowOf('r.aiff').querySelector('.conversion-before');

      expect(before.textContent).toContain(
        'Converted before; the original download is gone',
      );
      expect(
        rowOf('r.aiff').querySelector('.conversion-sr').textContent,
      ).toContain('Converted before; the original download is gone');
      expect(
        rowOf('a.flac').querySelector('.conversion-converted-before'),
      ).toBeNull();
    });
  });
});

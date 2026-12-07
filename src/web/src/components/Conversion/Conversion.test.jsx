import api from '../../lib/api';
import {
  ChoiceForm,
  ConvertButton,
  ConvertDialog,
  convertLabel,
  PreviewRow,
  RuleNote,
  SourceAndCopy,
} from './Conversion';
import React from 'react';
import ReactDOM from 'react-dom';
import { renderToStaticMarkup } from 'react-dom/server';
import { act } from 'react-dom/test-utils';

jest.mock('../../lib/api', () => ({
  get: jest.fn(),
  post: jest.fn(),
}));

const noop = () => {};

// the browser's answer to whether it has CSS anchor positioning, which
// jsdom, with no layout, has no say in: CSS.supports stubbed for a test
const original = Object.getOwnPropertyDescriptor(window, 'CSS');

const stubAnchoring = (supported) => {
  const supports = jest.fn(() => supported);

  Object.defineProperty(window, 'CSS', {
    configurable: true,
    value: { supports },
    writable: true,
  });

  return supports;
};

const restoreAnchoring = () => {
  if (original) Object.defineProperty(window, 'CSS', original);
  else delete window.CSS;
};

const PROFILES = [
  {
    brand: 'Pioneer DJ',
    label: 'Pioneer DJ XDJ-RX2',
    model: 'XDJ-RX2',
    name: 'pioneer-xdj-rx2',
  },
  {
    brand: 'Software',
    label: 'Serato DJ Pro',
    model: 'Serato DJ Pro',
    name: 'serato-dj-pro',
  },
];

const form = (choice, profiles = PROFILES) =>
  renderToStaticMarkup(
    <ChoiceForm
      choice={choice}
      onChoice={noop}
      onMode={noop}
      profiles={profiles}
    />,
  );

// the first group of an open dialog, and the format its Format select shows
const group = () => document.querySelector('.conversion-group');
const shownFormat = () =>
  group().querySelector('[aria-label="Format"] .divider.text').textContent;

describe('ChoiceForm', () => {
  it('offers no rate or depth above what the files have, a copy never being raised', () => {
    expect.hasAssertions();

    const html = renderToStaticMarkup(
      <ChoiceForm
        ceilings={{
          bitDepth: 24,
          bitrate: null,
          same: { bitDepth: 24, sampleRate: 44_100 },
          sampleRate: 44_100,
        }}
        choice={{
          bitDepth: null,
          bitrate: null,
          format: 'flac',
          mode: 'format',
          sampleRate: 96_000,
        }}
        onChoice={noop}
        onMode={noop}
        profiles={PROFILES}
      />,
    );

    // the one rate every file has is "the source's", as one option
    expect(html).toContain('44.1 kHz (unchanged)');
    expect(html).not.toContain('>Same as the source<');
    expect(html).not.toContain('96 kHz');
    expect(html).not.toContain('48 kHz');
    expect(html).toContain('24-bit (unchanged)');
  });

  it('offers lossy files only the lossy formats: a lossy file never becomes lossless', () => {
    expect.hasAssertions();

    const choice = {
      bitDepth: null,
      bitrate: 320,
      format: 'mp3',
      mode: 'format',
      sampleRate: null,
    };
    const lossy = renderToStaticMarkup(
      <ChoiceForm
        choice={choice}
        lossySource
        onChoice={noop}
        onMode={noop}
        profiles={PROFILES}
      />,
    );

    expect(lossy).toContain('>MP3<');
    expect(lossy).toContain('>AAC<');
    expect(lossy).not.toContain('>AIFF<');
    expect(lossy).not.toContain('>FLAC<');
    expect(form(choice)).toContain('>AIFF<');
  });

  it('offers a lossless format its rate and depth, each defaulting to the source', () => {
    expect.hasAssertions();

    const html = form({
      bitDepth: null,
      bitrate: null,
      format: 'aiff',
      mode: 'format',
      sampleRate: null,
    });

    expect(html).toContain('Exact format');
    expect(html).toContain('aria-label="Format"');
    expect(html).toContain('aria-label="Sample rate"');
    expect(html).toContain('aria-label="Bit depth"');
    // each field says what it chooses above it, and its options are short
    expect(html).toContain('>Sample rate<');
    expect(html).toContain('>Bit depth<');
    expect(html).toContain('Same as the source');
    expect(html).not.toContain('Same rate as the source');
    expect(html).not.toContain('aria-label="Bitrate"');
  });

  it('says which way of choosing is in use, to a screen reader as well', () => {
    expect.hasAssertions();

    const html = form({
      bitDepth: null,
      bitrate: null,
      format: 'aiff',
      mode: 'format',
      sampleRate: null,
    });

    // titled as the selects are
    expect(html).toContain('>Convert to<');
    expect(html).toContain('aria-label="Convert to"');
    expect(html).toMatch(/aria-pressed="true"[^>]*>Exact format</u);
    expect(html).toMatch(/aria-pressed="false"[^>]*>Compatible with</u);
  });

  it('offers a lossy format a bitrate instead of a depth', () => {
    expect.hasAssertions();

    const html = form({
      bitDepth: null,
      bitrate: 256,
      format: 'mp3',
      mode: 'format',
      sampleRate: 44_100,
    });

    expect(html).toContain('aria-label="Bitrate"');
    expect(html).toContain('256 kbps');
    expect(html).toContain('44.1 kHz');
    // that no copy is raised above its source is said once, in Settings
    expect(html).not.toContain('if lower');
    expect(html).not.toContain('aria-label="Bit depth"');
  });

  it('has no Leave button, and for files left by no rule shows no settings and neither way pressed', () => {
    expect.hasAssertions();

    const html = form({ mode: 'leave' });

    expect(html).not.toContain('Leave as it is');
    expect(html).not.toContain('aria-pressed="true"');
    expect(html).not.toContain('aria-label="Format"');
    expect(html).not.toContain('aria-label="Device"');
  });

  it('greys a skipped group out, its settings kept as they were', () => {
    expect.hasAssertions();

    const html = renderToStaticMarkup(
      <ChoiceForm
        choice={{
          bitDepth: null,
          bitrate: null,
          format: 'flac',
          mode: 'format',
          sampleRate: null,
        }}
        disabled
        onChoice={noop}
        onMode={noop}
        profiles={PROFILES}
      />,
    );

    expect(html).toContain('conversion-skipped');
    expect(html).toContain('aria-disabled="true"');
    expect(html).toContain('FLAC');
  });

  it('offers 32 bits for AIFF and WAV, which the server writes, and not for FLAC', () => {
    expect.hasAssertions();

    const choice = {
      bitDepth: 32,
      bitrate: null,
      format: 'wav',
      mode: 'format',
      sampleRate: null,
    };

    expect(form(choice)).toContain('32-bit');
    expect(form({ ...choice, bitDepth: null, format: 'flac' })).not.toContain(
      '32-bit',
    );
  });

  it('offers the devices by name, and none when there are no profiles', () => {
    expect.hasAssertions();

    const device = form({ mode: 'device', profile: 'serato-dj-pro' });

    expect(device).toContain('aria-label="Device"');
    expect(device).toContain('Serato DJ Pro');
    expect(device).not.toContain('aria-label="Format"');
    expect(
      form(
        {
          bitDepth: null,
          bitrate: null,
          format: 'aiff',
          mode: 'format',
          sampleRate: null,
        },
        [],
      ),
    ).toMatch(/<button[^>]*disabled[^>]*>Compatible with<\/button>/u);
  });
});

// a Device menu entry as the menu shows it, a heading marked as one
const shownAs = (each) =>
  each.classList.contains('conversion-menu-heading')
    ? `# ${each.textContent}`
    : each.textContent;

describe('the Device menu', () => {
  // as the server lists them: by label
  const devices = [
    ['AlphaTheta', 'XDJ-AZ', 'hardware'],
    ['Denon DJ', 'SC6000, SC LIVE, PRIME (Engine OS)', 'hardware'],
    ['Pioneer DJ', 'CDJ-3000', 'hardware'],
    ['Pioneer DJ', 'XDJ-RX', 'hardware'],
    ['Software', 'rekordbox', 'software'],
    ['Software', 'Serato DJ Pro', 'software'],
    ['Pioneer DJ', 'CDJ-2000', 'hardware'],
  ].map(([brand, model, kind]) => ({
    brand,
    kind,
    label: kind === 'software' ? model : `${brand} ${model}`,
    model,
    name: `${brand}-${model}`.toLowerCase().replaceAll(/[^a-z\d]+/gu, '-'),
  }));

  let container;

  const draw = (profile, onChoice = noop) =>
    act(() => {
      ReactDOM.render(
        <ChoiceForm
          choice={{ mode: 'device', profile }}
          onChoice={onChoice}
          onMode={noop}
          profiles={devices}
        />,
        container,
      );
    });

  const select = () => container.querySelector('[aria-label="Device"]');
  const entries = () => [...select().querySelectorAll('.menu > .item')];
  const headings = () =>
    entries().filter((each) =>
      each.classList.contains('conversion-menu-heading'),
    );

  const highlighted = () => select().querySelector('.selected.item');
  const field = () => container.querySelector('.conversion-field');

  // opens the menu with the field at these edges in the window
  // the select drawn at a place in the window (a field measures its select)
  const placeAt = (top, bottom) => {
    select().getBoundingClientRect = () => ({
      bottom,
      left: 40,
      top,
      width: 300,
    });
  };

  const openAt = (top, bottom) => {
    placeAt(top, bottom);
    act(() => {
      select().click();
    });
  };

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('heads each brand, A to Z with Software last, and lists its devices under it by model', () => {
    expect.hasAssertions();

    draw('pioneer-dj-xdj-rx');

    expect(headings().map((each) => each.textContent)).toEqual([
      'AlphaTheta',
      'Denon DJ',
      'Pioneer DJ',
      'Software',
    ]);
    expect(entries().map(shownAs)).toEqual([
      '# AlphaTheta',
      'XDJ-AZ',
      '# Denon DJ',
      'SC6000, SC LIVE, PRIME (Engine OS)',
      '# Pioneer DJ',
      'CDJ-2000',
      'CDJ-3000',
      'XDJ-RX',
      '# Software',
      'rekordbox',
      'Serato DJ Pro',
    ]);

    // each device is indented, and a screen reader hears its brand with it
    const cdj = entries().find((each) => each.textContent === 'CDJ-3000');
    expect(cdj.classList.contains('conversion-menu-device')).toBe(true);
    expect(cdj.getAttribute('role')).toBe('option');
    expect(cdj.getAttribute('aria-label')).toBe('Pioneer DJ, CDJ-3000');
    expect(
      entries()
        .find((each) => each.textContent === 'rekordbox')
        .getAttribute('aria-label'),
    ).toBe('Software, rekordbox');
  });

  it('shows the chosen device by its full label while closed', () => {
    expect.hasAssertions();

    draw('pioneer-dj-xdj-rx');

    expect(select().querySelector('.divider.text').textContent).toBe(
      'Pioneer DJ XDJ-RX',
    );
  });

  it('sets the profile when a device is chosen, and nothing when a heading is', () => {
    expect.hasAssertions();

    const onChoice = jest.fn();
    draw('pioneer-dj-xdj-rx', onChoice);

    const heading = headings().find(
      (each) => each.textContent === 'Pioneer DJ',
    );

    // a heading is no option, to Semantic or to a screen reader
    expect(heading.classList.contains('disabled')).toBe(true);
    expect(heading.getAttribute('role')).toBe('presentation');
    expect(heading.getAttribute('aria-hidden')).toBe('true');

    act(() => {
      select().click();
    });
    act(() => {
      heading.click();
    });

    expect(onChoice).not.toHaveBeenCalled();

    act(() => {
      entries()
        .find((each) => each.textContent === 'CDJ-3000')
        .click();
    });

    expect(onChoice).toHaveBeenCalledTimes(1);
    expect(onChoice).toHaveBeenCalledWith({
      mode: 'device',
      profile: 'pioneer-dj-cdj-3000',
    });
  });

  it('passes over the headings when the arrow keys move through it', () => {
    expect.hasAssertions();

    draw('pioneer-dj-cdj-3000');

    act(() => {
      select().click();
    });

    const press = (key) =>
      act(() => {
        select().dispatchEvent(
          new KeyboardEvent('keydown', { bubbles: true, key }),
        );
      });

    expect(highlighted().textContent).toBe('CDJ-3000');

    press('ArrowDown');
    expect(highlighted().textContent).toBe('XDJ-RX');

    // over the Software heading, to its first device
    press('ArrowDown');
    expect(highlighted().textContent).toBe('rekordbox');

    // and back over it
    press('ArrowUp');
    expect(highlighted().textContent).toBe('XDJ-RX');
  });

  it('without anchor positioning, opens toward the side of the window with more room, and may use all of it', () => {
    expect.hasAssertions();

    const supports = stubAnchoring(false);
    const height = window.innerHeight;

    draw('pioneer-dj-xdj-rx');

    expect(supports).toHaveBeenCalledWith('anchor-name: --a');
    expect(field().classList.contains('conversion-field-anchored')).toBe(false);

    try {
      window.innerHeight = 1_100;

      // 700 above and 348 below: upward, as tall as the room above, though
      // Semantic's own menu height (16rem) would fit below
      openAt(712, 740);
      expect(select().classList.contains('upward')).toBe(true);
      // 4px off the select, fixed against the window: its bottom edge 4px
      // above the select's top
      expect(field().style.getPropertyValue('--conversion-menu-room')).toBe(
        '696px',
      );
      expect(field().style.getPropertyValue('--conversion-menu-bottom')).toBe(
        '392px',
      );
      expect(field().style.getPropertyValue('--conversion-menu-left')).toBe(
        '40px',
      );
      expect(field().style.getPropertyValue('--conversion-menu-width')).toBe(
        '300px',
      );

      act(() => {
        select().click();
      });

      // 288 above and 700 below: downward, as tall as the room below
      openAt(300, 388);
      expect(select().classList.contains('upward')).toBe(false);
      expect(field().style.getPropertyValue('--conversion-menu-room')).toBe(
        '696px',
      );
      expect(field().style.getPropertyValue('--conversion-menu-top')).toBe(
        '392px',
      );
    } finally {
      window.innerHeight = height;
      restoreAnchoring();
    }
  });

  it('without anchor positioning, turns to face up as a scroll brings its select near the bottom', () => {
    expect.hasAssertions();

    stubAnchoring(false);
    const height = window.innerHeight;
    const frame = window.requestAnimationFrame;
    // a frame at once, as the scroll's placing waits for one
    window.requestAnimationFrame = (callback) => {
      callback();
      return 0;
    };

    draw('pioneer-dj-xdj-rx');

    try {
      window.innerHeight = 1_100;
      openAt(300, 388);

      expect(select().classList.contains('upward')).toBe(false);

      // the content scrolls, and the open menu's select is now near the bottom
      placeAt(712, 740);
      act(() => {
        document
          .querySelector('.conversion-field')
          .dispatchEvent(new Event('scroll'));
      });

      expect(select().classList.contains('upward')).toBe(true);
      expect(field().style.getPropertyValue('--conversion-menu-bottom')).toBe(
        '392px',
      );
    } finally {
      window.innerHeight = height;
      window.requestAnimationFrame = frame;
      restoreAnchoring();
    }
  });

  it('with anchor positioning, leaves the side and height to the browser and measures nothing', () => {
    expect.hasAssertions();

    stubAnchoring(true);

    try {
      draw('pioneer-dj-xdj-rx');

      const measured = jest.fn(() => ({ bottom: 740, top: 712 }));
      field().getBoundingClientRect = measured;

      // the select's anchor name, and the menu's entries: 7 devices and 4
      // headings
      expect(field().classList.contains('conversion-field-anchored')).toBe(
        true,
      );
      expect(field().style.getPropertyValue('--conversion-anchor')).toMatch(
        /^--conversion-menu-\d+$/u,
      );
      expect(field().style.getPropertyValue('--conversion-menu-entries')).toBe(
        '11',
      );

      act(() => {
        select().click();
      });

      expect(select().classList.contains('active')).toBe(true);
      expect(measured).not.toHaveBeenCalled();
      expect(select().classList.contains('upward')).toBe(false);
      expect(field().style.getPropertyValue('--conversion-menu-room')).toBe('');
    } finally {
      restoreAnchoring();
    }
  });
});

/*
 * The pieces drawn on their own, with react-dom/server: the dialog around them
 * is a Semantic Modal, which renders through a portal and draws nothing here.
 */
const flac = {
  bitDepth: 24,
  description: 'FLAC, lossless, 24-bit, 96 kHz',
  format: 'flac',
  lossless: true,
  sampleRate: 96_000,
};

const aiff = {
  bitDepth: 24,
  description: 'AIFF, lossless, 24-bit, 48 kHz',
  format: 'aiff',
  lossless: true,
  sampleRate: 48_000,
};

const mp3 = {
  bitrate: 128,
  description: 'MP3, lossy, 128 kbps, 44.1 kHz',
  format: 'mp3',
  lossless: false,
  sampleRate: 44_100,
};

const labels = (html) =>
  [...html.matchAll(/conversion-quality conversion-(lossless|lossy)/gu)].map(
    (match) => match[1],
  );

// the words a markup shows, without its tags
const text = (html) => html.replaceAll(/<[^>]+>/gu, '');

const inList = (row) => renderToStaticMarkup(<ul>{row}</ul>);

// a part of a preview row, by its class
const part = (html, name) => {
  const element = document.createElement('div');

  element.innerHTML = html;

  return element.querySelector(`.${name}`);
};

describe('SourceAndCopy', () => {
  it('labels the source and the copy, each beside its format', () => {
    expect.hasAssertions();

    const html = renderToStaticMarkup(
      <SourceAndCopy
        copy={aiff}
        source={flac}
      />,
    );

    expect(labels(html)).toEqual(['lossless', 'lossless']);
    expect(text(html)).toContain('FLAC');
    expect(text(html)).toContain('24-bit, 96 kHz');
    expect(text(html)).toContain('AIFF');
    expect(text(html)).toContain('24-bit, 48 kHz');
    // the arrow is drawn, not said
    expect(html).toMatch(/aria-hidden="true"[^>]*conversion-arrow/u);
  });

  it('never draws a copy of a lossy file as lossless, even if told it is', () => {
    expect.hasAssertions();

    const html = renderToStaticMarkup(
      <SourceAndCopy
        copy={aiff}
        source={mp3}
      />,
    );

    expect(labels(html)).toEqual(['lossy', 'lossy']);
    // and a lossy line shows a bitrate, never a depth that would read as one
    expect(text(html)).toContain('128 kbps, 44.1 kHz');
    expect(html).not.toContain('24-bit');
  });
});

describe('sizes', () => {
  // five minutes of stereo: the source's own size, and what the copy's is
  // estimated from
  const sized = {
    ...flac,
    channels: 2,
    duration: 300,
    size: 180 * 1_024 * 1_024,
  };
  const planned = { ...aiff, channels: 2, duration: 300 };
  const answer = {
    copy: planned,
    copyName: '01 Track.aiff',
    id: 'a',
    outcome: 'convert',
    reason: 'Pioneer DJ XDJ-RX2 does not play FLAC',
    source: sized,
  };

  it('shows the source size before and an estimate of the copy after', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={answer}
        name="01 Track.flac"
      />,
    );
    const sizes = (side) =>
      [...part(html, side).querySelectorAll('.conversion-bytes')].map(
        (element) => element.textContent,
      );

    expect(sizes('conversion-before')).toEqual(['180 MB']);
    // 300 s x 48 kHz x 2 channels x 3 bytes, marked as an estimate
    expect(sizes('conversion-after')).toEqual(['about 82.4 MB']);
    expect(part(html, 'conversion-sr').textContent).toBe(
      'FLAC, lossless, 24-bit, 96 kHz, 180 MB, becomes AIFF, lossless, 24-bit, 48 kHz, about 82.4 MB, as 01 Track.aiff',
    );
  });

  it('shows no estimate for a FLAC made of an AIFF, in the dialog or a tooltip', () => {
    expect.hasAssertions();

    // an AIFF as a source, and the FLAC planned of it
    const source = { ...planned, size: 86_400_054 };
    const copy = {
      bitDepth: 24,
      channels: 2,
      description: 'FLAC, lossless, 24-bit, 48 kHz',
      duration: 300,
      format: 'flac',
      lossless: true,
      sampleRate: 48_000,
    };
    const bytes = (markup, side) =>
      [...part(markup, side).querySelectorAll('.conversion-bytes')].map(
        (element) => element.textContent,
      );
    const html = inList(
      <PreviewRow
        answer={{ ...answer, copy, copyName: '01 Track.flac', source }}
        name="01 Track.aiff"
      />,
    );

    expect(bytes(html, 'conversion-before')).toEqual(['82.4 MB']);
    expect(bytes(html, 'conversion-after')).toEqual([]);
    expect(html).not.toContain('about');
    expect(html).not.toContain('NaN');
    expect(part(html, 'conversion-sr').textContent).toBe(
      'AIFF, lossless, 24-bit, 48 kHz, 82.4 MB, becomes FLAC, lossless, 24-bit, 48 kHz, as 01 Track.flac',
    );

    const pair = (made) =>
      bytes(
        renderToStaticMarkup(
          <SourceAndCopy
            copy={made}
            source={source}
          />,
        ),
        'conversion-pair',
      );

    // a row's tooltip: the source's size only, then the copy's real one
    expect(pair(copy)).toEqual(['82.4 MB']);
    expect(pair({ ...copy, size: 52_428_800 })).toEqual(['82.4 MB', '50 MB']);
  });

  it('shows only the source size of a file that is left', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={{
          copy: null,
          id: 'a',
          outcome: 'leave',
          reason: 'it plays it as it is',
          source: sized,
        }}
        name="01 Track.flac"
      />,
    );

    expect(part(html, 'conversion-before').textContent).toContain('180 MB');
    expect(part(html, 'conversion-after').textContent).toBe('Left as it is');
  });

  it('shows no size where the server sends none', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={{ ...answer, copy: aiff, source: flac }}
        name="01 Track.flac"
      />,
    );

    expect(html).not.toContain('conversion-bytes');
  });

  it('shows the real size of a copy once it is made, in a row tooltip', () => {
    expect.hasAssertions();

    const sizes = (copy) =>
      [
        ...part(
          renderToStaticMarkup(
            <SourceAndCopy
              copy={copy}
              source={sized}
            />,
          ),
          'conversion-pair',
        ).querySelectorAll('.conversion-bytes'),
      ].map((element) => element.textContent);

    // while it converts: an estimate
    expect(sizes(planned)).toEqual(['180 MB', 'about 82.4 MB']);
    // once made: what the server read of the copy
    expect(sizes({ ...planned, size: 86_400_512 })).toEqual([
      '180 MB',
      '82.4 MB',
    ]);
  });
});

describe('PreviewRow', () => {
  const converted = {
    copy: aiff,
    id: 'a',
    outcome: 'convert',
    reason: 'Pioneer DJ XDJ-RX2 does not play FLAC',
    source: flac,
  };

  it('shows the source before and the copy after, side by side', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={converted}
        name="01 Track.flac"
      />,
    );
    const before = part(html, 'conversion-before');
    const after = part(html, 'conversion-after');

    expect(html).toContain('01 Track.flac');
    expect(before.textContent).toBe('01 Track.flacFLAClossless24-bit, 96 kHz');
    // no name from the server: the copy is named as a new file
    expect(after.textContent).toBe('New fileAIFFlossless24-bit, 48 kHz');
    expect(labels(html)).toEqual(['lossless', 'lossless']);
    expect(text(html)).toContain('Pioneer DJ XDJ-RX2 does not play FLAC');
  });

  it('marks what the copy changes, and nothing it keeps', () => {
    expect.hasAssertions();

    const after = part(
      inList(
        <PreviewRow
          answer={converted}
          name="01 Track.flac"
        />,
      ),
      'conversion-after',
    );

    expect(
      [...after.querySelectorAll('.conversion-changed')].map(
        (element) => element.textContent,
      ),
    ).toEqual(['AIFF', '48 kHz']);
  });

  it('gives a screen reader the pair as one sentence, before then after', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={converted}
        name="01 Track.flac"
      />,
    );

    expect(part(html, 'conversion-sr').textContent).toBe(
      'FLAC, lossless, 24-bit, 96 kHz, becomes AIFF, lossless, 24-bit, 48 kHz',
    );
    // what is drawn is hidden from it, so it is not read twice
    expect(
      part(html, 'conversion-before-after').getAttribute('aria-hidden'),
    ).toBe('true');
  });

  it('shows a file left as it is, with the reason, where its copy would be', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={{
          copy: null,
          id: 'c',
          outcome: 'leave',
          reason: 'it is already AIFF, lossless, 24-bit, 48 kHz',
          source: aiff,
        }}
        name="03 Track.aiff"
      />,
    );

    expect(part(html, 'conversion-after').textContent).toBe('Left as it is');
    expect(part(html, 'conversion-reason').textContent).toBe(
      'it is already AIFF, lossless, 24-bit, 48 kHz',
    );
    expect(part(html, 'conversion-sr').textContent).toBe(
      'AIFF, lossless, 24-bit, 48 kHz, left as it is: it is already AIFF, lossless, 24-bit, 48 kHz',
    );
  });

  it('shows a refusal with the source alone and the reason', () => {
    expect.hasAssertions();

    const html = inList(
      <PreviewRow
        answer={{
          copy: null,
          id: 'b',
          outcome: 'refuse',
          reason:
            'MP3 is lossy, and a FLAC made from it would pass for lossless',
          source: mp3,
        }}
        name="02 Track.mp3"
      />,
    );

    expect(labels(html)).toEqual(['lossy']);
    expect(part(html, 'conversion-after').textContent).toBe('Not converted');
    expect(part(html, 'conversion-reason').textContent).toBe(
      'MP3 is lossy, and a FLAC made from it would pass for lossless',
    );
  });

  it('shows a long name whole on hover, since it may be cut short', () => {
    expect.hasAssertions();

    const name = `${'A very long track name '.repeat(6)}.flac`;
    const shown = part(
      inList(
        <PreviewRow
          answer={converted}
          name={name}
        />,
      ),
      'conversion-name',
    );

    expect(shown.getAttribute('title')).toBe(name);
  });

  it('says Skipped, with no reason under it, in a skipped group', () => {
    expect.hasAssertions();

    const html = renderToStaticMarkup(
      <ul>
        <PreviewRow
          answer={{ copy: null, id: 'a', outcome: 'leave', reason: 'skipped' }}
          name="Track.aiff"
          skipped
        />
      </ul>,
    );

    // shown: Skipped in the after box, and no reason line
    expect(part(html, 'conversion-after').textContent).toBe('Skipped');
    expect(html).not.toContain('conversion-reason');
  });

  it('names the copy in the after box, as the server would name it', () => {
    expect.hasAssertions();

    const html = renderToStaticMarkup(
      <ul>
        <PreviewRow
          answer={{ ...converted, copyName: 'Track.flac' }}
          name="Track.aiff"
        />
      </ul>,
    );

    expect(html).toContain('title="Track.aiff"');
    expect(html).toContain('title="Track.flac"');
    expect(html).toContain(', as Track.flac');
  });
});

describe('ConvertButton', () => {
  it('is offered only for a selection with something it can convert', () => {
    expect.hasAssertions();

    const finished = {
      direction: 'Download',
      filename: '@@peer\\Album\\01.flac',
      id: 'a',
      localFilename: '/downloads/Album/01.flac',
      state: 'Completed, Succeeded',
    };

    expect(
      renderToStaticMarkup(
        <ConvertButton
          onConvertRequested={noop}
          rows={[finished]}
        />,
      ),
    ).toContain('Convert');
    expect(
      renderToStaticMarkup(
        <ConvertButton
          onConvertRequested={noop}
          rows={[{ ...finished, state: 'InProgress' }]}
        />,
      ),
    ).toBe('');
  });
});

describe('RuleNote', () => {
  const rule = { bitDepth: 24, bitrate: null, format: 'aiff', from: ['flac'] };
  const byRule = {
    bitDepth: 24,
    bitrate: 320,
    format: 'aiff',
    mode: 'format',
    sampleRate: null,
  };
  const note = (props) => text(renderToStaticMarkup(<RuleNote {...props} />));

  it('says at the group head where its choice comes from', () => {
    expect.hasAssertions();

    // with a rule, the pressed way says it: no note
    expect(note({ choice: byRule, rule, rules: true, type: 'flac' })).toBe('');
    // a type with no rule needs no words, unless it started from a saved choice
    expect(note({ choice: byRule, rules: true, type: 'alac' })).toBe('');
    expect(
      note({ choice: byRule, rules: true, saved: true, type: 'alac' }),
    ).toBe('Your saved choice');
    expect(
      note({ choice: byRule, rules: false, saved: true, type: 'flac' }),
    ).toBe('Your saved choice');
    // nothing to say: no rules, nothing saved
    expect(note({ choice: byRule, rules: false, type: 'flac' })).toBe('');
  });

  it('no longer repeats that nothing is raised, which Settings says once', () => {
    expect.hasAssertions();

    const said = note({ choice: byRule, rule, rules: true, type: 'flac' });

    expect(said).not.toContain('higher sample rate');
    expect(said).not.toContain('never becomes a lossless');
  });
});

describe('convertLabel', () => {
  it('says what the button will do: n files, nothing, or still asking', () => {
    expect.hasAssertions();

    expect(convertLabel({ count: 0, pending: false })).toBe(
      'Nothing to convert',
    );
    expect(convertLabel({ count: 1, pending: false })).toBe('Convert 1 file');
    expect(convertLabel({ count: 7, pending: false })).toBe('Convert 7 files');
    expect(convertLabel({ count: 0, pending: true })).toBe('Checking files');
  });
});

// the dialog's Convert button, drawn into the page's body through a portal
const submit = () => document.body.querySelector('.conversion-submit');

// what the dialog asked the server to preview, in order
const previews = () =>
  api.post.mock.calls
    .filter(([url]) => url === '/conversions/preview')
    .map(([, body]) => body);

describe('ConvertDialog', () => {
  let container;

  // the server's view of each file: what it was probed as
  const probed = {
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
  };

  const rows = Object.keys(probed).map((name) => ({
    direction: 'Download',
    filename: `@@peer\\Album\\${name}`,
    id: name,
    localFilename: `/downloads/Album/${name}`,
    state: 'Completed, Succeeded',
  }));

  const open = async (options, profiles = []) => {
    api.get.mockResolvedValue({ data: profiles });
    api.post.mockImplementation(async (url, { ids, target }) => ({
      data: ids.map((id) => ({
        copy: null,
        id,
        outcome: target ? 'convert' : 'leave',
        reason: target ? 'converted' : 'by the rules',
        source: probed[id],
      })),
    }));

    await act(async () => {
      ReactDOM.render(
        <ConvertDialog
          files={rows}
          onClose={noop}
          options={options}
        />,
        container,
      );
    });

    // the types first, then each group's own preview
    for (let round = 0; round < 3; round++) {
      // eslint-disable-next-line no-await-in-loop
      await act(async () => {
        await new Promise((resolve) => {
          setTimeout(resolve, 0);
        });
      });
    }
  };

  beforeEach(() => {
    window.localStorage.clear();
    api.get.mockReset();
    api.post.mockReset();
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('scrolls only its content, between header and buttons, where the browser anchors the menus', async () => {
    expect.hasAssertions();

    stubAnchoring(true);

    try {
      await open({
        transfers: {
          conversion: { enabled: true, target: 'aiff', usesProfile: false },
        },
      });

      const dialog = document.querySelector('.ui.modal.conversion-dialog');
      const anchors = [
        ...dialog.querySelectorAll('.conversion-field-anchored'),
      ].map((each) => each.style.getPropertyValue('--conversion-anchor'));

      expect(dialog.classList.contains('conversion-dialog-anchored')).toBe(
        true,
      );
      // every select its own anchor, so each menu finds its own
      expect(anchors.length).toBeGreaterThan(1);
      expect(new Set(anchors).size).toBe(anchors.length);
    } finally {
      restoreAnchoring();
    }
  });

  it('scrolls with the page as a whole, menus measured, where the browser does not', async () => {
    expect.hasAssertions();

    stubAnchoring(false);

    try {
      await open({
        transfers: {
          conversion: { enabled: true, target: 'aiff', usesProfile: false },
        },
      });

      const dialog = document.querySelector('.ui.modal.conversion-dialog');

      expect(dialog.classList.contains('conversion-dialog-anchored')).toBe(
        false,
      );
      expect(dialog.querySelectorAll('.conversion-field')).not.toHaveLength(0);
      expect(
        dialog.querySelectorAll('.conversion-field-anchored'),
      ).toHaveLength(0);
    } finally {
      restoreAnchoring();
    }
  });
  it('keeps a group’s Exact format settings when Your rule is pressed and back again', async () => {
    expect.hasAssertions();

    await open({
      transfers: {
        conversion: {
          enabled: true,
          rulesInEffect: [
            {
              bitDepth: 24,
              bitrate: null,
              format: 'aiff',
              from: ['flac', 'wav'],
            },
          ],
          target: 'custom',
          usesProfile: false,
        },
      },
    });

    const press = async (words) => {
      const button = [...group().querySelectorAll('button')].find(
        (each) => each.textContent === words,
      );

      await act(async () => {
        button.click();
      });
    };

    await press('Exact format');

    // WAV, picked from the Format menu
    const wav = [
      ...group().querySelectorAll('[aria-label="Format"] .item'),
    ].find((item) => item.querySelector('.text')?.textContent === 'WAV');

    await act(async () => {
      wav.click();
    });

    expect(shownFormat()).toBe('WAV');

    await press('Your rule');

    expect(shownFormat()).toBe('AIFF');

    await press('Exact format');

    expect(shownFormat()).toBe('WAV');
  });

  it('lets a group of several files be chosen for each file, and put back together', async () => {
    expect.hasAssertions();

    await open({
      transfers: {
        conversion: {
          enabled: true,
          rulesInEffect: [
            {
              bitDepth: 24,
              bitrate: null,
              format: 'aiff',
              from: ['flac', 'wav'],
            },
          ],
          target: 'custom',
          usesProfile: false,
        },
      },
    });

    const flacs = () =>
      [...document.querySelectorAll('.conversion-group')].filter((each) =>
        each.textContent.startsWith('.flac'),
      );
    const box = () =>
      document.querySelector('.conversion-split input[type="checkbox"]');

    // one group for the two FLAC files, offering to split
    expect(flacs()).toHaveLength(1);
    expect(flacs()[0].textContent).toContain('2 files');
    expect(flacs()[0].textContent).toContain('Choose for each file');

    await act(async () => {
      box().click();
    });

    // one item per file, each with its own choice and none offering to split
    expect(flacs()).toHaveLength(2);
    expect(flacs().every((each) => each.textContent.includes('1 file'))).toBe(
      true,
    );
    expect(document.body.textContent).toContain(
      '2 files, each chosen on its own',
    );

    await act(async () => {
      box().click();
    });

    expect(flacs()).toHaveLength(1);
  });

  it('starts each file from the rule for its type, and leaves a type with none', async () => {
    expect.hasAssertions();

    await open({
      transfers: {
        conversion: {
          enabled: true,
          rulesInEffect: [
            {
              bitDepth: 24,
              bitrate: null,
              format: 'aiff',
              from: ['flac', 'wav'],
            },
            { bitDepth: null, bitrate: 256, format: 'mp3', from: ['aac'] },
          ],
          target: 'custom',
          usesProfile: false,
        },
      },
    });

    const [first, ...groups] = previews();

    // asked once with no target, for each file's type
    expect(first).toEqual({ ids: Object.keys(probed), target: undefined });

    const asked = Object.fromEntries(
      groups.map(({ ids, target }) => [ids.join(','), target]),
    );
    const toAiff = {
      bitDepth: 24,
      bitrate: null,
      format: 'aiff',
      sampleRate: null,
    };

    // FLAC and WAV by their shared rule; an M4A of AAC by its own
    expect(asked['a.flac,a2.flac']).toEqual(toAiff);
    expect(asked['b.wav']).toEqual(toAiff);
    expect(asked['c.m4a']).toEqual({
      bitDepth: null,
      bitrate: 256,
      format: 'mp3',
      sampleRate: null,
    });

    // an M4A of ALAC and an MP3 have no rule: left, and nothing asked for them
    expect(asked).not.toHaveProperty('d.m4a');
    expect(asked).not.toHaveProperty('e.mp3');

    const shown = document.body.textContent;

    expect(shown).toContain('M4A (AAC)');
    expect(shown).toContain('M4A (ALAC)');
    // a type with a rule starts on Your rule, pressed; one without has none
    expect(shown).not.toContain('By your rule');
    expect(shown).not.toContain('No rule for');
    expect(
      [...document.querySelectorAll('button[aria-pressed="true"]')].map(
        (button) => button.textContent,
      ),
    ).toEqual(['Your rule', 'Your rule', 'Your rule']);
    // with more than one group, each can be skipped, counted
    expect(shown).toContain('Skip this file');
    expect(shown).toContain('Remember this choice for .m4a files');
    expect(shown).toContain('left as it is: no rule converts M4A (ALAC)');
    expect(shown).toContain('left as it is: no rule converts MP3');
    expect(shown).not.toContain('higher sample rate');
    expect(submit().textContent).toBe('Convert 4 files');
    expect(submit().disabled).toBe(false);
  });

  it('says there is nothing to convert, and offers nothing, when every file is left', async () => {
    expect.hasAssertions();

    await open({
      transfers: {
        conversion: {
          enabled: true,
          rulesInEffect: [],
          target: 'custom',
          usesProfile: false,
        },
      },
    });

    expect(submit().textContent).toBe('Nothing to convert');
    expect(submit().disabled).toBe(true);
    // its button is the app's primary one, as the dialog's one action
    expect(submit().className).toContain('primary');
  });

  it('starts a type with no rule from the choice remembered for its extension', async () => {
    expect.hasAssertions();

    window.localStorage.setItem(
      'slskd-conversion-choices',
      JSON.stringify({
        mp3: { format: 'wav', mode: 'format' },
      }),
    );

    await open({
      transfers: {
        conversion: {
          enabled: true,
          rulesInEffect: [],
          target: 'custom',
          usesProfile: false,
        },
      },
    });

    const asked = Object.fromEntries(
      previews()
        .slice(1)
        .map(({ ids, target }) => [ids.join(','), target]),
    );

    expect(Object.keys(asked)).toEqual(['e.mp3']);
    expect(asked['e.mp3'].format).toBe('wav');
  });

  it('asks no types where the server converts for a device, and starts from it', async () => {
    expect.hasAssertions();

    await open(
      {
        transfers: {
          conversion: {
            enabled: true,
            rulesInEffect: [],
            target: 'serato-dj-pro',
            usesProfile: true,
          },
        },
      },
      [{ label: 'Serato DJ Pro', name: 'serato-dj-pro' }],
    );

    const asked = previews();

    // one preview per extension, each for the device; none without a target
    expect(asked).toHaveLength(4);
    expect(
      asked.every(({ target }) => target?.profile === 'serato-dj-pro'),
    ).toBe(true);
  });
});

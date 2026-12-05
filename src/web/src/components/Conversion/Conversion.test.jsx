import api from '../../lib/api';
import {
  ChoiceForm,
  ConvertButton,
  ConvertDialog,
  ConvertNote,
  PreviewRow,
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

const PROFILES = [
  { label: 'Pioneer DJ XDJ-RX2', name: 'pioneer-xdj-rx2' },
  { label: 'Serato DJ Pro', name: 'serato-dj-pro' },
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

describe('ChoiceForm', () => {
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
    expect(html).toContain('Same rate as the source');
    expect(html).toContain('Same depth as the source');
    expect(html).not.toContain('aria-label="Bitrate"');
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

  it('offers to leave the files as they are, with nothing more to choose', () => {
    expect.hasAssertions();

    const html = form({ mode: 'leave' });

    expect(html).toMatch(/<button[^>]*active[^>]*>Leave as it is<\/button>/u);
    expect(html).not.toContain('aria-label="Format"');
    expect(html).not.toContain('aria-label="Device"');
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

const inTable = (row) =>
  renderToStaticMarkup(
    <table>
      <tbody>{row}</tbody>
    </table>,
  );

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
    expect(html).toContain('FLAC');
    expect(html).toContain('24-bit, 96 kHz');
    expect(html).toContain('AIFF');
    expect(html).toContain('24-bit, 48 kHz');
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
    expect(html).toContain('128 kbps, 44.1 kHz');
    expect(html).not.toContain('24-bit');
  });
});

describe('PreviewRow', () => {
  it('shows the source and what it would become before anything is converted', () => {
    expect.hasAssertions();

    const html = inTable(
      <PreviewRow
        answer={{
          copy: aiff,
          id: 'a',
          outcome: 'convert',
          reason: 'Pioneer DJ XDJ-RX2 does not play FLAC',
          source: flac,
        }}
        name="01 Track.flac"
      />,
    );

    expect(html).toContain('01 Track.flac');
    expect(labels(html)).toEqual(['lossless', 'lossless']);
    expect(html).toContain('Pioneer DJ XDJ-RX2 does not play FLAC');
  });

  it('shows a refusal with the source alone and the reason', () => {
    expect.hasAssertions();

    const html = inTable(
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
    expect(html).toContain(
      'Not converted: MP3 is lossy, and a FLAC made from it would pass for lossless',
    );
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

describe('ConvertNote', () => {
  it('no longer repeats that nothing is raised, which Settings says once', () => {
    expect.hasAssertions();

    for (const rules of [true, false]) {
      const html = renderToStaticMarkup(<ConvertNote rules={rules} />);

      expect(html).not.toContain('higher sample rate');
      expect(html).not.toContain('never becomes a lossless');
    }

    expect(renderToStaticMarkup(<ConvertNote rules />)).toContain(
      'Each file type starts from your rule for it',
    );
    expect(renderToStaticMarkup(<ConvertNote rules={false} />)).toContain(
      'remembered in this browser',
    );
  });
});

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
    expect(asked['a.flac']).toEqual(toAiff);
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

    const text = document.body.textContent;

    expect(text).toContain('M4A (AAC)');
    expect(text).toContain('M4A (ALAC)');
    expect(text).toContain('By your rule for FLAC');
    expect(text).toContain('By your rule for M4A (AAC)');
    expect(text).toContain('Left as it is: no rule converts M4A (ALAC)');
    expect(text).toContain('Left as it is: no rule converts MP3');
    expect(text).toContain('Convert 3 files');
    expect(text).not.toContain('higher sample rate');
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

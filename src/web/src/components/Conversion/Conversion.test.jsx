import {
  ChoiceForm,
  ConvertButton,
  PreviewRow,
  SourceAndCopy,
} from './Conversion';
import React from 'react';
import { renderToStaticMarkup } from 'react-dom/server';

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
    expect(html).toContain('256 kbps, or the source&#x27;s if lower');
    expect(html).toContain('44.1 kHz, or the source&#x27;s if lower');
    expect(html).not.toContain('aria-label="Bit depth"');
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

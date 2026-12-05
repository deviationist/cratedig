import TransferDetails from './TransferDetails';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// the shared barrel pulls in the code editor, which jest cannot parse and
// these rows do not use
jest.mock('../Shared', () => ({ Timestamp: () => null }));

const file = { id: 'a', username: 'alice', state: 'Completed, Succeeded' };

const reading = (name, format, sampleRate) => ({
  bitDepth: 24,
  channels: 2,
  codec: format,
  container: format,
  duration: 300,
  format,
  lossless: true,
  name,
  sampleRate,
});

describe('TransferDetails conversion history', () => {
  let container;

  const mount = (props) =>
    act(async () => {
      ReactDOM.render(
        <TransferDetails file={{ ...file, ...props }} />,
        container,
      );
    });

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('lists what was downloaded, then each conversion in order, the last as the file now', async () => {
    expect.hasAssertions();

    const flac = reading('Track.flac', 'flac', 96_000);
    const alac = reading('Track.m4a', 'alac', 96_000);
    const aiff = reading('Track.aiff', 'aiff', 48_000);

    await mount({
      conversionHistory: [
        {
          at: '2026-12-01T10:00:00Z',
          from: flac,
          target: {
            artwork: true,
            chosen: 'rule',
            format: 'alac',
            name: 'FLAC to ALAC',
            tags: true,
          },
          to: alac,
        },
        {
          at: '2026-12-02T10:00:00Z',
          from: alac,
          target: {
            artwork: true,
            chosen: 'format',
            format: 'aiff',
            sampleRate: 48_000,
            tags: true,
          },
          to: aiff,
        },
      ],
      filename: '@@peer\\Album\\Track.flac',
      localFilename: '/downloads/Album/Track.aiff',
    });

    const section = container.querySelector('.transfer-history');
    const steps = [...section.querySelectorAll('.transfer-history-step')];

    expect(section.getAttribute('aria-label')).toBe('Conversion history');
    expect(steps).toHaveLength(3);
    expect(steps[0].textContent).toContain('Downloaded');
    expect(steps[0].textContent).toContain('FLAC, lossless, 24-bit, 96 kHz');
    expect(steps[1].textContent).toContain('Your rule: FLAC to ALAC');
    expect(steps[1].textContent).toContain('ALAC, lossless, 24-bit, 96 kHz');
    expect(steps[1].textContent).not.toContain('the file now');
    expect(steps[2].textContent).toContain('AIFF, chosen for this conversion');
    expect(steps[2].textContent).toContain('AIFF, lossless, 24-bit, 48 kHz');
    expect(steps[2].textContent).toContain('the file now');

    const order = ['Track.flac', 'Track.m4a', 'Track.aiff'].map((name) =>
      section.textContent.indexOf(name),
    );

    expect(order.every((at) => at >= 0)).toBe(true);
    expect(order).toEqual([...order].sort((a, b) => a - b));
  });

  it('shows no history for a download never converted', async () => {
    expect.hasAssertions();

    await mount({ conversionHistory: [] });

    expect(container.querySelector('.transfer-history')).toBeNull();
  });
});

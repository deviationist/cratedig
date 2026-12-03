import * as api from '../../lib/player/api';
import { RowBadge, RowPlay } from './Parts';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

jest.mock('../../lib/player/api', () => ({
  ...jest.requireActual('../../lib/player/api'),
  getAnalysis: jest.fn(),
}));

jest.mock('./PlayList', () => ({ usePlayList: () => undefined }));

jest.mock('./PlayerContext', () => ({
  usePlayer: () => ({ analysisOn: true, available: true, play: jest.fn() }),
}));

const file = (extra) => ({
  direction: 'Download',
  filename: '@@x\\Artist\\01 Track.flac',
  id: `id-${Math.random()}`,
  state: 'Completed, Succeeded',
  ...extra,
});

// a download analysed before comes with its verdict in the downloads list, so
// its badge is drawn with the row, with nothing asked for it
describe('RowBadge', () => {
  let container;

  const mount = (row) =>
    act(async () => {
      ReactDOM.render(<RowBadge file={row} />, container);
    });

  beforeEach(() => {
    api.getAnalysis.mockReset();
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('draws a listed verdict without asking, and asks only when opened', async () => {
    expect.hasAssertions();

    const analysis = {
      findings: [],
      lanes: [],
      summary: '',
      verdict: { headline: 'Clipped', level: 'warn' },
    };
    api.getAnalysis.mockResolvedValue({ analysis, state: 'ready' });

    const row = file({ analysis: { headline: 'Clipped', level: 'warn' } });
    await mount(row);

    const badge = container.querySelector('.player-badge-warn');
    expect(badge.textContent).toBe('Clipped');
    expect(api.getAnalysis).not.toHaveBeenCalled();

    await act(async () => {
      badge.click();
    });

    expect(api.getAnalysis).toHaveBeenCalledWith(row.id, { wait: true });
  });

  it('asks for a row that was never analysed', async () => {
    expect.hasAssertions();

    api.getAnalysis.mockResolvedValue({ retryAfter: 3, state: 'pending' });

    const row = file();
    await mount(row);

    expect(api.getAnalysis).toHaveBeenCalledWith(row.id, { wait: false });
    expect(container.querySelector('.player-badge-pending')).not.toBeNull();
  });

  it('does not ask about a never-analysed row whose file has gone', async () => {
    expect.hasAssertions();

    await mount(file({ localFileExists: false }));

    expect(api.getAnalysis).not.toHaveBeenCalled();
  });

  it('keeps a verdict made before the file went', async () => {
    expect.hasAssertions();

    await mount(
      file({
        analysis: { headline: 'Clipped', level: 'warn' },
        localFileExists: false,
      }),
    );

    expect(container.querySelector('.player-badge-warn')).not.toBeNull();
  });

  it('draws the play button of a missing file disabled, saying why', async () => {
    expect.hasAssertions();

    await act(async () => {
      ReactDOM.render(
        <RowPlay file={file({ localFileExists: false })} />,
        container,
      );
    });

    const button = container.querySelector('button.player-row-play');
    expect(button.disabled).toBe(true);
    expect(button.title).toMatch(/no longer on disk/u);
  });

  it('draws the play button of a file that is there as usual', async () => {
    expect.hasAssertions();

    await act(async () => {
      ReactDOM.render(
        <RowPlay file={file({ localFileExists: true })} />,
        container,
      );
    });

    expect(container.querySelector('button.player-row-play').disabled).toBe(
      false,
    );
  });
});

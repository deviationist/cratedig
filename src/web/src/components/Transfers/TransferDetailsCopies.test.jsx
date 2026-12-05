import api from '../../lib/api';
import { downloadFile } from '../../lib/util';
import TransferDetails from './TransferDetails';
import TransferList from './TransferList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// the shared barrel pulls in the code editor, which jest cannot parse and
// these rows do not use
jest.mock('../Shared', () => ({ Timestamp: () => null }));

jest.mock('../../lib/api', () => ({ get: jest.fn() }));

jest.mock('react-toastify', () => ({ toast: { error: jest.fn() } }));

// the save itself is the browser's; what is asked of the server is the point
jest.mock('../../lib/util', () => ({
  ...jest.requireActual('../../lib/util'),
  downloadFile: jest.fn(),
}));

/*
 * Converted copies kept beside a download: the row's mark, and the details
 * popup's Copies, with Show in Finder in the Mac app, Download in a browser,
 * and nothing but "moved or deleted" for a copy that is gone.
 */

const reading = (name, format, extra = {}) => ({
  bitDepth: 24,
  channels: 2,
  codec: format,
  container: format,
  duration: 300,
  format,
  lossless: true,
  name,
  sampleRate: 48_000,
  ...extra,
});

const flac = reading('01.flac', 'flac', { sampleRate: 96_000 });

const copy = (id, name, format, extra = {}) => ({
  at: '2026-12-01T10:00:00Z',
  exists: true,
  from: flac,
  id,
  kind: 'copy',
  path: `/downloads/Album/${name}`,
  target: {
    artwork: true,
    chosen: 'format',
    format,
    tags: true,
  },
  to: reading(name, format, extra),
  ...extra.step,
});

const file = {
  conversionHistory: [
    copy(7, '01.aiff', 'aiff'),
    copy(8, '01.mp3', 'mp3', {
      bitDepth: null,
      bitrate: 320,
      lossless: false,
    }),
  ],
  direction: 'Download',
  filename: '@@peer\\Album\\01.flac',
  id: 'a',
  localFilename: '/downloads/Album/01.flac',
  selected: false,
  state: 'Completed, Succeeded',
  username: 'alice',
};

const buttonIn = (scope, words) =>
  [...scope.querySelectorAll('button')].find(
    (each) => each.textContent === words,
  );

describe('converted copies kept beside a download', () => {
  let container;

  const render = (element) =>
    act(async () => {
      ReactDOM.render(element, container);
    });

  const copies = () => [...container.querySelectorAll('.transfer-copy')];

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
    api.get.mockReset();
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    delete window.webkit;
  });

  it('marks the row, which still names the download’s own file', async () => {
    expect.hasAssertions();

    await render(
      <TransferList
        directoryName="Album"
        files={[file]}
        onSelectionChange={() => {}}
      />,
    );

    const cell = container.querySelector('tbody .transferlist-filename');
    const mark = cell.querySelector('.transferlist-copies');

    expect(cell.textContent).toContain('01.flac');
    expect(cell.querySelector('.transferlist-converted')).toBeNull();
    expect(mark.getAttribute('title')).toBe('2 converted copies: AIFF, MP3');
    expect(mark.className).toContain('copy');
    expect(mark.className).toContain('outline');
  });

  it('leaves a row with no copies unmarked', async () => {
    expect.hasAssertions();

    await render(
      <TransferList
        directoryName="Album"
        files={[{ ...file, conversionHistory: [] }]}
        onSelectionChange={() => {}}
      />,
    );

    expect(container.querySelector('.transferlist-copies')).toBeNull();
  });

  it('lists each copy with its settings, file and readings', async () => {
    expect.hasAssertions();

    await render(<TransferDetails file={file} />);

    const section = container.querySelector('.transfer-copies');

    expect(section.getAttribute('aria-label')).toBe('Copies');
    expect(copies()).toHaveLength(2);
    expect(copies()[0].textContent).toContain('01.aiff');
    expect(copies()[0].textContent).toContain('AIFF, lossless, 24-bit, 48 kHz');
    expect(copies()[0].textContent).toContain(
      'AIFF, chosen for this conversion',
    );
    expect(copies()[1].textContent).toContain('MP3, lossy, 320 kbps, 48 kHz');
    // a download with only copies has no replacement history
    expect(
      container.querySelector('[aria-label="Conversion history"]'),
    ).toBeNull();
  });

  it('offers Download in a browser where retrieval is on, fetching the copy by its entry', async () => {
    expect.hasAssertions();

    api.get.mockResolvedValue({ data: 'bytes', headers: {} });

    await render(
      <TransferDetails
        file={file}
        retrievalEnabled
      />,
    );

    expect(buttonIn(copies()[0], 'Show in Finder')).toBeUndefined();

    await act(async () => {
      buttonIn(copies()[0], 'Download').click();
    });

    expect(api.get).toHaveBeenCalledWith(
      '/transfers/downloads/alice/a/copies/7/file',
      { responseType: 'blob' },
    );
    expect(downloadFile).toHaveBeenCalledWith('bytes', '01.aiff', undefined);
  });

  it('offers no Download where retrieval is off', async () => {
    expect.hasAssertions();

    await render(<TransferDetails file={file} />);

    expect(buttonIn(copies()[0], 'Download')).toBeUndefined();
  });

  it('offers Show in Finder in the Mac app, for the copy’s own path', async () => {
    expect.hasAssertions();

    const postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };

    await render(
      <TransferDetails
        file={file}
        retrievalEnabled
      />,
    );

    expect(buttonIn(copies()[1], 'Download')).toBeUndefined();

    await act(async () => {
      buttonIn(copies()[1], 'Show in Finder').click();
    });

    expect(postMessage).toHaveBeenCalledWith({
      action: 'showInFinder',
      path: '/downloads/Album/01.mp3',
    });
  });

  it('says a copy that is gone was moved or deleted, and offers nothing for it', async () => {
    expect.hasAssertions();

    window.webkit = {
      messageHandlers: { cratedig: { postMessage: jest.fn() } },
    };

    await render(
      <TransferDetails
        file={{
          ...file,
          conversionHistory: [{ ...copy(7, '01.aiff', 'aiff'), exists: false }],
        }}
        retrievalEnabled
      />,
    );

    expect(copies()[0].textContent).toContain('moved or deleted');
    expect(copies()[0].querySelector('button')).toBeNull();
  });
});

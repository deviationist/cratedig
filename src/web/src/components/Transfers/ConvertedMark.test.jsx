import TransferList from './TransferList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// the shared barrel pulls in the code editor, which jest cannot parse and
// these rows do not use
jest.mock('../Shared', () => ({ Timestamp: () => null }));

/*
 * A download whose file a conversion replaced: its row names the file it is
 * now, with a muted mark that says what was downloaded.
 */

const finished = {
  direction: 'Download',
  filename: '@@peer\\Album\\01.flac',
  id: 'a',
  localFilename: '/downloads/Album/01.flac',
  selected: false,
  state: 'Completed, Succeeded',
};

const replaced = {
  ...finished,
  conversionHistory: [
    {
      at: '2026-12-01T10:00:00Z',
      from: { format: 'flac', lossless: true, name: '01.flac' },
      target: { chosen: 'format', format: 'aiff' },
      to: { format: 'aiff', lossless: true, name: '01.aiff' },
    },
  ],
  localFilename: '/downloads/Album/01.aiff',
};

const noop = () => {};

describe('the Downloads table, a file a conversion replaced', () => {
  let container = null;

  const mount = async (files) => {
    await act(async () => {
      ReactDOM.render(
        <TransferList
          directoryName="Album"
          files={files}
          onSelectionChange={noop}
        />,
        container,
      );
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

  it('shows the file as it is now, with a mark that says what it was', async () => {
    expect.hasAssertions();

    await mount([replaced]);

    const cell = container.querySelector('tbody .transferlist-filename');
    const mark = cell.querySelector('.transferlist-converted');

    expect(cell.textContent).toContain('01.aiff');
    expect(cell.textContent).not.toContain('01.flac');
    expect(mark.getAttribute('title')).toBe(
      'Converted from FLAC (downloaded as 01.flac)',
    );
    expect(mark.getAttribute('aria-label')).toBe(
      'Converted from FLAC (downloaded as 01.flac)',
    );
    expect(mark.className).toContain('history');
    expect(mark.className).toContain('grey');
  });

  it('leaves a row never converted as it was', async () => {
    expect.hasAssertions();

    await mount([{ ...finished, conversionHistory: [] }]);

    const cell = container.querySelector('tbody .transferlist-filename');

    expect(cell.textContent).toContain('01.flac');
    expect(cell.querySelector('.transferlist-converted')).toBeNull();
  });
});

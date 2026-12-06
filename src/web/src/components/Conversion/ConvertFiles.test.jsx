import api from '../../lib/api';
import * as watch from '../../lib/conversionWatch';
import ConvertFiles, { ProgressRow } from './ConvertFiles';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { toast } from 'react-toastify';

jest.mock('../../lib/api', () => ({
  get: jest.fn(),
  post: jest.fn(),
}));

jest.mock('react-toastify', () => ({
  toast: { error: jest.fn(), success: jest.fn(), warning: jest.fn() },
}));

const OPTIONS = {
  transfers: {
    conversion: { enabled: true, target: 'aiff', usesProfile: false },
  },
};

const FLAC = {
  bitDepth: 24,
  format: 'flac',
  lossless: true,
  sampleRate: 96_000,
};

const settle = async () => {
  for (let round = 0; round < 3; round++) {
    // eslint-disable-next-line no-await-in-loop
    await act(async () => {
      await new Promise((resolve) => {
        setTimeout(resolve, 0);
      });
    });
  }
};

const button = (words) =>
  [...document.body.querySelectorAll('button')].find(
    (each) => each.textContent.trim() === words,
  );

describe('ConvertFiles', () => {
  let container;
  let postMessage;

  beforeEach(() => {
    window.localStorage.clear();
    api.get.mockReset();
    api.post.mockReset();
    toast.warning.mockReset();
    postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    container = document.createElement('div');
    document.body.append(container);

    api.get.mockImplementation(async (url) =>
      url === '/conversions/files'
        ? {
            data: [
              {
                conversion: {
                  message: 'AIFF; the original is kept',
                  output: '/Volumes/USB/One.aiff',
                  state: 'done',
                },
                id: 'one',
                name: 'One.flac',
                path: '/Music/One.flac',
              },
            ],
          }
        : { data: [] },
    );
    api.post.mockImplementation(async (url, { ids }) =>
      url === '/conversions'
        ? { data: { queued: ids, refused: [] } }
        : {
            data: ids.map((id) => ({
              copy: null,
              id,
              outcome: 'convert',
              reason: 'converted',
              source: FLAC,
            })),
          },
    );
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    delete window.webkit;
    watch.reset();
  });

  const render = async () => {
    await act(async () => {
      ReactDOM.render(<ConvertFiles options={OPTIONS} />, container);
    });
  };

  it('shows its drop target while the app says files are over the window', async () => {
    expect.hasAssertions();

    await render();
    act(() => window.cratedigFilesOver(true));

    expect(document.body.textContent).toContain('Drop to convert');

    act(() => window.cratedigFilesOver(false));

    expect(document.body.textContent).not.toContain('Drop to convert');
  });

  it('opens the Convert dialog with what the app hands over, and says what it could not take', async () => {
    expect.hasAssertions();

    await render();
    await act(async () =>
      window.cratedigConvertFiles({
        files: [{ id: 'one', name: 'One.flac', path: '/Music/One.flac' }],
        refused: [
          {
            path: '/Music/notes.txt',
            reason: 'it is not an audio file conversion reads',
          },
        ],
      }),
    );
    await settle();

    expect(document.body.querySelector('.conversion-dialog')).not.toBeNull();
    expect(document.body.textContent).toContain('Save the copies');
    expect(document.body.textContent).toContain('One.flac');
    expect(toast.warning).toHaveBeenCalledWith(
      'Not converted, notes.txt: it is not an audio file conversion reads',
    );
  });

  it('sends the folder chosen for the copies, then shows each file to its copy, with Show in Finder', async () => {
    expect.hasAssertions();

    await render();
    await act(async () =>
      window.cratedigConvertFiles({
        files: [{ id: 'one', name: 'One.flac', path: '/Music/One.flac' }],
        refused: [],
      }),
    );
    await settle();

    await act(async () => button('In a folder…').click());

    expect(postMessage).toHaveBeenCalledWith({ action: 'chooseFolder' });

    await act(async () => window.cratedigFolderChosen('/Volumes/USB'));
    await settle();

    expect(document.body.textContent).toContain('/Volumes/USB');

    await act(async () =>
      document.body.querySelector('.conversion-submit').click(),
    );
    await settle();

    expect(api.post).toHaveBeenCalledWith('/conversions', {
      directory: '/Volumes/USB',
      ids: ['one'],
      target: expect.any(Object),
    });
    expect(document.body.textContent).toContain('Converted');
    expect(document.body.textContent).toContain('One.aiff');

    await act(async () => button('Show in Finder').click());

    expect(postMessage).toHaveBeenCalledWith({
      action: 'showInFinder',
      path: '/Volumes/USB/One.aiff',
    });
    // the batch ended: the app is told, for its notification
    expect(postMessage).toHaveBeenCalledWith({
      action: 'conversionsEnded',
      converted: 1,
      failed: 0,
    });
  });

  it('draws a bar for a file while it converts, and the reason where it failed', () => {
    expect.hasAssertions();

    act(() => {
      ReactDOM.render(
        <ul>
          <ProgressRow
            file={{
              conversion: { progress: 0.42, state: 'converting' },
              id: 'a',
              name: 'A.flac',
            }}
          />
          <ProgressRow
            file={{
              conversion: { message: 'Invalid data found', state: 'failed' },
              id: 'b',
              name: 'B.flac',
            }}
          />
        </ul>,
        container,
      );
    });

    expect(
      container.querySelector('.conversion-file-bar').dataset.percent,
    ).toBe('42');
    expect(
      container.querySelector('.conversion-progress-failed').textContent,
    ).toBe('Conversion failed: Invalid data found');
  });

  it('listens for nothing outside the Mac app', async () => {
    expect.hasAssertions();

    delete window.webkit;
    await render();

    expect(window.cratedigConvertFiles).toBeUndefined();
  });
});

import api from '../../lib/api';
import * as watch from '../../lib/conversionWatch';
import ConvertFiles, {
  BatchProgress,
  HOLD_MS,
  ProgressRow,
} from './ConvertFiles';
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

  describe('sizes', () => {
    const source = {
      bitDepth: 16,
      channels: 2,
      duration: 300,
      format: 'flac',
      lossless: true,
      sampleRate: 44_100,
      size: 32_945_625,
    };
    const copy = {
      bitrate: 320,
      channels: 2,
      duration: 300,
      format: 'mp3',
      lossless: false,
      sampleRate: 44_100,
    };

    // eslint-disable-next-line unicorn/consistent-function-scoping
    const sizesOf = (file) => {
      act(() => {
        ReactDOM.render(
          <ul>
            <ProgressRow file={file} />
          </ul>,
          container,
        );
      });

      return (
        container.querySelector('.conversion-progress-sizes')?.textContent ??
        null
      );
    };

    it('shows the source size while a file waits, from when it was registered', () => {
      expect.hasAssertions();
      expect(
        sizesOf({
          conversion: { state: 'queued' },
          id: 'a',
          name: 'A.flac',
          size: 32_945_625,
        }),
      ).toBe('31.42 MB');
    });

    it('shows an estimate of the copy while it converts, and its real size once made', () => {
      expect.hasAssertions();
      expect(
        sizesOf({
          conversion: { copy, progress: 0.4, source, state: 'converting' },
          id: 'a',
          name: 'A.flac',
        }),
      ).toBe('31.42 MBabout 11.4 MB');
      expect(
        sizesOf({
          conversion: {
            copy: { ...copy, size: 12_345_678 },
            output: '/Out/A.mp3',
            source,
            state: 'done',
          },
          id: 'a',
          name: 'A.flac',
        }),
      ).toBe('31.42 MB11.77 MB');
    });

    it('shows the file size alone, with no arrow, while a copy with no estimate converts', () => {
      expect.hasAssertions();

      const aiff = { ...source, format: 'aiff', size: 52_920_054 };
      const packed = {
        bitDepth: 16,
        channels: 2,
        duration: 300,
        format: 'flac',
        lossless: true,
        sampleRate: 44_100,
      };

      expect(
        sizesOf({
          conversion: {
            copy: packed,
            progress: 0.4,
            source: aiff,
            state: 'converting',
          },
          id: 'a',
          name: 'A.aiff',
        }),
      ).toBe('50.47 MB');
      expect(
        container.querySelector('.conversion-progress-sizes .icon'),
      ).toBeNull();
      // once made: the arrow and its real size
      expect(
        sizesOf({
          conversion: {
            copy: { ...packed, size: 30_000_000 },
            output: '/Out/A.flac',
            source: aiff,
            state: 'done',
          },
          id: 'a',
          name: 'A.aiff',
        }),
      ).toBe('50.47 MB28.61 MB');
    });

    it('shows no copy size for a file that failed, and nothing with no size at all', () => {
      expect.hasAssertions();
      expect(
        sizesOf({
          conversion: { copy, message: 'x', source, state: 'failed' },
          id: 'a',
          name: 'A.flac',
        }),
      ).toBe('31.42 MB');
      expect(
        sizesOf({ conversion: { state: 'queued' }, id: 'a', name: 'A.flac' }),
      ).toBeNull();
    });
  });

  describe('showing files in Finder', () => {
    const done = {
      conversion: { output: '/Out/A.aiff', state: 'done' },
      id: 'a',
      name: 'A.flac',
      path: '/Music/A.flac',
    };

    // eslint-disable-next-line unicorn/consistent-function-scoping
    const draw = (file, timing) => {
      window.webkit = { messageHandlers: { cratedig: { postMessage } } };
      act(() => {
        ReactDOM.render(
          <ul>
            <ProgressRow
              file={file}
              timing={timing}
            />
          </ul>,
          container,
        );
      });
    };

    // eslint-disable-next-line unicorn/consistent-function-scoping
    const buttons = () => [...container.querySelectorAll('button')];

    it('offers the copy, and on History the original too, each enabled while it is there', () => {
      expect.hasAssertions();

      draw({ ...done, copyExists: true, originalExists: true }, true);

      expect(buttons().map((each) => each.textContent)).toStrictEqual([
        'Copy',
        'Original',
      ]);
      expect(buttons()[1].title).toBe(
        'Show the original in Finder: /Music/A.flac',
      );

      act(() => buttons()[1].click());

      expect(postMessage).toHaveBeenCalledWith({
        action: 'showInFinder',
        path: '/Music/A.flac',
      });
    });

    it('disables what is gone, with a tooltip, and never opens it', () => {
      expect.hasAssertions();

      draw({ ...done, copyExists: false, originalExists: false }, true);

      for (const each of buttons()) {
        expect(each.disabled).toBe(true);
        expect(each.title).toBe('This file was moved or deleted');
      }

      act(() => buttons()[0].click());

      expect(postMessage).not.toHaveBeenCalled();
    });

    it('offers no original outside History', () => {
      expect.hasAssertions();

      draw({ ...done, copyExists: true, originalExists: true }, false);

      expect(buttons().map((each) => each.textContent)).toStrictEqual([
        'Show in Finder',
      ]);
    });
  });

  describe('holding a full bar', () => {
    // eslint-disable-next-line unicorn/consistent-function-scoping
    const file = (conversion) => ({
      conversion,
      id: 'a',
      name: 'A.flac',
      path: '/Music/A.flac',
    });

    const draw = (conversion) => {
      act(() => {
        ReactDOM.render(
          <ul>
            <ProgressRow file={file(conversion)} />
          </ul>,
          container,
        );
      });
    };

    beforeEach(() => {
      jest.useFakeTimers();
    });

    afterEach(() => {
      jest.useRealTimers();
    });

    it('keeps a finished file full for a second before it shows done', () => {
      expect.hasAssertions();

      draw({ progress: 0.5, state: 'converting' });
      draw({ output: '/Out/A.aiff', state: 'done' });

      expect(
        container.querySelector('.conversion-file-bar').dataset.percent,
      ).toBe('100');
      expect(container.textContent).not.toContain('Converted');

      act(() => {
        jest.advanceTimersByTime(HOLD_MS - 1);
      });

      expect(container.querySelector('.conversion-file-bar')).not.toBeNull();

      act(() => {
        jest.advanceTimersByTime(1);
      });

      expect(container.querySelector('.conversion-file-bar')).toBeNull();
      expect(container.textContent).toContain('Converted');
    });

    it('shows a full bar for a file that went from queued to done between polls', () => {
      expect.hasAssertions();

      draw({ state: 'queued' });
      draw({ output: '/Out/A.aiff', state: 'done' });

      expect(
        container.querySelector('.conversion-file-bar').dataset.percent,
      ).toBe('100');
    });

    it('shows a failure at once, and a row that is done when first drawn', () => {
      expect.hasAssertions();

      draw({ progress: 0.5, state: 'converting' });
      draw({ message: 'Broken', state: 'failed' });

      expect(container.querySelector('.conversion-file-bar')).toBeNull();
      expect(container.textContent).toContain('Conversion failed: Broken');

      ReactDOM.unmountComponentAtNode(container);
      draw({ output: '/Out/A.aiff', state: 'done' });

      expect(container.querySelector('.conversion-file-bar')).toBeNull();
    });

    it('clears its timer when it goes away during the hold', () => {
      expect.hasAssertions();

      draw({ state: 'converting' });
      draw({ output: '/Out/A.aiff', state: 'done' });
      ReactDOM.unmountComponentAtNode(container);

      expect(jest.getTimerCount()).toBe(0);
    });

    it('holds the batch bar full, then gives its final words, but not on a failure', () => {
      expect.hasAssertions();

      const drawBatch = (ended, conversion) => {
        act(() => {
          ReactDOM.render(
            <BatchProgress
              ended={ended}
              files={[file(conversion)]}
            />,
            container,
          );
        });
      };

      drawBatch(false, { progress: 0.5, state: 'converting' });
      drawBatch(true, { output: '/Out/A.aiff', state: 'done' });

      expect(
        container.querySelector('.conversion-batch-bar').dataset.percent,
      ).toBe('100');
      expect(
        container.querySelector('.conversion-batch-bar').className,
      ).toContain('blue');
      expect(container.textContent).toContain('Converting 1 of 1');

      act(() => {
        jest.advanceTimersByTime(HOLD_MS);
      });

      expect(
        container.querySelector('.conversion-batch-bar').className,
      ).toContain('green');
      expect(container.textContent).toContain('Converted');

      ReactDOM.unmountComponentAtNode(container);
      drawBatch(false, { progress: 0.5, state: 'converting' });
      drawBatch(true, { message: 'Broken', state: 'failed' });

      expect(
        container.querySelector('.conversion-batch-bar').className,
      ).toContain('orange');
    });
  });

  it('listens for nothing outside the Mac app', async () => {
    expect.hasAssertions();

    delete window.webkit;
    await render();

    expect(window.cratedigConvertFiles).toBeUndefined();
  });

  describe('in the Windows app', () => {
    let postMessageWithAdditionalObjects;

    // eslint-disable-next-line unicorn/consistent-function-scoping
    const drag = (type, files = []) => {
      const event = new Event(type, { bubbles: true, cancelable: true });
      Object.defineProperty(event, 'dataTransfer', {
        value: { dropEffect: 'none', files, types: ['Files'] },
      });
      act(() => {
        document.body.dispatchEvent(event);
      });
      return event;
    };

    beforeEach(() => {
      delete window.webkit;
      postMessageWithAdditionalObjects = jest.fn();
      window.chrome = {
        webview: { postMessage, postMessageWithAdditionalObjects },
      };
      window.cratedigShell = {
        offers: ['showInFinder', 'chooseFiles', 'chooseFolder', 'dropFiles'],
        platform: 'windows',
      };
    });

    afterEach(() => {
      delete window.chrome;
      delete window.cratedigShell;
    });

    it('takes a drop itself, sends the files, and opens the dialog with what the app answers', async () => {
      expect.hasAssertions();

      await act(async () => {
        ReactDOM.render(
          <ConvertFiles
            options={{
              transfers: {
                conversion: { ...OPTIONS.transfers.conversion, files: true },
              },
            }}
          />,
          container,
        );
      });

      expect(drag('dragenter').defaultPrevented).toBe(true);
      expect(document.body.textContent).toContain('Drop to convert');

      const one = new File(['x'], 'One.flac');
      expect(drag('drop', [one]).defaultPrevented).toBe(true);
      expect(document.body.textContent).not.toContain('Drop to convert');
      expect(postMessageWithAdditionalObjects).toHaveBeenCalledWith(
        { action: 'dropFiles' },
        [one],
      );

      await act(async () =>
        window.cratedigConvertFiles({
          files: [{ id: 'one', name: 'One.flac', path: 'C:\\Music\\One.flac' }],
          refused: [],
        }),
      );
      await settle();

      expect(document.body.querySelector('.conversion-dialog')).not.toBeNull();
      expect(document.body.textContent).toContain('One.flac');
    });

    it('takes no drop while the server converts no such files', async () => {
      expect.hasAssertions();

      await render();

      expect(drag('dragenter').defaultPrevented).toBe(false);
      expect(document.body.textContent).not.toContain('Drop to convert');
    });

    it('says Show in folder, and Explorer in its tooltips', () => {
      expect.hasAssertions();

      act(() => {
        ReactDOM.render(
          <ul>
            <ProgressRow
              file={{
                conversion: { output: 'D:\\Out\\A.aiff', state: 'done' },
                copyExists: true,
                id: 'a',
                name: 'A.flac',
                originalExists: true,
                path: 'C:\\Music\\A.flac',
              }}
              timing
            />
          </ul>,
          container,
        );
      });

      const [copy, original] = container.querySelectorAll('button');

      expect(copy.title).toBe('Show the copy in Explorer: D:\\Out\\A.aiff');
      expect(original.title).toBe(
        'Show the original in Explorer: C:\\Music\\A.flac',
      );

      act(() => {
        ReactDOM.render(
          <ul>
            <ProgressRow
              file={{
                conversion: { output: 'D:\\Out\\A.aiff', state: 'done' },
                copyExists: true,
                id: 'a',
                name: 'A.flac',
              }}
            />
          </ul>,
          container,
        );
      });

      expect(container.querySelector('button').textContent).toBe(
        'Show in folder',
      );
    });
  });
});

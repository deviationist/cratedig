import api from '../../lib/api';
import * as watch from '../../lib/conversionWatch';
import ConvertFiles from './ConvertFiles';
import ConvertPage, { addToList } from './ConvertPage';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter, Route } from 'react-router-dom';

jest.mock('../../lib/api', () => ({
  delete: jest.fn(),
  get: jest.fn(),
  post: jest.fn(),
}));

jest.mock('react-toastify', () => ({
  toast: { error: jest.fn(), success: jest.fn(), warning: jest.fn() },
}));

const OPTIONS = {
  transfers: {
    conversion: {
      enabled: true,
      files: true,
      target: 'aiff',
      usesProfile: false,
    },
  },
};

const ONE = { id: 'one', name: 'One.flac', path: '/Music/One.flac' };
const TWO = { id: 'two', name: 'Two.wav', path: '/Music/Two.wav' };

const button = (words) =>
  [...document.body.querySelectorAll('button')].find(
    (each) => each.textContent.trim() === words,
  );

describe('addToList', () => {
  it('adds what is new at the end, and a file added again once, where it was', () => {
    expect.hasAssertions();
    expect(addToList([ONE], [TWO, ONE]).map((file) => file.id)).toStrictEqual([
      'one',
      'two',
    ]);
  });
});

describe('ConvertPage', () => {
  let container;

  beforeEach(() => {
    api.get.mockReset();
    api.post.mockReset();
    api.get.mockResolvedValue({ data: [] });
    api.post.mockImplementation(async (url, { ids }) => ({
      data: ids.map((id) => ({
        copy: null,
        id,
        outcome: 'convert',
        reason: 'converted',
      })),
    }));
    window.webkit = {
      messageHandlers: { cratedig: { postMessage: jest.fn() } },
    };
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    delete window.webkit;
    watch.reset();
  });

  const render = async (options = OPTIONS, at = '/convert') => {
    await act(async () => {
      ReactDOM.render(
        <MemoryRouter initialEntries={[at]}>
          <ConvertFiles options={options} />
          <Route
            path="/convert/:tab?"
            render={(props) => (
              <ConvertPage
                {...props}
                options={options}
              />
            )}
          />
        </MemoryRouter>,
        container,
      );
    });
  };

  it('puts each drop on its list, one after another, rather than into the dialog', async () => {
    expect.hasAssertions();

    await render();
    await act(async () =>
      window.cratedigConvertFiles({ files: [ONE], refused: [] }),
    );
    await act(async () =>
      window.cratedigConvertFiles({ files: [TWO], refused: [] }),
    );

    expect(document.body.textContent).toContain('2 files to convert');
    expect(document.body.textContent).toContain('One.flac');
    expect(document.body.textContent).toContain('Two.wav');
    expect(document.body.querySelector('.conversion-dialog')).toBeNull();
  });

  it('shows the size of each listed file, where the server says it', async () => {
    expect.hasAssertions();

    await render();
    await act(async () =>
      window.cratedigConvertFiles({
        files: [{ ...ONE, size: 32_945_625 }, TWO],
        refused: [],
      }),
    );

    expect(
      [...document.body.querySelectorAll('.convert-list-size')].map(
        (each) => each.textContent,
      ),
    ).toStrictEqual(['31.42 MB']);
  });

  it('takes a file off the list, and opens the dialog with the rest', async () => {
    expect.hasAssertions();

    await render();
    await act(async () =>
      window.cratedigConvertFiles({ files: [ONE, TWO], refused: [] }),
    );
    await act(async () =>
      document.body
        .querySelector('[aria-label="Remove One.flac from the list"]')
        .click(),
    );

    expect(document.body.textContent).toContain('1 file to convert');

    await act(async () => button('Convert 1 file…').click());

    expect(document.body.querySelector('.conversion-dialog')).not.toBeNull();
    expect(
      document.body.querySelector('.conversion-dialog').textContent,
    ).toContain('Two.wav');
  });

  it('keeps Clear and Convert in a bar at the bottom, only while files are listed', async () => {
    expect.hasAssertions();

    await render();

    expect(document.body.querySelector('.convert-actions')).toBeNull();

    await act(async () =>
      window.cratedigConvertFiles({ files: [ONE, TWO], refused: [] }),
    );

    const bar = document.body.querySelector('.convert-actions');

    expect(bar.querySelector('button.primary').textContent).toContain(
      'Convert 2 files…',
    );
    expect(document.body.querySelector('.convert-list-head button')).toBeNull();

    await act(async () => button('Clear').click());

    expect(document.body.querySelector('.convert-actions')).toBeNull();
    expect(document.body.textContent).not.toContain('One.flac');
  });

  it('lists what was converted on its own tab, and clears it there', async () => {
    expect.hasAssertions();

    api.get.mockResolvedValue({
      data: [
        {
          conversion: {
            endedAt: '2026-12-06T15:42:03.200Z',
            output: '/Music/One.aiff',
            startedAt: '2026-12-06T15:42:00.000Z',
            state: 'done',
          },
          ...ONE,
        },
        { conversion: null, ...TWO },
      ],
    });
    api.delete.mockResolvedValue({ data: 1 });

    await render(OPTIONS, '/convert/history');
    await act(async () => {
      await Promise.resolve();
    });

    expect(document.body.textContent).toContain(
      'Converted since the app started',
    );
    expect(document.body.textContent).toContain('One.aiff');
    expect(document.body.textContent).not.toContain('Two.wav');
    expect(document.body.textContent).toContain('took 3.2 s');
    expect(
      document.body.querySelector('.conversion-progress-timing').title,
    ).toContain('Started ');

    api.get.mockResolvedValue({ data: [] });
    await act(async () => button('Clear History').click());

    expect(api.delete).toHaveBeenCalledWith('/conversions/files');
    expect(document.body.textContent).toContain('Nothing converted yet');
  });

  it('says where it works when it cannot here', async () => {
    expect.hasAssertions();

    delete window.webkit;
    await render();

    expect(document.body.textContent).toContain(
      'Converting files from this computer works in the cratedig app.',
    );
  });
});

import api from '../../lib/api';
import ConvertFiles from './ConvertFiles';
import ConvertPage, { addToList } from './ConvertPage';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

jest.mock('../../lib/api', () => ({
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
  });

  const render = async (options = OPTIONS) => {
    await act(async () => {
      ReactDOM.render(
        <>
          <ConvertFiles options={options} />
          <ConvertPage options={options} />
        </>,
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

  it('says where it works when it cannot here', async () => {
    expect.hasAssertions();

    delete window.webkit;
    await render();

    expect(document.body.textContent).toContain(
      'Converting files from this computer works in the cratedig Mac app.',
    );
  });
});

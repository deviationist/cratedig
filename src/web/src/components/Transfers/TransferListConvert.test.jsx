import TransferList from './TransferList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// the shared barrel pulls in the code editor, which jest cannot parse and
// these rows do not use
jest.mock('../Shared', () => ({ Timestamp: () => null }));

/*
 * The Downloads table's conversion column: where a row shows the Convert
 * control, how it draws each state the server reports, and what a press does.
 */

const finished = {
  direction: 'Download',
  filename: '@@peer\\Album\\01.flac',
  id: 'a',
  localFilename: '/downloads/Album/01.flac',
  selected: false,
  state: 'Completed, Succeeded',
};

const status = (state, message = 'a message') => ({
  conversion: { message, state },
});

const noop = () => {};

let container = null;

const mount = async (files, props = {}) => {
  await act(async () => {
    ReactDOM.render(
      <TransferList
        directoryName="Album"
        files={files}
        onConvertRequested={noop}
        onSelectionChange={noop}
        {...props}
      />,
      container,
    );
  });
};

const rowOf = (name) =>
  [...container.querySelectorAll('tbody tr')].find((each) =>
    each.querySelector('.transferlist-filename').textContent.includes(name),
  );

const control = (name) =>
  rowOf(name).querySelector('.transferlist-convert .conversion-row');

// the icon's words: its colour, its name, and whether it spins or is greyed
const looks = (name) => control(name).className.split(' ');

describe('the Downloads table, conversion column', () => {
  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('has no conversion column where conversion is off', async () => {
    expect.hasAssertions();

    await mount([finished], { onConvertRequested: undefined });

    expect(container.querySelector('.transferlist-convert')).toBeNull();
  });

  it('offers Convert on a finished audio download whose file is there', async () => {
    expect.hasAssertions();

    await mount([finished]);

    expect(control('01.flac')).not.toBeNull();
    expect(control('01.flac').getAttribute('aria-label')).toBe('Convert');
    expect(looks('01.flac')).toEqual(
      expect.arrayContaining(['grey', 'exchange', 'link']),
    );
  });

  it('offers nothing on a row that cannot be converted and has no status', async () => {
    expect.hasAssertions();

    await mount([
      { ...finished, filename: '@@peer\\Album\\cover.jpg', id: 'b' },
      {
        ...finished,
        filename: '@@peer\\Album\\02.flac',
        id: 'c',
        state: 'InProgress',
      },
      {
        ...finished,
        filename: '@@peer\\Album\\03.flac',
        id: 'd',
        localFileExists: false,
      },
    ]);

    expect(rowOf('cover.jpg').querySelector('.conversion-row')).toBeNull();
    expect(rowOf('02.flac').querySelector('.conversion-row')).toBeNull();
    expect(rowOf('03.flac').querySelector('.conversion-row')).toBeNull();
  });

  it('opens the dialog for the row when its control is pressed', async () => {
    expect.hasAssertions();

    const onConvertRequested = jest.fn();

    await mount([finished], { onConvertRequested });

    await act(async () => {
      control('01.flac').click();
    });

    expect(onConvertRequested).toHaveBeenCalledWith([finished]);
  });

  describe.each([
    ['queued', 'hourglass half', 'grey', true, 0],
    ['converting', 'spinner', 'grey', true, 0],
    ['done', 'exchange', 'green', false, 1],
    ['left', 'exchange', 'grey', false, 1],
    ['refused', 'ban', 'orange', false, 1],
    ['failed', 'exchange', 'red', false, 1],
  ])('a row reported %s', (state, icon, color, busy, opens) => {
    it('draws its own icon and colour, and greys a busy one out of reach', async () => {
      expect.hasAssertions();

      const onConvertRequested = jest.fn();

      await mount([{ ...finished, ...status(state) }], { onConvertRequested });

      const words = looks('01.flac');

      expect(words).toEqual(
        expect.arrayContaining([color, ...icon.split(' ')]),
      );
      expect(words.includes('disabled')).toBe(busy);
      expect(words.includes('link')).toBe(!busy);
      expect(words.includes('loading')).toBe(state === 'converting');

      await act(async () => {
        control('01.flac').click();
      });

      expect(onConvertRequested).toHaveBeenCalledTimes(opens);
    });
  });

  it('keeps showing where a conversion stands for a file that is gone, and opens nothing', async () => {
    expect.hasAssertions();

    const onConvertRequested = jest.fn();
    const gone = {
      ...finished,
      ...status('done'),
      localFileExists: false,
    };

    await mount([gone], { onConvertRequested });

    expect(looks('01.flac')).toEqual(expect.arrayContaining(['green']));

    await act(async () => {
      control('01.flac').click();
    });

    expect(onConvertRequested).not.toHaveBeenCalled();
  });
});

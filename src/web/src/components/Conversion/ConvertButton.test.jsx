import { ConvertButton } from './Conversion';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

/*
 * The selection's Convert button, pressed: which rows it opens the dialog for.
 */

const finished = (name) => ({
  direction: 'Download',
  filename: `@@peer\\Album\\${name}`,
  id: name,
  localFilename: `/downloads/Album/${name}`,
  state: 'Completed, Succeeded',
});

let container = null;

const mount = async (rows, props = {}) => {
  await act(async () => {
    ReactDOM.render(
      <ConvertButton
        onConvertRequested={() => {}}
        rows={rows}
        {...props}
      />,
      container,
    );
  });
};

describe('ConvertButton pressed', () => {
  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('opens the dialog for only the rows that can be converted', async () => {
    expect.hasAssertions();

    const onConvertRequested = jest.fn();
    const audio = finished('01.flac');

    await mount(
      [
        audio,
        finished('cover.jpg'),
        { ...finished('02.flac'), state: 'InProgress' },
        { ...finished('03.flac'), localFileExists: false },
      ],
      { onConvertRequested },
    );

    expect(container.textContent).toBe('Convert');

    await act(async () => {
      container.querySelector('button').click();
    });

    expect(onConvertRequested).toHaveBeenCalledWith([audio]);
  });

  it('is not offered for a selection with nothing to convert', async () => {
    expect.hasAssertions();

    await mount([finished('cover.jpg'), finished('notes.txt')]);

    expect(container.innerHTML).toBe('');
  });

  it('is not offered for no selection', async () => {
    expect.hasAssertions();

    await mount([]);

    expect(container.innerHTML).toBe('');
  });

  it('says what it is given, as a group’s button says how many', async () => {
    expect.hasAssertions();

    await mount([finished('01.flac')], { content: 'Convert all' });

    expect(container.textContent).toBe('Convert all');
  });
});

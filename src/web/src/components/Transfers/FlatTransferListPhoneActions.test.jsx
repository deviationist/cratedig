import FlatTransferList from './FlatTransferList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

// an editor no test here draws, shipped as modules Jest cannot load
jest.mock('../Shared/CodeEditor', () => 'div');

// a phone: the layout the media query in FlatTransferList asks about
jest.mock('react-responsive', () => ({ useMediaQuery: () => true }));

// every row drawn: see the same mock in Search/FlatFileList.test.jsx
jest.mock('@tanstack/react-virtual', () => ({
  useVirtualizer: ({ count, getItemKey }) => ({
    getTotalSize: () => count * 37,
    getVirtualItems: () =>
      Array.from({ length: count }, (_, index) => ({
        end: (index + 1) * 37,
        index,
        key: getItemKey(index),
        start: index * 37,
      })),
    measureElement: () => {},
    options: { scrollMargin: 0 },
  }),
}));

/*
 * A selection's actions on a phone: one Actions button opening them one above
 * the other, since the joined group ran past the screen's edge.
 */

const transfer = (id) => ({
  direction: 'Download',
  filename: `@@a\\Album\\0${id} Track.flac`,
  id,
  length: 200,
  size: 20_000_000,
  state: 'Completed, Succeeded',
  username: 'a',
});

const users = [
  {
    directories: [
      { directory: '@@a\\Album', files: [transfer('1'), transfer('2')] },
    ],
    username: 'a',
  },
];

const noop = () => {};

let container = null;
let footer = null;

const mount = async (onRemoveAll) => {
  await act(async () => {
    ReactDOM.render(
      <MemoryRouter>
        <FlatTransferList
          direction="download"
          onCancelAll={noop}
          onPlaceInQueueRequested={noop}
          onRemoveAll={onRemoveAll}
          onRemoveRequested={noop}
          onRetryAll={noop}
          onRetryRequested={noop}
          total={2}
          users={users}
        />
      </MemoryRouter>,
      container,
    );
  });
};

const click = async (element) => {
  await act(async () => {
    element.click();
  });
};

const menu = () => document.querySelector('.flatlist-bulk-menu');

describe('a selection on a phone', () => {
  beforeEach(() => {
    window.localStorage.clear();
    container = document.createElement('div');
    footer = document.createElement('div');
    footer.id = 'footer-action-slot';
    document.body.append(container, footer);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    footer.remove();
  });

  it('offers its actions behind one Actions button', async () => {
    expect.hasAssertions();

    const onRemoveAll = jest.fn();
    await mount(onRemoveAll);
    await click(container.querySelector('tbody .flatlist-selector input'));

    const bar = footer.querySelector('.flatlist-bulk');
    expect(bar.textContent).toContain('1 selected');
    expect(bar.querySelector('.or')).toBeNull();
    expect(menu()).toBeNull();

    const actions = [...bar.querySelectorAll('button')].find(
      (button) => button.textContent === 'Actions',
    );
    await click(actions);

    const offered = [...menu().querySelectorAll('button')].map(
      (button) => button.textContent,
    );
    expect(offered).toContain('Remove');

    await click(
      [...menu().querySelectorAll('button')].find(
        (button) => button.textContent === 'Remove',
      ),
    );

    expect(onRemoveAll).toHaveBeenCalledWith([
      expect.objectContaining({ id: '1' }),
    ]);
    expect(menu()).toBeNull();
  });
});

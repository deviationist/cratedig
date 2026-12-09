import FlatTransferList from './FlatTransferList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

// an editor no test here draws, shipped as modules Jest cannot load
jest.mock('../Shared/CodeEditor', () => 'div');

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
 * Grouping in the Downloads table: ticking a group ticks every copy, which is
 * what Compare, Convert, Send and Remove then act on.
 */

const transfer = (id, username, overrides = {}) => ({
  direction: 'Download',
  filename: `@@${username}\\Album\\01 Track.flac`,
  id,
  length: 200,
  size: 20_000_000,
  state: 'Completed, Succeeded',
  username,
  ...overrides,
});

const users = [
  {
    directories: [
      {
        directory: '@@a\\Album',
        files: [transfer('1', 'a'), transfer('2', 'a', { size: 7 })],
      },
    ],
    username: 'a',
  },
  {
    directories: [{ directory: '@@b\\Album', files: [transfer('3', 'b')] }],
    username: 'b',
  },
];

const noop = () => {};

let container = null;
let footer = null;

const mount = async () => {
  await act(async () => {
    ReactDOM.render(
      <MemoryRouter>
        <FlatTransferList
          direction="download"
          onCancelAll={noop}
          onPlaceInQueueRequested={noop}
          onRemoveAll={noop}
          onRemoveRequested={noop}
          onRetryAll={noop}
          onRetryRequested={noop}
          total={3}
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

const groupRows = () => container.querySelectorAll('tr.flatlist-group-row');
const memberRows = () => container.querySelectorAll('tbody tr.flatlist-member');

describe('grouping the Downloads table', () => {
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

  it('groups the same file downloaded twice', async () => {
    expect.hasAssertions();

    await mount();
    await click(container.querySelector('.flatlist-group-toggle'));

    expect(groupRows()).toHaveLength(1);
    expect(groupRows()[0].textContent).toContain('2 files from 2 peers');
    expect(
      JSON.parse(
        window.localStorage.getItem('slskd-transfers-grouping-download'),
      ).on,
    ).toBe(true);
  });

  it('selects every copy when a group is ticked', async () => {
    expect.hasAssertions();

    await mount();
    await click(container.querySelector('.flatlist-group-toggle'));
    await click(groupRows()[0].querySelector('.flatlist-selector input'));

    expect(footer.querySelector('.flatlist-bulk').textContent).toContain(
      '2 selected',
    );

    await click(groupRows()[0].querySelector('.flatlist-group-head'));

    expect(
      [...memberRows()].map(
        (tr) => tr.querySelector('.flatlist-selector input').checked,
      ),
    ).toEqual([true, true]);
  });
});

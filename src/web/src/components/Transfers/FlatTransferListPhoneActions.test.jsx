import FlatTransferList from './FlatTransferList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

// an editor no test here draws, shipped as modules Jest cannot load
jest.mock('../Shared/CodeEditor', () => 'div');

// a phone, or not: the layout the media query in FlatTransferList asks about
let mockPhone = true;
jest.mock('react-responsive', () => ({ useMediaQuery: () => mockPhone }));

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
 * A selection's actions on a phone, and wherever the joined group would run
 * past the window's edge: one Actions button opening them one above the other.
 */

const transfer = (id, overrides = {}) => ({
  direction: 'Download',
  filename: `@@a\\Album\\0${id} Track.flac`,
  id,
  length: 200,
  size: 20_000_000,
  state: 'Completed, Succeeded',
  username: 'a',
  ...overrides,
});

const users = [
  {
    directories: [
      {
        directory: '@@a\\Album',
        files: [transfer('1', { bpm: 128 }), transfer('2')],
      },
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

// a row's tempo cell, by the download's id
const bpm = (id) =>
  container.querySelector(`tr[data-id="${id}"] td.flatlist-bpm`);

const actionsButton = () =>
  [...footer.querySelectorAll('button')].find(
    (button) => button.textContent === 'Actions',
  );

// how wide the window is, and how wide the bar's contents would be
const layout = ({ bar, window: width }) => {
  Object.defineProperty(document.documentElement, 'clientWidth', {
    configurable: true,
    value: width,
  });
  Object.defineProperty(HTMLElement.prototype, 'scrollWidth', {
    configurable: true,
    get() {
      return this.classList.contains('flatlist-bulk') ? bar : 0;
    },
  });
};

describe('a selection on a phone', () => {
  beforeEach(() => {
    mockPhone = true;
    layout({ bar: 0, window: 0 });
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

  it('gives way to the menu on a wider screen where the group does not fit, and comes back', async () => {
    expect.hasAssertions();

    mockPhone = false;
    layout({ bar: 900, window: 880 });

    await mount(jest.fn());
    await click(container.querySelector('tbody .flatlist-selector input'));

    expect(actionsButton()).toBeDefined();

    layout({ bar: 900, window: 1_200 });
    await act(async () => {
      window.dispatchEvent(new Event('resize'));
    });

    expect(actionsButton()).toBeUndefined();
    expect(footer.textContent).toContain('Remove');
  });

  it('names the tempo’s unit on a card with a tempo, and not on one without', async () => {
    expect.hasAssertions();
    await mount(noop);

    expect(bpm('1').textContent).toBe('128.00 BPM');
    // no tempo measured or tagged: the card shows nothing, not "BPM" alone
    expect(bpm('2').textContent).toBe('');
    expect(bpm('2').querySelector('.flatlist-bpm-unit')).toBeNull();
  });
});

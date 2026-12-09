import { fileKey } from '../../lib/searches';
import FlatFileList from './FlatFileList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

// an editor no test here draws, shipped as modules Jest cannot load
jest.mock('../Shared/CodeEditor', () => 'div');

/*
 * Every row drawn. jsdom lays nothing out, so the real virtualiser sees a
 * window of no height and draws nothing; what is under test here is which
 * rows there are, not which of them are on screen.
 */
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
 * The grouping tests: the Group control in the search results table, what it
 * draws, and what ticking a group selects.
 */

const row = (username, overrides = {}) => {
  const file = {
    bitDepth: 16,
    bitRate: 900,
    filename: '@@share\\Album\\01 Track.flac',
    hasFreeUploadSlot: true,
    length: 200,
    locked: false,
    queueLength: 0,
    sampleRate: 44_100,
    size: 20_000_000,
    uploadSpeed: 1_000,
    username,
    ...overrides,
  };

  return { ...file, key: fileKey(file) };
};

// three peers with the same file -- the fastest is "quick" -- and one other
const rows = [
  row('slow'),
  row('quick', { uploadSpeed: 9_000 }),
  row('middling', { uploadSpeed: 4_000 }),
  row('other', { filename: '@@share\\Album\\02 Else.mp3', size: 5 }),
];

let container = null;
let footer = null;

const mount = async () => {
  await act(async () => {
    ReactDOM.render(
      <MemoryRouter>
        <FlatFileList
          disabled={false}
          rows={rows}
          searchId="search-1"
          total={rows.length}
        />
      </MemoryRouter>,
      container,
    );
  });
};

const unmount = () => ReactDOM.unmountComponentAtNode(container);

const click = async (element) => {
  await act(async () => {
    element.click();
  });
};

const groupButton = () => container.querySelector('.flatlist-group-toggle');
const groupRows = () => container.querySelectorAll('tr.flatlist-group-row');
const fileRows = () => container.querySelectorAll('tbody tr[data-filename]');
const memberRows = () => container.querySelectorAll('tbody tr.flatlist-member');
const boxOf = (tr) => tr.querySelector('.flatlist-selector input');
const head = () => groupRows()[0].querySelector('.flatlist-group-head');

describe('grouping the search results table', () => {
  beforeEach(() => {
    window.localStorage.clear();
    container = document.createElement('div');
    footer = document.createElement('div');
    footer.id = 'footer-action-slot';
    document.body.append(container, footer);
  });

  afterEach(() => {
    unmount();
    container.remove();
    footer.remove();
  });

  it('is off until switched on', async () => {
    expect.hasAssertions();

    await mount();

    expect(groupButton()).not.toBeNull();
    expect(groupButton().className).not.toContain('active');
    expect(groupRows()).toHaveLength(0);
    expect(fileRows()).toHaveLength(4);
  });

  it('groups the rows when switched on, folded', async () => {
    expect.hasAssertions();

    await mount();
    await click(groupButton());

    // one group of three, and the odd file out drawn as a plain row
    expect(groupRows()).toHaveLength(1);
    expect(groupRows()[0].textContent).toContain('3 files from 3 peers');
    expect(groupRows()[0].textContent).toContain('best quick');
    expect(fileRows()).toHaveLength(1);
    expect(fileRows()[0].dataset.username).toBe('other');
  });

  it('opens and closes a group', async () => {
    expect.hasAssertions();

    await mount();
    await click(groupButton());

    await click(head());

    expect(memberRows()).toHaveLength(3);
    expect(head().getAttribute('aria-expanded')).toBe('true');

    await click(head());

    expect(memberRows()).toHaveLength(0);
  });

  it('selects the best copy when a group is ticked', async () => {
    expect.hasAssertions();

    await mount();
    await click(groupButton());
    await click(boxOf(groupRows()[0]));

    // one file to download, not three copies of it
    expect(footer.textContent).toContain('1 file,');

    await click(head());

    const ticked = [...memberRows()]
      .filter((tr) => boxOf(tr).checked)
      .map((tr) => tr.dataset.username);

    expect(ticked).toEqual(['quick']);

    // and unticking it lets the group go again
    await click(boxOf(groupRows()[0]));

    expect(footer.textContent).toBe('');
  });

  it('remembers the choice', async () => {
    expect.hasAssertions();

    await mount();
    await click(groupButton());
    unmount();
    await mount();

    expect(groupRows()).toHaveLength(1);
    expect(
      JSON.parse(window.localStorage.getItem('slskd-search-grouping')).on,
    ).toBe(true);
  });
});

import AppContext from '../../AppContext';
import SearchDetail from './SearchDetail';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

// an editor no test here draws, shipped as modules Jest cannot load
jest.mock('../../Shared/CodeEditor', () => 'div');

jest.mock('../../../lib/transfers', () => ({
  ...jest.requireActual('../../../lib/transfers'),
  getAll: jest.fn(),
}));

jest.mock('../../../lib/watches', () => ({
  ...jest.requireActual('../../../lib/watches'),
  get: jest.fn(),
}));

jest.mock('../../../lib/searches', () => ({
  ...jest.requireActual('../../../lib/searches'),
  getResponses: jest.fn(),
  getStatus: jest.fn(),
}));

jest.mock('../../../lib/toast', () => ({
  toast: Object.assign(jest.fn(), { success: jest.fn() }),
}));

const { getAll: getTransfers } = jest.requireMock('../../../lib/transfers');
const { get: getWatch } = jest.requireMock('../../../lib/watches');
const { getResponses, getStatus } = jest.requireMock('../../../lib/searches');

/*
 * Save as default: the filter box's contents become the filter new searches
 * open with, in this browser, over the server's searches.default_filter until
 * Reset clears it.
 */

const STORED = 'slskd-search-default-filter';
const SERVER = '-.jpg -.png';

const searchOf = (id) => ({
  fileCount: 1,
  id,
  isComplete: false,
  lockedFileCount: 0,
  responseCount: 1,
  searchText: 'something',
  startedAt: '2026-12-09T10:00:00Z',
  state: 'InProgress',
});

const response = {
  fileCount: 1,
  files: [
    {
      bitRate: 320,
      filename: '@@s\\Album\\01 One.mp3',
      length: 200,
      size: 8e6,
    },
  ],
  hasFreeUploadSlot: true,
  lockedFileCount: 0,
  lockedFiles: [],
  queueLength: 0,
  uploadSpeed: 1_000,
  username: 'someone',
};

// the hub answers the subscription with one peer, so the options are drawn
const hub = () => ({
  invoke: jest.fn(async (method, id) =>
    method === 'Subscribe'
      ? { complete: false, from: 0, responses: [response], searchId: id }
      : undefined,
  ),
  off: jest.fn(),
  on: jest.fn(),
});

const click = (element) =>
  act(async () => {
    element.click();
  });

describe('SearchDetail, the default filter', () => {
  let container;

  beforeEach(() => {
    window.localStorage.clear();
    container = document.createElement('div');
    document.body.append(container);

    getTransfers.mockResolvedValue([]);
    getWatch.mockRejectedValue(new Error('not found'));
    getResponses.mockResolvedValue([]);
    getStatus.mockImplementation(async ({ id }) => searchOf(id));
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  const render = (id = 'search-1', serverFilter = SERVER) =>
    act(async () => {
      ReactDOM.render(
        <AppContext.Provider
          value={{ options: { searches: { defaultFilter: serverFilter } } }}
        >
          <MemoryRouter>
            <SearchDetail
              hub={hub()}
              hubReconnects={0}
              search={searchOf(id)}
            />
          </MemoryRouter>
        </AppContext.Provider>,
        container,
      );
    });

  // a new search, drawn from nothing
  const remount = async (id, serverFilter) => {
    ReactDOM.unmountComponentAtNode(container);
    await render(id, serverFilter);
  };

  const box = () => container.querySelector('.search-filter input');
  const save = () => container.querySelector('.search-filter-save');
  const reset = () => container.querySelector('.search-filter-reset');

  const type = (value) =>
    act(async () => {
      const setter = Object.getOwnPropertyDescriptor(
        window.HTMLInputElement.prototype,
        'value',
      ).set;
      setter.call(box(), value);
      box().dispatchEvent(new Event('input', { bubbles: true }));
    });

  it("opens with the server's default when none is saved", async () => {
    expect.hasAssertions();

    await render();

    expect(box().value).toBe(SERVER);
    expect(save().querySelector('.icon.outline')).not.toBeNull();
    expect(reset()).toBeNull();
  });

  it('saves the filter, and a new search opens with it', async () => {
    expect.hasAssertions();

    await render('search-1');
    await type('islossless -live');
    await click(save());

    expect(JSON.parse(window.localStorage.getItem(STORED))).toBe(
      'islossless -live',
    );
    expect(save().querySelector('.icon.outline')).toBeNull();
    expect(reset()).not.toBeNull();

    await remount('search-2');

    expect(box().value).toBe('islossless -live');
  });

  it("wins over the server's", async () => {
    expect.hasAssertions();

    window.localStorage.setItem(STORED, JSON.stringify('minbitrate:320'));

    await render('search-1', '-.jpg');

    expect(box().value).toBe('minbitrate:320');
  });

  it('keeps a saved empty filter: open with none', async () => {
    expect.hasAssertions();

    await render();
    await type('');
    await click(save());
    await remount('search-2');

    expect(window.localStorage.getItem(STORED)).toBe('""');
    expect(box().value).toBe('');
  });

  it("resets to the server's", async () => {
    expect.hasAssertions();

    window.localStorage.setItem(STORED, JSON.stringify('islossless'));

    await render();

    expect(box().value).toBe('islossless');

    await click(reset());

    expect(window.localStorage.getItem(STORED)).toBeNull();
    expect(box().value).toBe(SERVER);
    expect(reset()).toBeNull();

    await remount('search-2');

    expect(box().value).toBe(SERVER);
  });

  it("falls back to the server's on a value it did not write", async () => {
    expect.hasAssertions();

    window.localStorage.setItem(STORED, '{"filter":');
    await render();
    expect(box().value).toBe(SERVER);

    window.localStorage.setItem(STORED, '42');
    await remount('search-2');
    expect(box().value).toBe(SERVER);
    expect(reset()).toBeNull();
  });

  it("falls back to the server's where storage cannot be read", async () => {
    expect.hasAssertions();

    const getItem = jest
      .spyOn(Storage.prototype, 'getItem')
      .mockImplementation(() => {
        throw new Error('blocked');
      });

    try {
      await render();

      expect(box().value).toBe(SERVER);
    } finally {
      getItem.mockRestore();
    }
  });
});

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

const { getAll: getTransfers } = jest.requireMock('../../../lib/transfers');
const { get: getWatch } = jest.requireMock('../../../lib/watches');
const { getResponses, getStatus } = jest.requireMock('../../../lib/searches');

/*
 * Hide Locked Results and Hide Results with No Free Slots are remembered in
 * this browser: the last state chosen holds for the next search and across a
 * reload, and with nothing stored they start as they always have (locked
 * hidden, no-slot shown).
 */

const HIDE_LOCKED = 'slskd-search-hide-locked';
const HIDE_NO_SLOTS = 'slskd-search-hide-no-free-slots';

const file = (filename) => ({
  bitRate: 320,
  filename,
  length: 200,
  size: 8_000_000,
});

const response = (username, hasFreeUploadSlot) => ({
  fileCount: 1,
  files: [file('@@s\\Album\\01 One.mp3')],
  hasFreeUploadSlot,
  lockedFileCount: 0,
  lockedFiles: [],
  queueLength: 0,
  uploadSpeed: 1_000,
  username,
});

const searchOf = (id) => ({
  fileCount: 2,
  id,
  isComplete: false,
  lockedFileCount: 0,
  responseCount: 2,
  searchText: 'something',
  startedAt: '2026-12-09T10:00:00Z',
  state: 'InProgress',
});

// the hub answers the subscription with one peer with a free slot, one without
const hub = () => ({
  invoke: jest.fn(async (method, id) =>
    method === 'Subscribe'
      ? {
          complete: false,
          from: 0,
          responses: [response('free', true), response('busy', false)],
          searchId: id,
        }
      : undefined,
  ),
  off: jest.fn(),
  on: jest.fn(),
});

describe('SearchDetail, remembered toggles', () => {
  let container;

  beforeEach(() => {
    window.localStorage.clear();
    // the card view, so each peer is one card to count
    window.localStorage.setItem('slskd-search-flat-results', 'false');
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

  const render = (id = 'search-1') =>
    act(async () => {
      ReactDOM.render(
        <MemoryRouter>
          <SearchDetail
            hub={hub()}
            hubReconnects={0}
            search={searchOf(id)}
          />
        </MemoryRouter>,
        container,
      );
    });

  // a reload: the page is drawn again from nothing
  const remount = async (id) => {
    ReactDOM.unmountComponentAtNode(container);
    await render(id);
  };

  const toggle = (className) => container.querySelector(`.${className}`);

  const isOn = (className) => toggle(className).querySelector('input').checked;

  const click = (className) =>
    act(async () => {
      toggle(className).querySelector('input').click();
    });

  const cards = () => container.querySelectorAll('.result-card').length;

  it('starts as before when nothing is stored', async () => {
    expect.hasAssertions();

    await render();

    expect(isOn('search-options-hide-locked')).toBe(true);
    expect(isOn('search-options-hide-no-slots')).toBe(false);
    expect(cards()).toBe(2);
  });

  it('stores each toggle when it is used', async () => {
    expect.hasAssertions();

    await render();
    await click('search-options-hide-locked');
    await click('search-options-hide-no-slots');

    expect(isOn('search-options-hide-locked')).toBe(false);
    expect(isOn('search-options-hide-no-slots')).toBe(true);
    expect(window.localStorage.getItem(HIDE_LOCKED)).toBe('false');
    expect(window.localStorage.getItem(HIDE_NO_SLOTS)).toBe('true');
    expect(cards()).toBe(1);
  });

  it('keeps the last state on a reload', async () => {
    expect.hasAssertions();

    await render();
    await click('search-options-hide-locked');
    await click('search-options-hide-no-slots');
    await remount('search-1');

    expect(isOn('search-options-hide-locked')).toBe(false);
    expect(isOn('search-options-hide-no-slots')).toBe(true);
    expect(cards()).toBe(1);
  });

  it('keeps the last state for another search', async () => {
    expect.hasAssertions();

    await render('search-1');
    await click('search-options-hide-no-slots');
    await remount('search-2');

    expect(isOn('search-options-hide-no-slots')).toBe(true);
    expect(cards()).toBe(1);
  });

  it('restores what is stored', async () => {
    expect.hasAssertions();

    window.localStorage.setItem(HIDE_LOCKED, 'false');
    window.localStorage.setItem(HIDE_NO_SLOTS, 'true');

    await render();

    expect(isOn('search-options-hide-locked')).toBe(false);
    expect(isOn('search-options-hide-no-slots')).toBe(true);
  });

  it('falls back to the default on a value it did not write', async () => {
    expect.hasAssertions();

    window.localStorage.setItem(HIDE_LOCKED, 'yes');
    window.localStorage.setItem(HIDE_NO_SLOTS, '{"on":');

    await render();

    expect(isOn('search-options-hide-locked')).toBe(true);
    expect(isOn('search-options-hide-no-slots')).toBe(false);
    expect(cards()).toBe(2);
  });

  it('falls back to the default where storage cannot be read', async () => {
    expect.hasAssertions();

    const getItem = jest
      .spyOn(Storage.prototype, 'getItem')
      .mockImplementation(() => {
        throw new Error('blocked');
      });

    try {
      await render();

      expect(isOn('search-options-hide-locked')).toBe(true);
      expect(isOn('search-options-hide-no-slots')).toBe(false);
    } finally {
      getItem.mockRestore();
    }
  });
});

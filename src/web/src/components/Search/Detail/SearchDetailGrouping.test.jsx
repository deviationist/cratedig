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
 * The Group control belongs to the table: it is drawn in the table's own bar,
 * and the card view neither shows it nor changes when grouping is on.
 */

const file = (filename) => ({
  bitRate: 320,
  filename,
  length: 200,
  size: 8_000_000,
});

const response = (username) => ({
  fileCount: 2,
  files: [file('@@s\\Album\\01 One.mp3'), file('@@s\\Album\\02 Two.mp3')],
  hasFreeUploadSlot: true,
  lockedFileCount: 0,
  lockedFiles: [],
  queueLength: 0,
  uploadSpeed: 1_000,
  username,
});

const search = {
  fileCount: 4,
  id: 'search-1',
  isComplete: false,
  lockedFileCount: 0,
  responseCount: 2,
  searchText: 'something',
  startedAt: '2026-12-09T10:00:00Z',
  state: 'InProgress',
};

// the hub answers the subscription with every response there is
const hub = () => ({
  invoke: jest.fn(async (method, id) =>
    method === 'Subscribe'
      ? {
          complete: false,
          from: 0,
          responses: [response('one'), response('two')],
          searchId: id,
        }
      : undefined,
  ),
  off: jest.fn(),
  on: jest.fn(),
});

describe('SearchDetail, grouping', () => {
  let container;

  beforeEach(() => {
    window.localStorage.clear();
    container = document.createElement('div');
    document.body.append(container);

    getTransfers.mockResolvedValue([]);
    getWatch.mockRejectedValue(new Error('not found'));
    getResponses.mockResolvedValue([]);
    getStatus.mockResolvedValue(search);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  const render = () =>
    act(async () => {
      ReactDOM.render(
        <MemoryRouter>
          <SearchDetail
            hub={hub()}
            hubReconnects={0}
            search={search}
          />
        </MemoryRouter>,
        container,
      );
    });

  it('offers Group in the table view', async () => {
    expect.hasAssertions();

    window.localStorage.setItem('slskd-search-flat-results', 'true');

    await render();

    expect(container.querySelector('.flatlist-group-toggle')).not.toBeNull();
  });

  it('leaves the card view as it was, grouping on or not', async () => {
    expect.hasAssertions();

    window.localStorage.setItem('slskd-search-flat-results', 'false');
    window.localStorage.setItem(
      'slskd-search-grouping',
      JSON.stringify({ by: ['ext'], on: true }),
    );

    await render();

    expect(container.querySelector('.flatlist-group-toggle')).toBeNull();
    expect(container.querySelector('.flatlist-group-row')).toBeNull();
    expect(container.querySelectorAll('.result-card')).toHaveLength(2);
  });
});

import SearchDetail from './SearchDetail';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// an editor no test here draws, shipped as modules Jest cannot load
jest.mock('../../Shared/CodeEditor', () => 'div');

jest.mock('../../../lib/transfers', () => ({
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

// the search hub as the page uses it: subscribe, and hear the chunks
const fakeHub = () => ({
  invoke: jest.fn(async (method, id) =>
    method === 'Subscribe'
      ? { complete: false, from: 0, responses: [], searchId: id }
      : undefined,
  ),
  off: jest.fn(),
  on: jest.fn(),
});

const search = {
  fileCount: 0,
  id: 'search-1',
  isComplete: false,
  lockedFileCount: 0,
  responseCount: 0,
  searchText: 'something',
  startedAt: '2026-12-09T10:00:00Z',
  state: 'InProgress',
};

const subscribes = (hub) =>
  hub.invoke.mock.calls.filter(([method]) => method === 'Subscribe');

describe('SearchDetail', () => {
  let container;

  beforeEach(() => {
    jest.useFakeTimers();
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
    jest.useRealTimers();
  });

  const render = (hub, hubReconnects) =>
    act(async () => {
      ReactDOM.render(
        <SearchDetail
          hub={hub}
          hubReconnects={hubReconnects}
          search={search}
        />,
        container,
      );
    });

  it('subscribes to a running search once', async () => {
    expect.hasAssertions();

    const hub = fakeHub();

    await render(hub, 0);
    await render(hub, 0);

    expect(subscribes(hub)).toHaveLength(1);
    expect(hub.invoke).toHaveBeenCalledWith('Subscribe', 'search-1');
  });

  it('subscribes again after the hub reconnects, without unsubscribing', async () => {
    expect.hasAssertions();

    const hub = fakeHub();

    await render(hub, 0);
    await render(hub, 1);

    // the subscription went with the connection that dropped
    expect(subscribes(hub)).toHaveLength(2);
    expect(hub.invoke).not.toHaveBeenCalledWith('Unsubscribe', 'search-1');
  });
});

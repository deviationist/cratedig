import {
  HINT_AFTER,
  HubStatus,
  LOST_AFTER,
  superviseHub,
} from '../lib/hubSupervisor';
import ConnectionNotice from './ConnectionNotice';
import React, { useEffect, useMemo, useState } from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// a hub connection that can be dropped, and refuses to start while `down`
const fakeConnection = () => {
  let closed;
  const connection = {
    down: false,
    drop: () => closed?.(new Error('WebSocket closed with status code: 1006')),
    onclose: (callback) => {
      closed = callback;
    },
    start: jest.fn(async () => {
      if (connection.down) {
        throw new Error('Failed to fetch');
      }
    }),
    stop: jest.fn(async () => {}),
  };

  return connection;
};

const advance = (ms) =>
  act(async () => {
    jest.advanceTimersByTime(ms);
  });

// the notice as the application shows it: fed by a supervised connection
const Page = ({ connection }) => {
  const [status, setStatus] = useState(HubStatus.stopped);
  const supervisor = useMemo(
    () => superviseHub(connection, { onStatus: setStatus, target: null }),
    [connection],
  );
  const handleRetry = supervisor.retryNow;

  useEffect(() => {
    supervisor.start();
    return () => {
      supervisor.stop();
    };
  }, [supervisor]);

  return (
    <ConnectionNotice
      onRetry={handleRetry}
      status={status}
    />
  );
};

describe('ConnectionNotice', () => {
  let container;
  let connection;

  beforeEach(() => {
    jest.useFakeTimers();
    jest.spyOn(console, 'debug').mockImplementation(() => {});
    container = document.createElement('div');
    document.body.append(container);
    connection = fakeConnection();
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    jest.useRealTimers();
    jest.restoreAllMocks();
  });

  const render = () =>
    act(async () => {
      ReactDOM.render(<Page connection={connection} />, container);
    });

  it('shows nothing while connected', async () => {
    expect.hasAssertions();

    await render();

    expect(container.textContent).toBe('');
  });

  it('shows nothing for a brief drop', async () => {
    expect.hasAssertions();

    await render();

    connection.down = true;
    await act(async () => connection.drop());
    await advance(1_000);
    connection.down = false;
    await advance(HINT_AFTER);

    expect(container.textContent).toBe('');
    expect(container.textContent).not.toContain('Lost connection');
  });

  it('hints, then says the connection is lost, while it stays down', async () => {
    expect.hasAssertions();

    await render();

    connection.down = true;
    await act(async () => connection.drop());
    await advance(HINT_AFTER);

    expect(container.textContent).toBe('Reconnecting…');

    await advance(LOST_AFTER - HINT_AFTER);

    expect(container.textContent).toContain('Lost connection to cratedig');
  });

  it('goes once the connection is back, and Retry now tries at once', async () => {
    expect.hasAssertions();

    await render();

    connection.down = true;
    await act(async () => connection.drop());
    await advance(LOST_AFTER);
    const tries = connection.start.mock.calls.length;

    connection.down = false;
    await act(async () => {
      container.querySelector('button').click();
    });

    expect(connection.start.mock.calls).toHaveLength(tries + 1);
    expect(container.textContent).toBe('');
  });
});

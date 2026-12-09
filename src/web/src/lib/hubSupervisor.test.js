import {
  HINT_AFTER,
  HubStatus,
  LOST_AFTER,
  MAX_DELAY,
  retryDelay,
  superviseHub,
} from './hubSupervisor';

/*
 * A hub connection as far as the supervisor uses it: start, stop, and the
 * close callback, which `drop` calls as SignalR does when the socket goes.
 */
const fakeConnection = () => {
  let closed;

  return {
    drop: (error = new Error('WebSocket closed with status code: 1006')) =>
      closed?.(error),
    onclose: (callback) => {
      closed = callback;
    },
    start: jest.fn().mockResolvedValue(undefined),
    stop: jest.fn().mockResolvedValue(undefined),
  };
};

// a window: `online` on it, `visibilitychange` on its document
const fakeWindow = () => {
  const target = new EventTarget();
  target.document = new EventTarget();
  target.document.visibilityState = 'visible';
  return target;
};

// lets the promises the supervisor awaits settle
const settle = async () => {
  for (let index = 0; index < 10; index++) {
    // eslint-disable-next-line no-await-in-loop
    await Promise.resolve();
  }
};

const advance = async (ms) => {
  jest.advanceTimersByTime(ms);
  await settle();
};

const refused = () => Promise.reject(new Error('Failed to fetch'));

// the page going out of view, or back into it
const showPage = (target, visibilityState) => {
  target.document.visibilityState = visibilityState;
  target.document.dispatchEvent(new Event('visibilitychange'));
};

describe('superviseHub', () => {
  let connection;
  let target;
  let statuses;
  let onReconnected;
  let onUnauthorized;
  let checkSession;
  let supervisor;

  beforeEach(() => {
    jest.useFakeTimers();
    jest.spyOn(console, 'debug').mockImplementation(() => {});

    connection = fakeConnection();
    target = fakeWindow();
    statuses = [];
    onReconnected = jest.fn();
    onUnauthorized = jest.fn();
    // the server answers, and the login holds
    checkSession = jest.fn().mockResolvedValue(true);

    supervisor = superviseHub(connection, {
      checkSession,
      onReconnected,
      onStatus: (status) => statuses.push(status),
      onUnauthorized,
      target,
    });
  });

  afterEach(() => {
    jest.useRealTimers();
    jest.restoreAllMocks();
  });

  it('says it is connected once started', async () => {
    expect.hasAssertions();

    await supervisor.start();

    expect(supervisor.status).toBe(HubStatus.connected);
    expect(statuses).toStrictEqual([HubStatus.connected]);
  });

  it('rejects, and does not retry, when the first start fails', async () => {
    expect.hasAssertions();

    connection.start.mockImplementation(refused);

    await expect(supervisor.start()).rejects.toThrow('Failed to fetch');
    await advance(LOST_AFTER * 2);

    expect(connection.start).toHaveBeenCalledTimes(1);
  });

  it('says nothing about a brief drop, and brings the page up to date', async () => {
    expect.hasAssertions();

    await supervisor.start();

    // down for two tries, back on the third
    connection.start
      .mockImplementationOnce(refused)
      .mockImplementationOnce(refused);

    connection.drop();
    await advance(0);
    await advance(retryDelay(1));
    await advance(retryDelay(2));

    expect(connection.start).toHaveBeenCalledTimes(4);
    expect(supervisor.status).toBe(HubStatus.connected);
    expect(onReconnected).toHaveBeenCalledTimes(1);
    // never further than the quiet "dropped": no hint, and no "lost"
    expect(statuses).toStrictEqual([
      HubStatus.connected,
      HubStatus.dropped,
      HubStatus.connected,
    ]);

    // nothing left over to say so later
    await advance(LOST_AFTER * 2);

    expect(statuses).toHaveLength(3);
  });

  it('hints after a few seconds, and says lost only after a sustained failure', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);

    connection.drop();
    await advance(HINT_AFTER - 1);

    expect(supervisor.status).toBe(HubStatus.dropped);

    await advance(1);

    expect(supervisor.status).toBe(HubStatus.reconnecting);

    await advance(LOST_AFTER - HINT_AFTER - 1);

    expect(supervisor.status).toBe(HubStatus.reconnecting);

    await advance(1);

    expect(supervisor.status).toBe(HubStatus.lost);
  });

  it('never gives up, trying no less often than MAX_DELAY', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);

    connection.drop();
    await advance(10 * 60_000);
    const tries = connection.start.mock.calls.length;

    await advance(MAX_DELAY);

    expect(connection.start.mock.calls).toHaveLength(tries + 1);
    expect(supervisor.status).toBe(HubStatus.lost);

    // and comes back from it
    connection.start.mockResolvedValue(undefined);
    await advance(MAX_DELAY);

    expect(supervisor.status).toBe(HubStatus.connected);
    expect(onReconnected).toHaveBeenCalledTimes(1);
  });

  it('goes to sign in when the server no longer takes the login', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);
    checkSession.mockResolvedValue(false);

    connection.drop();
    await advance(0);

    expect(onUnauthorized).toHaveBeenCalledTimes(1);
    expect(supervisor.status).toBe(HubStatus.stopped);

    // and stops there, rather than trying with a login that will not do
    await advance(LOST_AFTER * 2);

    expect(connection.start).toHaveBeenCalledTimes(2);
    expect(onUnauthorized).toHaveBeenCalledTimes(1);
    expect(statuses).not.toContain(HubStatus.lost);
  });

  it('keeps trying while the server cannot be asked about the login', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);
    checkSession.mockImplementation(refused);

    connection.drop();
    await advance(0);
    await advance(retryDelay(1));

    expect(connection.start).toHaveBeenCalledTimes(3);
    expect(onUnauthorized).not.toHaveBeenCalled();
  });

  it('tries at once when the page is back online', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);

    connection.drop();
    // well into the long delays
    await advance(LOST_AFTER);
    const tries = connection.start.mock.calls.length;

    connection.start.mockResolvedValue(undefined);
    target.dispatchEvent(new Event('online'));
    await settle();

    expect(connection.start.mock.calls).toHaveLength(tries + 1);
    expect(supervisor.status).toBe(HubStatus.connected);
    expect(onReconnected).toHaveBeenCalledTimes(1);
  });

  it('tries at once when the page comes back into view, not while hidden', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);

    connection.drop();
    await advance(LOST_AFTER);
    const tries = connection.start.mock.calls.length;

    showPage(target, 'hidden');
    await settle();

    expect(connection.start.mock.calls).toHaveLength(tries);

    connection.start.mockResolvedValue(undefined);
    showPage(target, 'visible');
    await settle();

    expect(connection.start.mock.calls).toHaveLength(tries + 1);
    expect(supervisor.status).toBe(HubStatus.connected);
  });

  it('does nothing on coming back into view while connected', async () => {
    expect.hasAssertions();

    await supervisor.start();

    target.document.dispatchEvent(new Event('visibilitychange'));
    target.dispatchEvent(new Event('online'));
    await settle();

    expect(connection.start).toHaveBeenCalledTimes(1);
  });

  it('retries now on asking', async () => {
    expect.hasAssertions();

    await supervisor.start();
    connection.start.mockImplementation(refused);

    connection.drop();
    await advance(LOST_AFTER);
    const tries = connection.start.mock.calls.length;

    connection.start.mockResolvedValue(undefined);
    await supervisor.retryNow();

    expect(connection.start.mock.calls).toHaveLength(tries + 1);
    expect(supervisor.status).toBe(HubStatus.connected);
  });

  it('does not reconnect a connection the page stopped', async () => {
    expect.hasAssertions();

    await supervisor.start();
    await supervisor.stop();

    // SignalR calls onclose for a stop as well
    connection.drop(undefined);
    await advance(LOST_AFTER * 2);
    target.dispatchEvent(new Event('online'));
    await settle();

    expect(connection.start).toHaveBeenCalledTimes(1);
    expect(connection.stop).toHaveBeenCalledTimes(1);
    expect(supervisor.status).toBe(HubStatus.stopped);
  });
});

describe('retryDelay', () => {
  it('starts at once, and slows to MAX_DELAY', () => {
    expect(retryDelay(0)).toBe(0);
    expect(retryDelay(1)).toBeLessThan(retryDelay(3));
    expect(retryDelay(100)).toBe(MAX_DELAY);
  });
});

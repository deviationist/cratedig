/*
 * Keeps a hub connection up, and says how it is doing.
 *
 * A hub's connection drops for ordinary reasons -- a laptop that slept, a
 * Wi-Fi change, a proxy that closes an idle socket, the server restarting --
 * and almost always comes straight back. So a drop is not news: nothing is
 * shown for HINT_AFTER, then a small "reconnecting" hint, and only after
 * LOST_AFTER of failing does the page say the connection is lost. It never
 * gives up; tries slow down to one every MAX_DELAY.
 *
 * The reconnecting is done here rather than by SignalR's
 * withAutomaticReconnect: that one sleeps out each delay where nothing can
 * wake it, so a page that comes back into view, or back online, would wait
 * for the rest of the delay; and when its schedule ends it closes for good. A
 * connection that was closed can be started again, the same object with the
 * same handlers, so a try here is `connection.start()`.
 *
 * The server sends each hub's state again to a connection that has just
 * started (the hubs' OnConnectedAsync), so whatever is pushed is current
 * after a reconnect without asking; `onReconnected` is for whatever a page
 * asked for itself, such as a search's responses, which go to the
 * connection that subscribed and not to the new one.
 *
 * A try that fails asks the server whether the page's login still holds:
 * after a restart, or a long sleep, it may not, and the hub then fails
 * forever. A server that says no ends the reconnecting, and the page goes to
 * sign in (`onUnauthorized`).
 */

// how long a drop goes unmentioned
export const HINT_AFTER = 5_000;

// how long reconnecting fails before the page says the connection is lost
export const LOST_AFTER = 45_000;

// the wait before each try, from the drop on; then MAX_DELAY for as long as it takes
export const RETRY_DELAYS = [0, 1_000, 2_000, 5_000, 10_000];
export const MAX_DELAY = 15_000;

/**
 * How long to wait before a try.
 * @param {number} attempt - The tries made since the drop, 0 for the first.
 * @returns {number} Milliseconds.
 */
export const retryDelay = (attempt) => RETRY_DELAYS[attempt] ?? MAX_DELAY;

/*
 * What a supervisor reports, through `onStatus`:
 *
 * - connected: up
 * - dropped: down, reconnecting, and not yet worth mentioning
 * - reconnecting: down for HINT_AFTER, still trying
 * - lost: down for LOST_AFTER, still trying
 * - stopped: stopped by the page, or by a login the server no longer takes
 */
export const HubStatus = Object.freeze({
  connected: 'connected',
  dropped: 'dropped',
  lost: 'lost',
  reconnecting: 'reconnecting',
  stopped: 'stopped',
});

/**
 * Keeps `connection` up once started.
 * @param {object} connection - A SignalR HubConnection, built without automatic reconnect.
 * @param {object} [params] - Who to tell, and how to ask.
 * @param {Function} [params.checkSession] - Resolves false when the server no longer takes the page's login; throws when it cannot be asked.
 * @param {Function} [params.onReconnected] - Called after the connection came back.
 * @param {Function} [params.onStatus] - Called with a HubStatus each time it changes.
 * @param {Function} [params.onUnauthorized] - Called when the server refuses the login; the supervisor has stopped.
 * @param {object} [params.target] - Where `online` and `visibilitychange` are heard: the window, in a page.
 * @returns {object} `start` (resolves once connected; rejects, and does not retry, if the first start fails), `stop`, `retryNow` and `status`.
 */
export const superviseHub = (
  connection,
  {
    checkSession = async () => true,
    onReconnected = () => {},
    onStatus = () => {},
    onUnauthorized = () => {},
    target = typeof window === 'undefined' ? undefined : window,
  } = {},
) => {
  let status = HubStatus.stopped;
  let stopped = true;
  let attempt = 0;
  let trying = false;
  let retryTimer;
  let hintTimer;
  let lostTimer;

  const setStatus = (next) => {
    if (status !== next) {
      status = next;
      onStatus(next);
    }
  };

  const clearTimers = () => {
    clearTimeout(retryTimer);
    clearTimeout(hintTimer);
    clearTimeout(lostTimer);
    retryTimer = undefined;
    hintTimer = undefined;
    lostTimer = undefined;
  };

  const isDown = () =>
    !stopped &&
    [HubStatus.dropped, HubStatus.reconnecting, HubStatus.lost].includes(
      status,
    );

  // a try is starting: false when there is nothing to try, or one is on its way
  const begin = () => {
    if (!isDown() || trying) {
      return false;
    }

    clearTimeout(retryTimer);
    retryTimer = undefined;
    trying = true;
    attempt += 1;
    return true;
  };

  const reconnected = () => {
    trying = false;

    // stopped while the try was on its way: the page no longer wants it
    if (stopped) {
      return connection.stop();
    }

    clearTimers();
    attempt = 0;
    setStatus(HubStatus.connected);
    onReconnected();
    return undefined;
  };

  // after a failed try: sign in if the login was refused, otherwise wait for
  // the next (`next` is the try itself, handed in as it is defined below)
  const failed = (loggedIn, next) => {
    trying = false;

    if (!isDown()) {
      return;
    }

    if (loggedIn === false) {
      stopped = true;
      clearTimers();
      setStatus(HubStatus.stopped);
      onUnauthorized();
      return;
    }

    retryTimer = setTimeout(next, retryDelay(attempt));
  };

  const tryNow = async () => {
    if (!begin()) {
      return;
    }

    try {
      await connection.start();
    } catch (error) {
      console.debug('hub reconnect failed', error?.message ?? error);

      let loggedIn;

      try {
        loggedIn = await checkSession();
      } catch {
        // the server does not answer, which says nothing about the login
      }

      failed(loggedIn, tryNow);
      return;
    }

    await reconnected();
  };

  const dropped = (error) => {
    // a stop asked for here, or a connection already being brought back
    if (stopped || isDown()) {
      return;
    }

    console.debug('hub connection dropped', error?.message ?? error);
    attempt = 0;
    setStatus(HubStatus.dropped);
    hintTimer = setTimeout(() => {
      if (status === HubStatus.dropped) setStatus(HubStatus.reconnecting);
    }, HINT_AFTER);
    lostTimer = setTimeout(() => {
      if (isDown()) setStatus(HubStatus.lost);
    }, LOST_AFTER);
    retryTimer = setTimeout(tryNow, retryDelay(attempt));
  };

  connection.onclose(dropped);

  // back in view, or back online: try at once, rather than wait out a delay
  // that was set while there was no point in trying
  const wake = () => {
    if (target?.document?.visibilityState === 'hidden' || !isDown() || trying) {
      return;
    }

    // and from the start of the delays: whatever kept it down may be over
    attempt = 0;
    tryNow();
  };

  const listen = () => {
    target?.addEventListener?.('online', wake);
    target?.document?.addEventListener?.('visibilitychange', wake);
  };

  const unlisten = () => {
    target?.removeEventListener?.('online', wake);
    target?.document?.removeEventListener?.('visibilitychange', wake);
  };

  return {
    retryNow: () => tryNow(),
    start: async () => {
      stopped = false;
      attempt = 0;
      clearTimers();
      listen();

      try {
        await connection.start();
      } catch (error) {
        stopped = true;
        unlisten();
        throw error;
      }

      if (!stopped) {
        setStatus(HubStatus.connected);
      }
    },
    get status() {
      return status;
    },
    stop: async () => {
      stopped = true;
      clearTimers();
      unlisten();
      setStatus(HubStatus.stopped);
      await connection.stop();
    },
  };
};

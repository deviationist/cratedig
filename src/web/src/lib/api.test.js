import { tokenKey } from '../config';
import api from './api';

/*
 * The server, as an axios adapter: `answer(config)` gives the status for a
 * request, and every request is kept, with the login it carried.
 */
const serve = (answer) => {
  const requests = [];

  api.defaults.adapter = async (config) => {
    requests.push({
      authorization: config.headers.Authorization,
      method: config.method,
      url: config.url,
    });

    const status = answer(config);
    const response = {
      config,
      data: { url: config.url },
      headers: {},
      status,
      statusText: String(status),
    };

    if (status >= 200 && status < 300) {
      return response;
    }

    const error = new Error(`Request failed with status code ${status}`);
    error.config = config;
    error.response = response;
    throw error;
  };

  return requests;
};

// accepts only the token the app gives: what a server does once the page's
// old token has expired
const acceptsOnly = (token) => (config) =>
  config.headers.Authorization === `Bearer ${token}` ? 200 : 401;

let postMessage;

// an app that takes `login`, and answers each request for one with
// `answer()`, a moment later
const inApp = (answer) => {
  postMessage = jest.fn(async () => {
    await Promise.resolve();
    window.cratedigLogin(answer());
  });
  window.chrome = { webview: { postMessage } };
  window.cratedigShell = { offers: ['login'], platform: 'windows' };
};

describe('a request the server refuses', () => {
  const original = api.defaults.adapter;
  let reload;
  let location;

  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    sessionStorage.setItem(tokenKey, 'old');

    jest.spyOn(console, 'debug').mockImplementation(() => {});

    reload = jest.fn();
    location = window.location;
    delete window.location;
    window.location = { reload };
  });

  afterEach(() => {
    api.defaults.adapter = original;
    console.debug.mockRestore();
    window.location = location;
    window.cratedigLogin?.(null);
    delete window.chrome;
    delete window.cratedigShell;
    delete window.cratedigLogin;
  });

  describe('in a browser', () => {
    it('logs out and loads the page again, as it always has', async () => {
      expect.hasAssertions();

      const requests = serve(() => 401);

      await expect(api.get('/transfers/downloads')).rejects.toMatchObject({
        response: { status: 401 },
      });

      expect(requests).toHaveLength(1);
      expect(sessionStorage.getItem(tokenKey)).toBeNull();
      expect(reload).toHaveBeenCalledTimes(1);
    });

    it('leaves the session check to whoever asked', async () => {
      expect.hasAssertions();

      serve(() => 401);

      await expect(api.get('/session')).rejects.toMatchObject({
        response: { status: 401 },
      });

      expect(sessionStorage.getItem(tokenKey)).toBe('old');
      expect(reload).not.toHaveBeenCalled();
    });

    it('does the same in an app that does not log the page in again', async () => {
      expect.hasAssertions();

      window.chrome = { webview: { postMessage: jest.fn() } };
      window.cratedigShell = { offers: ['sections'], platform: 'windows' };
      serve(() => 401);

      await expect(api.get('/transfers/downloads')).rejects.toMatchObject({
        response: { status: 401 },
      });

      expect(window.chrome.webview.postMessage).not.toHaveBeenCalled();
      expect(reload).toHaveBeenCalledTimes(1);
    });
  });

  describe('in an app that logs the page in', () => {
    it('is sent again with a new login from the app, with no reload', async () => {
      expect.hasAssertions();

      inApp(() => 'new');
      const requests = serve(acceptsOnly('new'));

      const response = await api.get('/transfers/downloads');

      expect(response.data).toEqual({ url: '/transfers/downloads' });
      expect(requests.map((request) => request.authorization)).toEqual([
        'Bearer old',
        'Bearer new',
      ]);
      expect(postMessage).toHaveBeenCalledTimes(1);
      expect(postMessage).toHaveBeenCalledWith({ action: 'login' });
      expect(sessionStorage.getItem(tokenKey)).toBe('new');
      expect(reload).not.toHaveBeenCalled();
    });

    it('covers the session check and the routes a browser leaves alone', async () => {
      expect.hasAssertions();

      inApp(() => 'new');
      serve(acceptsOnly('new'));

      await expect(api.get('/session')).resolves.toMatchObject({
        status: 200,
      });
      expect(postMessage).toHaveBeenCalledTimes(1);
    });

    it('asks the app once for requests refused together', async () => {
      expect.hasAssertions();

      inApp(() => 'new');
      const requests = serve(acceptsOnly('new'));

      const responses = await Promise.all([
        api.get('/transfers/downloads'),
        api.get('/transfers/uploads'),
        api.put('/searches/1', { again: true }),
      ]);

      expect(responses.map((response) => response.status)).toEqual([
        200, 200, 200,
      ]);
      expect(requests).toHaveLength(6);
      expect(postMessage).toHaveBeenCalledTimes(1);
    });

    it('sends a request refused with a login since replaced again without asking', async () => {
      expect.hasAssertions();

      inApp(() => 'newer');
      const requests = serve((config) => {
        // the page got a new login while the request was on its way
        sessionStorage.setItem(tokenKey, 'new');
        return acceptsOnly('new')(config);
      });

      await expect(api.get('/transfers/downloads')).resolves.toMatchObject({
        status: 200,
      });
      expect(requests).toHaveLength(2);
      expect(postMessage).not.toHaveBeenCalled();
    });

    it('is sent again once only', async () => {
      expect.hasAssertions();

      inApp(() => 'new');
      const requests = serve(() => 401);

      await expect(api.get('/transfers/downloads')).rejects.toMatchObject({
        response: { status: 401 },
      });

      expect(requests).toHaveLength(2);
      expect(postMessage).toHaveBeenCalledTimes(1);
      expect(reload).not.toHaveBeenCalled();
    });

    it('fails as it was where the app has no login to give', async () => {
      expect.hasAssertions();

      inApp(() => null);
      const requests = serve(() => 401);

      await expect(api.get('/transfers/downloads')).rejects.toMatchObject({
        response: { status: 401 },
      });

      expect(requests).toHaveLength(1);
      expect(sessionStorage.getItem(tokenKey)).toBe('old');
      expect(reload).not.toHaveBeenCalled();
    });

    it('leaves a refused password to the login itself', async () => {
      expect.hasAssertions();

      inApp(() => 'new');
      serve(() => 401);

      await expect(
        api.post('/session', { password: 'p', username: 'u' }),
      ).rejects.toMatchObject({ response: { status: 401 } });

      expect(postMessage).not.toHaveBeenCalled();
    });

    it('leaves other failures alone', async () => {
      expect.hasAssertions();

      inApp(() => 'new');
      const requests = serve(() => 500);

      await expect(api.get('/transfers/downloads')).rejects.toMatchObject({
        response: { status: 500 },
      });

      expect(requests).toHaveLength(1);
      expect(postMessage).not.toHaveBeenCalled();
    });
  });
});

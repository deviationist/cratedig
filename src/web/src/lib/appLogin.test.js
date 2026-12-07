import { tokenKey } from '../config';
import { logInAgain } from './appLogin';

describe("the page's login, from the app", () => {
  let postMessage;

  const inApp = (offers) => {
    postMessage = jest.fn();
    window.chrome = { webview: { postMessage } };
    window.cratedigShell = { offers, platform: 'windows' };
  };

  beforeEach(() => {
    jest.useFakeTimers();
    sessionStorage.clear();
    localStorage.clear();
  });

  afterEach(() => {
    // whoever still waits is answered, so the next test asks anew
    window.cratedigLogin?.(null);
    jest.useRealTimers();
    delete window.chrome;
    delete window.cratedigShell;
    delete window.cratedigLogin;
  });

  it('is not asked for in a browser', async () => {
    expect.hasAssertions();

    await expect(logInAgain()).resolves.toBeNull();

    expect(window.cratedigLogin).toBeUndefined();
  });

  it('is not asked of an app that does not take it', async () => {
    expect.hasAssertions();

    inApp(['sections']);

    await expect(logInAgain()).resolves.toBeNull();

    expect(postMessage).not.toHaveBeenCalled();
  });

  it("asks the app, and keeps the token where the page's requests read it", async () => {
    expect.hasAssertions();

    inApp(['login']);

    const asked = logInAgain();

    expect(postMessage).toHaveBeenCalledWith({ action: 'login' });

    window.cratedigLogin('new-token');

    await expect(asked).resolves.toBe('new-token');
    expect(sessionStorage.getItem(tokenKey)).toBe('new-token');
  });

  it('asks once for everyone who asks meanwhile, and again afterwards', async () => {
    expect.hasAssertions();

    inApp(['login']);

    const first = logInAgain();
    const second = logInAgain();

    expect(postMessage).toHaveBeenCalledTimes(1);

    window.cratedigLogin('one');

    await expect(first).resolves.toBe('one');
    await expect(second).resolves.toBe('one');

    const third = logInAgain();

    expect(postMessage).toHaveBeenCalledTimes(2);

    window.cratedigLogin('two');

    await expect(third).resolves.toBe('two');
  });

  it('has no login where the app could not log in, and keeps what was there', async () => {
    expect.hasAssertions();

    inApp(['login']);
    sessionStorage.setItem(tokenKey, 'old');

    const asked = logInAgain();
    window.cratedigLogin(null);

    await expect(asked).resolves.toBeNull();
    expect(sessionStorage.getItem(tokenKey)).toBe('old');
  });

  it('stops waiting for an app that does not answer, and still keeps a late answer', async () => {
    expect.hasAssertions();

    inApp(['login']);

    const asked = logInAgain();
    jest.advanceTimersByTime(20_000);

    await expect(asked).resolves.toBeNull();

    window.cratedigLogin('late');

    expect(sessionStorage.getItem(tokenKey)).toBe('late');
  });

  it('takes nothing but a token', async () => {
    expect.hasAssertions();

    inApp(['login']);

    const asked = logInAgain();
    window.cratedigLogin({ token: 'x' });

    await expect(asked).resolves.toBeNull();
    expect(sessionStorage.getItem(tokenKey)).toBeNull();
  });
});

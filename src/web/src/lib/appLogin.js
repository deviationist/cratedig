import { offers, post } from './desktopShell';
import { setToken } from './token';

/*
 * The page's login, from the app. The app logs the page in before the page
 * loads (the token in `sessionStorage`), and the app is who can do so again:
 * it holds the server's login, the page does not. So where the app takes
 * `login`, the page never shows the login form (components/App.jsx); when
 * the server refuses the page's token (it expired, or the computer's clock
 * moved), the page asks the app for a new one and carries on (lib/api.js).
 * The app answers through `window.cratedigLogin(token)`, null where it could
 * not log in.
 */
// how long, in milliseconds, the app has to answer before whoever asked is
// told there is no login; an answer that comes later is still kept
const LOGIN_WAIT = 20_000;
let loggingIn;
let loginAnswered;

const takeLogin = (token) => {
  const given = typeof token === 'string' && token ? token : null;
  if (given) {
    setToken(sessionStorage, given);
  }

  loginAnswered?.(given);
};

/**
 * Asks the app to log the page in again, and keeps the token it answers with
 * where the page reads it (lib/token.js). Whoever asks while the app has yet
 * to answer shares the one request.
 * @returns {Promise<string|null>} The new token, or null where the app does not take `login`, could not log in, or did not answer.
 */
export const logInAgain = () => {
  if (!offers('login')) {
    return Promise.resolve(null);
  }

  if (!loggingIn) {
    loggingIn = new Promise((resolve) => {
      const timer = setTimeout(() => loginAnswered?.(null), LOGIN_WAIT);

      loginAnswered = (token) => {
        clearTimeout(timer);
        loggingIn = undefined;
        loginAnswered = undefined;
        resolve(token);
      };

      window.cratedigLogin = takeLogin;
      post({ action: 'login' });
    });
  }

  return loggingIn;
};

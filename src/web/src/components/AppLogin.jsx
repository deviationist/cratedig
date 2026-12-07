import React, { useEffect } from 'react';
import { Loader } from 'semantic-ui-react';

// how long, in milliseconds, before the app is asked again while it has
// given no login
const ASK_AGAIN = 30_000;

/**
 * What a desktop app's window shows where a browser shows the login form:
 * the page's loader, saying it is connecting, while the app is asked for the
 * page's login (lib/appLogin). The app logs the page in itself, with a
 * username and password the user was never told, so a form asking for them
 * could not be filled in. Asked again every half minute for as long as the
 * app gives no login; where its server has stopped, the app shows its own
 * message in place of the page.
 * @param {object} props
 * @param {Function} props.logIn - Asks the app for a login: a promise of the token, or null.
 * @param {Function} props.onLoggedIn - Called once the page has a login.
 * @returns {object} The loader.
 */
const AppLogin = ({ logIn, onLoggedIn }) => {
  useEffect(() => {
    let showing = true;
    let timer;

    const ask = async () => {
      const token = await logIn();
      if (!showing) {
        return;
      }

      if (token) {
        onLoggedIn();
      } else {
        timer = setTimeout(ask, ASK_AGAIN);
      }
    };

    ask();

    return () => {
      showing = false;
      clearTimeout(timer);
    };
  }, [logIn, onLoggedIn]);

  return (
    <Loader
      active
      size="big"
    >
      Connecting…
    </Loader>
  );
};

export default AppLogin;

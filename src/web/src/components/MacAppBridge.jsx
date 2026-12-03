import { urlBase } from '../config';
import * as desktopApp from '../lib/desktopApp';
import { useEffect } from 'react';
import { useHistory } from 'react-router-dom';

/**
 * The page's side of the Mac app's Go menu (lib/desktopApp): tells the app
 * the menu's sections, again when they change (Shared comes and goes with
 * share links), and opens the one the app asks for, without loading the page
 * again. Draws nothing, and in a browser does nothing.
 */
const MacAppBridge = ({ options }) => {
  const history = useHistory();
  const items = desktopApp.sections(options);
  const listed = JSON.stringify(items);

  useEffect(() => {
    if (desktopApp.inMacApp()) {
      desktopApp.offerSections(JSON.parse(listed));
    }
  }, [listed]);

  useEffect(() => {
    if (!desktopApp.inMacApp()) {
      return undefined;
    }

    return desktopApp.listenForSections((path) =>
      history.push(`${urlBase}${path}`),
    );
  }, [history]);

  return null;
};

export default MacAppBridge;

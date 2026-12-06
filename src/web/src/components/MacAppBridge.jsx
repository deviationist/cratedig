import { urlBase } from '../config';
import * as desktopApp from '../lib/desktopApp';
import { useEffect } from 'react';
import { useHistory } from 'react-router-dom';

/**
 * The page's side of a desktop app's Go menu (lib/desktopApp): tells the app
 * the menu's sections, again when they change (Shared comes and goes with
 * share links), and opens the one the app asks for, without loading the page
 * again. And of the Mac app's title bar: the menu is the window's header
 * there. And of its notifications: whether the system allows them, for the
 * page's toasts (lib/toast). Each only where the app takes it. Draws
 * nothing, and in a browser does nothing.
 */
const MacAppBridge = ({ options }) => {
  const history = useHistory();
  const items = desktopApp.sections(options);
  const listed = JSON.stringify(items);

  useEffect(() => {
    if (desktopApp.offers('sections')) {
      desktopApp.offerSections(JSON.parse(listed));
    }
  }, [listed]);

  useEffect(() => {
    if (!desktopApp.offers('sections')) {
      return undefined;
    }

    return desktopApp.listenForSections((path) =>
      history.push(`${urlBase}${path}`),
    );
  }, [history]);

  // Find (⌘F, Ctrl+F): the search field, on the list of searches, ready to
  // type in
  useEffect(() => {
    if (!desktopApp.inDesktopApp()) {
      return undefined;
    }

    return desktopApp.listenForFind(() => {
      const searches = `${urlBase}/searches`;
      if (history.location.pathname !== searches) {
        history.push(searches);
      }

      desktopApp.focusWhenThere('.search-input input');
    });
  }, [history]);

  // whether the system allows the app's notifications, for toasts said while
  // the window is not in focus (lib/toast)
  useEffect(
    () =>
      desktopApp.offers('notifications')
        ? desktopApp.listenForNotifications()
        : undefined,
    [],
  );

  // a download's name dragged out to Finder or Explorer (lib/desktopApp)
  useEffect(
    () =>
      desktopApp.offers('dragFile')
        ? desktopApp.listenForFileDrags()
        : undefined,
    [],
  );

  // the menu as the window's title bar: its height, presses on its empty
  // space, and presses on its items that move (lib/desktopApp); rendered
  // beside the menu, so the menu is there
  useEffect(() => {
    const header = document.querySelector('.ui.sidebar.navigation');
    if (!desktopApp.offers('window') || !header) {
      return undefined;
    }

    return desktopApp.listenForWindowHeader(header);
  }, []);

  return null;
};

export default MacAppBridge;

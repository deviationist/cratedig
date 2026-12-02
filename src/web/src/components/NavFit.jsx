import { watch } from '../lib/navFit';
import { useEffect } from 'react';

/**
 * Keeps the desktop menu fitted to its window (see lib/navFit). Draws
 * nothing: it sits beside the menu so it mounts and unmounts with it, since
 * the app shows a loader or the login form without one.
 */
const NavFit = () => {
  useEffect(() => {
    const nav = document.querySelector('.ui.sidebar.navigation');
    return nav ? watch(nav) : undefined;
  }, []);

  return null;
};

export default NavFit;

/**
 * What the page can ask of the Mac app it runs in.
 *
 * The Mac app's window gives the page a message channel to the app
 * (macos/Sources/cratedig/MainWindow.swift); a browser has none. So these are
 * offered only where they can work: inside the app, on the computer that holds
 * the downloads. Nothing here is a server setting, and nothing changes for the
 * web UI anywhere else.
 */

const channel = () => window.webkit?.messageHandlers?.cratedig;

/**
 * Whether the page is in the Mac app: a window with no browser around it, so
 * no back button of the browser's, on the computer that holds the downloads.
 */
export const inMacApp = () => Boolean(channel());

/**
 * Whether the page can show files in Finder: in the Mac app only.
 */
export const canShowInFinder = inMacApp;

/**
 * Whether a transfer has a file to show: a finished download whose file the
 * server recorded (`localFilename` is null for downloads finished before it
 * did). The app shows the folder it was in, should the file have gone since.
 */
export const hasFileToShow = (file) =>
  file?.direction === 'Download' &&
  file.state === 'Completed, Succeeded' &&
  Boolean(file.localFilename);

/**
 * Asks the app to show a file in Finder, selected in its folder.
 */
export const showInFinder = (path) => {
  channel()?.postMessage({ action: 'showInFinder', path });
};

/**
 * The sections of the page's own menu, in its order, for the app's Go menu.
 * The app keeps no list of its own, so this is the one to keep in step with
 * the menu in components/App.jsx: a section added there and not here is
 * missing from Go only. The System page is Advanced in the app, where the
 * menu's Settings is the app's own window.
 */
export const sections = (options) => [
  { path: '/dashboard', title: 'Dashboard' },
  { path: '/searches', title: 'Search' },
  { path: '/downloads', title: 'Downloads' },
  { path: '/uploads', title: 'Uploads' },
  ...(options?.transfers?.shareLinks?.enabled
    ? [{ path: '/shared', title: 'Shared' }]
    : []),
  { path: '/rooms', title: 'Rooms' },
  { path: '/chat', title: 'Chat' },
  { path: '/users', title: 'Users' },
  { path: '/browse', title: 'Browse' },
  { path: '/system', title: 'Advanced' },
];

/**
 * Tells the app the menu's sections, for its Go menu.
 */
export const offerSections = (items) => {
  channel()?.postMessage({ action: 'sections', items });
};

/**
 * Lets the app open a section (`window.cratedigGo('/downloads')`), with `go`
 * given the path. Only a path of the page's own, a slash and lowercase
 * letters, is taken. Returns what takes it away again.
 */
export const listenForSections = (go) => {
  window.cratedigGo = (path) => {
    if (typeof path === 'string' && /^\/[a-z]+$/u.test(path)) {
      go(path);
    }
  };

  return () => {
    delete window.cratedigGo;
  };
};

/**
 * Opens the app's own Settings window, which is the menu's Settings in the
 * app: the account, sharing, downloads, connection, speed and appearance. The
 * System page is reached from there, as Advanced.
 */
export const openSettings = () => {
  channel()?.postMessage({ action: 'openSettings' });
};

/**
 * Asks the app to log out of Soulseek: it confirms, forgets the account, and
 * shows its first screen. In place of Shut Down and Restart, which in the app
 * would stop a server the app runs (quitting the app stops it).
 */
export const logOut = () => {
  channel()?.postMessage({ action: 'logOut' });
};

/**
 * Asks the app to restart its server, for an option that needs it. Not the
 * server's own restart, which starts a new server the app does not know of.
 */
export const restartServer = () => {
  channel()?.postMessage({ action: 'restartServer' });
};

/*
 * Now Playing, through the app. The Mac app's web view shows the track to
 * macOS but hands the commands that come back (the play/pause key, Control
 * Center) to nobody, so the app takes them and passes them here, and reports
 * the track to macOS itself.
 */
const MEDIA_COMMANDS = ['play', 'pause', 'toggle', 'seek', 'next', 'previous'];

/**
 * Tells the app what is playing, for macOS's Now Playing: null when nothing.
 */
export const reportNowPlaying = (state) => {
  channel()?.postMessage({ action: 'nowPlaying', state });
};

/**
 * Takes the app's media commands (`window.cratedigMedia('pause')`,
 * `window.cratedigMedia('seek', 42)`), passing the known ones to `handle`.
 * Returns what takes it away again.
 */
export const listenForMediaCommands = (handle) => {
  window.cratedigMedia = (action, value) => {
    if (MEDIA_COMMANDS.includes(action)) {
      handle(action, Number.isFinite(value) ? value : undefined);
    }
  };

  return () => {
    delete window.cratedigMedia;
  };
};

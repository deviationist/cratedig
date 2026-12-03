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

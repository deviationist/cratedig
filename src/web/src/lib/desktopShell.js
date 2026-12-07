/**
 * The page's channel to the desktop app it runs in, and what the app says it
 * is and takes. What the page asks through it is in lib/desktopApp.js, which
 * passes these on, and in lib/appLogin.js; this file imports nothing, so
 * anything may import it.
 */

// the Mac app's channel: WebKit's message handler
const webKitChannel = () => window.webkit?.messageHandlers?.cratedig;

/**
 * The channel to the app: the Mac app's WebKit message handler, or the
 * Windows app's WebView2 (`window.chrome.webview`). Both take an object with
 * `postMessage`; WebView2 hands it to the app as JSON. A plain browser has
 * neither (an Edge or Chrome tab has no `chrome.webview`).
 * @returns {object|undefined} The channel, or undefined in a browser.
 */
export const channel = () => webKitChannel() ?? window.chrome?.webview;

/**
 * Sends the app a message, `{ action, ... }`; in a browser, nothing.
 * @param {object} message - The message.
 */
export const post = (message) => {
  channel()?.postMessage(message);
};

// what the Mac app took before it said so itself: every request its page
// handler knows (MainWindow.swift, `PageMessages`), and its player (`audio`)
// where it set `window.cratedigNativeAudio`
const OLD_MAC_OFFERS = [
  'showInFinder',
  'dragFile',
  'sections',
  'nowPlaying',
  'window',
  'chooseFiles',
  'chooseFolder',
  'conversionsEnded',
  'notify',
  'notifications',
  'openSettings',
  'logOut',
  'restartServer',
];

/**
 * The app the page is in, as it says at document start
 * (`window.cratedigShell = { platform, offers }`): `platform` 'mac' or
 * 'windows', `offers` the requests it takes, by their `action`. A Mac app
 * older than that says nothing; its channel alone means the Mac, with what it
 * took then. Nothing in a browser, and nothing where a declaration comes with
 * no channel to send on.
 * @returns {{platform: string, offers: string[]}|null} The app, or null in a browser.
 */
export const shell = () => {
  if (!channel()) {
    return null;
  }

  const declared = window.cratedigShell;
  if (declared && typeof declared === 'object') {
    return {
      offers: Array.isArray(declared.offers)
        ? declared.offers.filter((name) => typeof name === 'string')
        : [],
      platform:
        typeof declared.platform === 'string' ? declared.platform : 'unknown',
    };
  }

  if (webKitChannel()) {
    return {
      offers:
        window.cratedigNativeAudio === true
          ? [...OLD_MAC_OFFERS, 'audio']
          : OLD_MAC_OFFERS,
      platform: 'mac',
    };
  }

  return null;
};

/**
 * Whether the page is in a desktop app, either one: a window with no browser
 * around it, so no back button of the browser's, on the computer that holds
 * the downloads.
 * @returns {boolean} True inside an app.
 */
export const inDesktopApp = () => Boolean(shell());

/**
 * Whether the app the page is in takes a request (`showInFinder`,
 * `sections`, `dropFiles`, ...): false in a browser.
 * @param {string} name - The request's `action`.
 * @returns {boolean} True where the app takes it.
 */
export const offers = (name) => shell()?.offers.includes(name) ?? false;

/**
 * The app's platform: 'mac', 'windows', or null in a browser.
 * @returns {string|null} The platform.
 */
export const platform = () => shell()?.platform ?? null;

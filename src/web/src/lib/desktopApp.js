import { isFileMissing } from './transfers';

/**
 * What the page can ask of the desktop app it runs in: the Mac app
 * (macos/Sources/cratedig/MainWindow.swift) or the Windows app
 * (docs/plans/windows-app.md, "The page's contract").
 *
 * Either app's window gives the page a message channel to the app; a browser
 * has none. The app also says what it is and which of the page's requests it
 * takes (`window.cratedigShell`), so each feature is offered only where it
 * can work: inside an app that takes it, on the computer that holds the
 * downloads. Nothing here is a server setting, and nothing changes for the
 * web UI anywhere else.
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

/**
 * The words for the app's file manager, for buttons and tooltips:
 * `showFile`, a button's words ("Show in Finder"); `inFileManager`, for a
 * sentence ("Show the copy in Finder"); `computer`, the computer the app runs
 * on ("from this Mac"). Windows' own browsers say "Show in folder".
 * @returns {{showFile: string, inFileManager: string, computer: string}} The words.
 */
export const shellWords = () => {
  switch (platform()) {
    case 'mac':
      return {
        computer: 'this Mac',
        inFileManager: 'in Finder',
        showFile: 'Show in Finder',
      };
    case 'windows':
      return {
        computer: 'this computer',
        inFileManager: 'in Explorer',
        showFile: 'Show in folder',
      };
    default:
      return {
        computer: 'this computer',
        inFileManager: 'in its folder',
        showFile: 'Show in folder',
      };
  }
};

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
 * Whether the app takes files that are not downloads, to convert: chosen in
 * its picker, or dropped on its window.
 * @returns {boolean} True where it takes either.
 */
export const takesFilesToConvert = () =>
  offers('chooseFiles') || offers('dropFiles');

/**
 * Asks the app to show a file in its file manager (Finder, Explorer),
 * selected in its folder. The message keeps the Mac's name: it is the
 * contract, not words anyone reads.
 */
export const showInFinder = (path) => {
  post({ action: 'showInFinder', path });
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
  ...(options?.transfers?.conversion?.enabled &&
  options?.transfers?.conversion?.files
    ? [{ path: '/convert', title: 'Convert' }]
    : []),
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
  post({ action: 'sections', items });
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
  post({ action: 'openSettings' });
};

/**
 * Asks the app to log out of Soulseek: it confirms, forgets the account, and
 * shows its first screen. In place of Shut Down and Restart, which in the app
 * would stop a server the app runs (quitting the app stops it).
 */
export const logOut = () => {
  post({ action: 'logOut' });
};

/**
 * Asks the app to restart its server, for an option that needs it. Not the
 * server's own restart, which starts a new server the app does not know of.
 */
export const restartServer = () => {
  post({ action: 'restartServer' });
};

/*
 * Now Playing, through the app. The Mac app's web view shows the track to
 * macOS but hands the commands that come back (the play/pause key, Control
 * Center) to nobody, so the app takes them and passes them here, and reports
 * the track to macOS itself. Only where the app takes `nowPlaying`;
 * elsewhere (the Windows app, whose WebView2 passes the media keys to the
 * page, and a browser) the page keeps its own Media Session
 * (components/Player/PlayerBar.jsx).
 */
const MEDIA_COMMANDS = ['play', 'pause', 'toggle', 'seek', 'next', 'previous'];

/**
 * Tells the app what is playing, for macOS's Now Playing: null when nothing.
 */
export const reportNowPlaying = (state) => {
  post({ action: 'nowPlaying', state });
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

/*
 * The page's menu as the Mac app's title bar
 * (macos/Sources/cratedig/WindowHeader.swift).
 *
 * While the app draws no title bar over the page it marks <html> with
 * `cratedig-header`, and the menu leaves room at its left for the window's
 * buttons (App.css). A web view takes every click, so the menu tells the app
 * what a title bar would have heard: its height, so the buttons sit centred
 * in it, and a press or a double click on its empty space, so the window
 * moves or zooms. On an item, a link or a button, a click is the page's own,
 * but a press that moves the mouse while held moves the window, as it would
 * from a Mac title bar: never WebKit's drag of the link, whose picture is the
 * link's text and address.
 */
const HEADER_CLASS = 'cratedig-header';
const OWN_CONTROLS =
  'a, button, input, select, textarea, label, [role="button"], [role="menuitem"], .item, .dropdown';
// what takes typing or opens a list of its own: a press there stays the
// page's, moved or not
const FIELDS = 'input, select, textarea, [contenteditable], .dropdown';
// how far, in pixels, a press on an item moves before it is the window's and
// not a click
const MOVE_THRESHOLD = 4;

const postWindow = (message) => post({ action: 'window', ...message });

/**
 * Whether the app has the page's menu as its title bar now.
 * @returns {boolean} True while the app draws no title bar over the page.
 */
export const ownsWindowHeader = () =>
  document.documentElement.classList.contains(HEADER_CLASS);

/**
 * Whether `target` is the header's empty space rather than one of its
 * controls.
 * @param {EventTarget} target - Where the press landed.
 * @param {Element} header - The menu.
 * @returns {boolean} True for the menu's own background.
 */
export const isHeaderSpace = (target, header) => {
  if (!(target instanceof Element) || !header.contains(target)) {
    return false;
  }

  const control = target.closest(OWN_CONTROLS);
  return !control || !header.contains(control);
};

/**
 * Whether `target` is one of the header's items (a link, a button, a menu
 * item) that a press may move the window from once the mouse moves, rather
 * than its empty space or a field.
 * @param {EventTarget} target - Where the press landed.
 * @param {Element} header - The menu.
 * @returns {boolean} True for an item a click is the page's on.
 */
export const isHeaderItem = (target, header) => {
  if (!(target instanceof Element) || !header.contains(target)) {
    return false;
  }

  const control = target.closest(OWN_CONTROLS);
  if (!control || !header.contains(control)) {
    return false;
  }

  const field = target.closest(FIELDS);
  return !field || !header.contains(field);
};

// WebKit's own drag of a link or a picture in the header, should anything
// start one: as the window's title bar it carries nothing
const dragStart = (event) => {
  if (ownsWindowHeader()) {
    event.preventDefault();
  }
};

/**
 * Tells the app `header`'s height, again whenever it changes, and passes on
 * presses and double clicks on its empty space, and presses on its items
 * that move the mouse while held.
 * @param {Element} header - The menu.
 * @returns {Function} What stops it.
 */
export const listenForWindowHeader = (header) => {
  const report = () =>
    postWindow({ height: header.getBoundingClientRect().height, op: 'header' });
  const onSpace = (event) =>
    ownsWindowHeader() && isHeaderSpace(event.target, header);

  // a press on an item, until it is let go of or has moved the window; and
  // whether it moved the window, so the click its release makes is not one
  let held;
  let moved = false;

  const letGo = () => {
    held = undefined;
  };

  const follow = (event) => {
    if (!held) {
      return;
    }

    // let go of where the page did not see it
    if (event.buttons % 2 === 0) {
      letGo();
      return;
    }

    const distance = Math.hypot(
      event.clientX - held.clientX,
      event.clientY - held.clientY,
    );
    if (distance < MOVE_THRESHOLD) {
      return;
    }

    letGo();
    moved = true;
    postWindow({ op: 'drag' });
  };

  const pressItem = (event) => {
    // nothing selected, no focus moved and no drag of the link's own: the
    // item's click still comes with the release, and a move is the window's
    event.preventDefault();
    held = { clientX: event.clientX, clientY: event.clientY };
  };

  const press = (event) => {
    moved = false;
    if (event.button !== 0 || !ownsWindowHeader()) {
      return;
    }

    if (isHeaderItem(event.target, header)) {
      pressItem(event);
      return;
    }

    // the second press of a double click is the double click's, not a drag
    if (event.detail > 1 || !isHeaderSpace(event.target, header)) {
      return;
    }

    // nothing selected, no focus moved: the press is the window's
    event.preventDefault();
    postWindow({ op: 'drag' });
  };

  // the press moved the window: its release is not a click on the item
  const click = (event) => {
    if (moved) {
      moved = false;
      event.preventDefault();
      event.stopPropagation();
    }
  };

  const doubleClick = (event) => {
    if (onSpace(event)) {
      postWindow({ op: 'doubleClick' });
    }
  };

  header.addEventListener('mousedown', press);
  document.addEventListener('mousemove', follow);
  document.addEventListener('mouseup', letGo);
  header.addEventListener('click', click, true);
  header.addEventListener('dragstart', dragStart, true);
  header.addEventListener('dblclick', doubleClick);
  const observer =
    typeof ResizeObserver === 'undefined'
      ? undefined
      : new ResizeObserver(report);
  observer?.observe(header);
  report();

  return () => {
    header.removeEventListener('mousedown', press);
    document.removeEventListener('mousemove', follow);
    document.removeEventListener('mouseup', letGo);
    header.removeEventListener('click', click, true);
    header.removeEventListener('dragstart', dragStart, true);
    header.removeEventListener('dblclick', doubleClick);
    observer?.disconnect();
  };
};

/**
 * Takes the app's Find (Edit > Find…, ⌘F): `window.cratedigFind()`, passed
 * to `find`.
 * @param {Function} find - Opens the search and puts the caret in its field.
 * @returns {Function} What takes it away again.
 */
export const listenForFind = (find) => {
  window.cratedigFind = () => find();

  return () => {
    delete window.cratedigFind;
  };
};

/**
 * Focuses the field `selector` finds and selects what is in it, once it is
 * there: at once on a page that already has it, or as the page that has it
 * opens.
 * @param {string} selector - The field.
 * @param {number} frames - How many frames to wait for it at most.
 */
export const focusWhenThere = (selector, frames = 30) => {
  const field = document.querySelector(selector);
  if (field) {
    field.focus();
    field.select?.();
    return;
  }

  if (frames > 0) {
    requestAnimationFrame(() => focusWhenThere(selector, frames - 1));
  }
};

/*
 * Dragging a finished download out of the app to Finder or Explorer
 * (macos/Sources/cratedig/FileDrag.swift). A drag has to begin on a real
 * mouse event in the app, so the page only says which file a press is on,
 * and the app starts the drag if the mouse moves while still down. The app
 * checks the path itself: only a file in its downloads folder is carried.
 */

/**
 * What marks a download's name as draggable out of the app: its file's
 * path, where the app takes `dragFile`, for a finished download whose file is
 * there.
 * @param {object} file - The transfer.
 * @returns {object} Attributes for the element holding the name.
 */
export const fileDragProps = (file) =>
  offers('dragFile') && hasFileToShow(file) && !isFileMissing(file)
    ? { 'data-drag-file': file.localFilename }
    : {};

/**
 * Whether a point is on the text of `element` as drawn, rather than on the
 * rest of its box: in a narrow window a download's name stretches across
 * its row, and only the name itself carries the file.
 * @param {Element} element - The name.
 * @param {number} x - The point, from the viewport's left.
 * @param {number} y - The point, from the viewport's top.
 * @returns {boolean} True on the text, or where the page cannot tell.
 */
const isOnText = (element, x, y) => {
  const range = document.createRange();
  range.selectNodeContents(element);
  const lines =
    typeof range.getClientRects === 'function'
      ? Array.from(range.getClientRects())
      : [];

  return (
    lines.length === 0 ||
    lines.some(
      (line) =>
        x >= line.left && x <= line.right && y >= line.top && y <= line.bottom,
    )
  );
};

/**
 * A press on a marked name: the app is told which file it is on.
 * @param {MouseEvent} event - The press.
 */
const pressOnFileName = (event) => {
  const name =
    event.button === 0 && event.target instanceof Element
      ? event.target.closest('[data-drag-file]')
      : null;
  if (!name || !isOnText(name, event.clientX, event.clientY)) {
    return;
  }

  // a double or triple click selects the word or the line, and an Option
  // press selects from the name as any press does outside it: the page's own
  // handling stays, so the name can be copied. Only a single plain press may
  // become the app's drag of the file
  if (event.detail > 1 || event.altKey) {
    return;
  }

  // no selection of the page's own starts: the press may become the app's
  // drag of the file
  event.preventDefault();
  post({
    action: 'dragFile',
    path: name.dataset.dragFile,
  });
};

/**
 * Tells the app which file a press is on, when it is on a marked name.
 * @returns {Function} What stops it.
 */
export const listenForFileDrags = () => {
  document.addEventListener('mousedown', pressOnFileName);
  return () => document.removeEventListener('mousedown', pressOnFileName);
};

/*
 * Files that are not downloads, to convert (docs/audio-conversion.md, "Files
 * that are not downloads"). The app takes them, dropped on its window or
 * chosen in its file picker, has the server register them, and hands the
 * page the answer: each file's id, path and name, and the paths refused. A
 * page never sees a dropped file's path itself.
 */

/**
 * Asks the app for its file picker, to choose files and folders to convert.
 */
export const chooseFilesToConvert = () => {
  post({ action: 'chooseFiles' });
};

/**
 * Asks the app for a folder for the copies, chosen in its own picker.
 * @returns {Promise<string|null>} The folder's path, or null where none was chosen.
 */
export const chooseFolder = () =>
  new Promise((resolve) => {
    if (!offers('chooseFolder')) {
      resolve(null);
      return;
    }

    window.cratedigFolderChosen = (path) => {
      delete window.cratedigFolderChosen;
      resolve(typeof path === 'string' && path ? path : null);
    };

    post({ action: 'chooseFolder' });
  });

/**
 * Takes the files the app hands over to convert, `{ files, refused }`, and
 * whether files are being dragged over the window, for its drop target.
 * Returns what takes both away again.
 * @param {object} handlers
 * @param {Function} handlers.onFiles - Called with the registered files and the refused paths.
 * @param {Function} handlers.onOver - Called with true as a drag of files comes over the window, false as it leaves or drops.
 * @returns {Function} What stops listening.
 */
export const listenForFilesToConvert = ({ onFiles, onOver }) => {
  window.cratedigConvertFiles = (registered) =>
    onFiles({
      files: Array.isArray(registered?.files) ? registered.files : [],
      refused: Array.isArray(registered?.refused) ? registered.refused : [],
    });
  window.cratedigFilesOver = (over) => onOver(Boolean(over));

  return () => {
    delete window.cratedigConvertFiles;
    delete window.cratedigFilesOver;
  };
};

// whether a drag carries files from outside the page, rather than text or a
// link of the page's own
const carriesFiles = (event) =>
  Array.from(event.dataTransfer?.types ?? []).includes('Files');

// a drag of files held over the window: without this the drop is the web
// view's own, which opens the file
const overWithFiles = (event) => {
  if (!carriesFiles(event)) return;
  event.preventDefault();
  if (event.dataTransfer) event.dataTransfer.dropEffect = 'copy';
};

/**
 * Files dropped on the window, where the page takes the drop itself and the
 * app reads each file's path: the Windows app (WebView2 gives the app a
 * dropped `File`'s path, and the page none). The page drives its own drop
 * target, as the Mac app does with `cratedigFilesOver`, and sends the files
 * with `chrome.webview.postMessageWithAdditionalObjects({ action: 'dropFiles'
 * }, files)`; the app answers through `window.cratedigConvertFiles`, as for
 * a drop on the Mac. Only where the app takes `dropFiles` and its channel can
 * carry files: the Mac app takes drops in its own view, and a browser has no
 * one to hand them to. Returns what stops listening.
 * @param {object} handlers
 * @param {Function} handlers.onOver - Called with true as a drag of files comes over the window, false as it leaves or drops.
 * @returns {Function} What stops listening.
 */
export const listenForDroppedFiles = ({ onOver }) => {
  const webview = window.chrome?.webview;
  if (
    !offers('dropFiles') ||
    typeof webview?.postMessageWithAdditionalObjects !== 'function'
  ) {
    return () => {};
  }

  // dragenter and dragleave come for every element the drag crosses: the
  // drag is over the window until as many have left as entered
  let depth = 0;

  const enter = (event) => {
    if (!carriesFiles(event)) return;
    event.preventDefault();
    depth += 1;
    if (depth === 1) onOver(true);
  };

  const leave = (event) => {
    if (!carriesFiles(event) || depth === 0) return;
    depth -= 1;
    if (depth === 0) onOver(false);
  };

  const drop = (event) => {
    if (!carriesFiles(event)) return;
    event.preventDefault();
    depth = 0;
    onOver(false);

    const files = Array.from(event.dataTransfer?.files ?? []);
    if (files.length > 0) {
      webview.postMessageWithAdditionalObjects({ action: 'dropFiles' }, files);
    }
  };

  document.addEventListener('dragenter', enter);
  document.addEventListener('dragover', overWithFiles);
  document.addEventListener('dragleave', leave);
  document.addEventListener('drop', drop);

  return () => {
    document.removeEventListener('dragenter', enter);
    document.removeEventListener('dragover', overWithFiles);
    document.removeEventListener('dragleave', leave);
    document.removeEventListener('drop', drop);
    if (depth > 0) onOver(false);
  };
};

/**
 * The app's own notification for a batch of conversions that has ended ("4
 * files converted"), for the batch's toast to send (lib/toast.js): shown
 * unless the window is being looked at.
 * @param {object} params
 * @param {number} params.converted - The copies made.
 * @param {number} params.failed - The files that failed.
 * @returns {object} The message for the app.
 */
export const conversionsEndedNote = ({ converted, failed }) => ({
  action: 'conversionsEnded',
  converted,
  failed,
});

/*
 * The page's toasts as the Mac's notifications (lib/toast.js). The page knows
 * whether it is in focus; the app knows whether the Mac allows its
 * notifications, and tells the page whenever it asks the Mac
 * (`window.cratedigNotifications(allowed)`), so the page can choose at once
 * between a toast and a notification. A message sent in place of a toast
 * carries an id, and the app answers whether it went out
 * (`window.cratedigNotified(id, sent)`): when it did not (the window came
 * into focus meanwhile, notifications were turned off, too many at once), or
 * the app does not answer, the page shows the toast after all, so nothing is
 * lost.
 */
let allowed = false;
let nextNote = 1;
const waiting = new Map();
// how long, in milliseconds, the app has to answer before the toast shows
const ANSWER_WAIT = 5_000;

const answered = (id, sent) => {
  const note = waiting.get(id);
  if (!note) {
    return;
  }

  waiting.delete(id);
  clearTimeout(note.timer);
  if (!sent) {
    note.show();
  }
};

/**
 * Whether the app said the Mac allows its notifications: never asked, or
 * turned off, is no.
 * @returns {boolean} True where a toast may go to Notification Center.
 */
export const notificationsAllowed = () => allowed;

/**
 * Whether the page is in focus, so a toast is seen as it shows: the app in
 * front, and this window the one taking keys.
 * @returns {boolean} True while the page is in focus.
 */
export const inFocus = () =>
  document.visibilityState !== 'hidden' && document.hasFocus();

/**
 * Hears from the app whether the Mac allows its notifications, and asks it
 * now. Returns what stops listening, and forgets the answer.
 * @returns {Function} What stops it.
 */
export const listenForNotifications = () => {
  window.cratedigNotifications = (value) => {
    allowed = value === true;
  };

  window.cratedigNotified = (id, sent) => answered(id, sent === true);
  post({ action: 'notifications' });

  return () => {
    delete window.cratedigNotifications;
    delete window.cratedigNotified;
    allowed = false;
  };
};

/**
 * A new id for a toast sent as a notification, unless it has one.
 * @returns {string} The id.
 */
export const noteId = () => `note-${nextNote++}`;

/**
 * Forgets a toast waiting on the app's answer: it was dismissed, so it is
 * not shown whatever the answer.
 * @param {string} id - The toast's id.
 */
export const forgetNotification = (id) => {
  const note = waiting.get(id);
  if (note) {
    clearTimeout(note.timer);
    waiting.delete(id);
  }
};

/**
 * Asks the app for a notification in place of a toast.
 * @param {string} id - The toast's id, which the app answers with.
 * @param {object} message - What the app is sent: `{ action: 'notify', kind, text }`, or a notification of its own.
 * @param {Function} show - Shows the toast, should the notification not go out.
 */
export const notifyInstead = (id, message, show) => {
  forgetNotification(id);
  const timer = setTimeout(() => answered(id, false), ANSWER_WAIT);
  waiting.set(id, { show, timer });
  post({ ...message, id });
};

/**
 * Sends the app a notification of its own (`conversionsEndedNote`), for it
 * to show or not: it shows none while the window is looked at.
 * @param {object} message - The message.
 */
export const tellApp = (message) => {
  post(message);
};

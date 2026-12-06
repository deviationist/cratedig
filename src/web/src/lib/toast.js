import {
  forgetNotification,
  inFocus,
  noteId,
  notificationsAllowed,
  notifyInstead,
  offers,
  tellApp,
} from './desktopApp';
import { toast as shown } from 'react-toastify';

/**
 * The page's toasts: react-toastify's `toast`, the same to call (`toast(…)`,
 * `toast.error(…)`, `toast.dismiss(id)`), which every toast goes through.
 *
 * In a desktop app that takes `notify`, while the window is not in focus and
 * the system allows the app's notifications, a toast is sent as a
 * notification in its place (Notification Center on the Mac), where it is
 * seen (lib/desktopApp.js); in focus, with notifications not allowed, and in
 * a browser it is a toast, as ever. Only words go: a toast
 * made of more (a link, a button) stays a toast. Two options, taken off
 * before react-toastify sees them:
 * - `notify: false` keeps it a toast: for one that says what the app already
 *   says, or that repeats while something is down.
 * - `notification` is a notification of the app's own to send in its place
 *   (`conversionsEndedNote`), with its own words. The app is always sent it
 *   and decides itself while the toast is shown: none while the window is
 *   looked at.
 */

const KINDS = ['success', 'info', 'warning', 'error'];

const show = (kind, content, options) => {
  const raise = kind === 'default' ? shown : shown[kind];
  return options === undefined ? raise(content) : raise(content, options);
};

// what goes to the app in place of the toast, if anything does
const messageFor = (kind, content, { notification, notify }) => {
  if (!offers('notify') || notify === false) {
    return null;
  }

  if (notification) {
    return notification;
  }

  return KINDS.includes(kind) && typeof content === 'string' && content.trim()
    ? { action: 'notify', kind, text: content }
    : null;
};

const raiser =
  (kind) =>
  (content, options = {}) => {
    const { notification, notify, ...rest } = options;
    const passed = Object.keys(rest).length > 0 ? rest : undefined;
    const message = messageFor(kind, content, { notification, notify });

    if (!message || inFocus() || !notificationsAllowed()) {
      if (message && notification) {
        tellApp(notification);
      }

      return show(kind, content, passed);
    }

    const id = rest.toastId === undefined ? noteId() : String(rest.toastId);
    notifyInstead(id, message, () =>
      show(kind, content, { ...rest, toastId: id }),
    );
    return id;
  };

export const toast = Object.assign(raiser('default'), {
  dismiss: (id) => {
    if (id !== undefined) {
      forgetNotification(String(id));
    }

    return shown.dismiss(id);
  },
  error: raiser('error'),
  info: raiser('info'),
  success: raiser('success'),
  warning: raiser('warning'),
});

/*
 * Layout choices the server's options can make for every browser at once,
 * rather than each browser making its own.
 *
 * web.always_wide: the page uses the full width of the window and the menu
 * has no Wide toggle. Without it, the toggle decides, and what it decided is
 * kept per browser.
 *
 * web.hide_log_out: no Log Out in the menu, for an app that logs its own
 * window in, where logging out leads to a login page with credentials nobody
 * knows.
 */

export const alwaysWide = (options) => options?.web?.alwaysWide === true;

export const isWide = (options, chosen) =>
  alwaysWide(options) || Boolean(chosen);

export const offersWideToggle = (options) => !alwaysWide(options);

export const offersLogOut = (options) => options?.web?.hideLogOut !== true;

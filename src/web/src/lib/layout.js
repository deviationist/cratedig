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
 *
 * web.default_table_view: search results and transfers start in the Table
 * View. A default, not an instruction: where the toggle has been used, the
 * browser keeps its own choice, as with transfers' default sort.
 */

export const alwaysWide = (options) => options?.web?.alwaysWide === true;

export const isWide = (options, chosen) =>
  alwaysWide(options) || Boolean(chosen);

export const offersWideToggle = (options) => !alwaysWide(options);

export const offersLogOut = (options) => options?.web?.hideLogOut !== true;

export const tableViewByDefault = (options) =>
  options?.web?.defaultTableView === true;

/*
 * The view a page shows: the browser's own choice where it has made one
 * (true or false), the server's default where it has not (null).
 */
export const tableView = (stored, options) =>
  stored ?? tableViewByDefault(options);

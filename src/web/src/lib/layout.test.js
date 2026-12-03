import { isWide, offersLogOut, offersWideToggle, tableView } from './layout';

describe('layout', () => {
  it('follows the toggle unless the server says always wide', () => {
    expect(isWide({}, true)).toBe(true);
    expect(isWide({}, false)).toBe(false);
    expect(isWide(undefined, undefined)).toBe(false);
    expect(isWide({ web: { alwaysWide: true } }, false)).toBe(true);
  });

  it('offers the Wide toggle only where it can change something', () => {
    expect(offersWideToggle({})).toBe(true);
    expect(offersWideToggle({ web: { alwaysWide: false } })).toBe(true);
    expect(offersWideToggle({ web: { alwaysWide: true } })).toBe(false);
  });

  it('offers Log Out unless the server says not to', () => {
    expect(offersLogOut({})).toBe(true);
    expect(offersLogOut(undefined)).toBe(true);
    expect(offersLogOut({ web: { hideLogOut: true } })).toBe(false);
  });

  it('starts in the Table View only where the server says so', () => {
    expect(tableView(null, {})).toBe(false);
    expect(tableView(null, undefined)).toBe(false);
    expect(tableView(null, { web: { defaultTableView: true } })).toBe(true);
  });

  it('keeps the choice a browser has made, either way', () => {
    const tableByDefault = { web: { defaultTableView: true } };

    expect(tableView(false, tableByDefault)).toBe(false);
    expect(tableView(true, {})).toBe(true);
  });
});

import { isWide, offersLogOut, offersWideToggle } from './layout';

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
});

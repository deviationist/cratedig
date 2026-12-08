import { fit, labelOf } from './navFit';

// A menu as wide as its items would be at each step, in a window `room` wide.
// jsdom lays nothing out, so the widths are the test's to say.
const menu = (widths, room = 1_280) => {
  const nav = document.createElement('div');
  nav.innerHTML = `
    <a href="/chat"><div class="item"><i class="comment icon"></i>Chat<span class="unread-badge">3</span></div></a>
    <div class="item" title="Let the page use the width of the window"><i class="expand icon"></i>Wide</div>
    <a data-injected-menu="Injected item"><div class="item"><i class="sitemap icon"></i>Injected item</div></a>`;
  Object.defineProperty(nav, 'clientWidth', { get: () => nav.room });
  nav.room = room;
  Object.defineProperty(nav, 'scrollWidth', {
    get: () => widths[nav.dataset.fit ?? ''],
  });
  return nav;
};

const titles = (nav) =>
  [...nav.querySelectorAll('.item')].map((item) => item.getAttribute('title'));

describe('fit', () => {
  it('leaves a menu that fits as Semantic draws it', () => {
    const nav = menu({ '': 1_242, icons: 700, tight: 1_000 });
    expect(fit(nav, true)).toBe('');
    expect(nav.dataset.fit).toBeUndefined();
  });

  it('draws the items closer together when that is enough', () => {
    // fourteen items and one injected: 1326px in a 1280px window
    const nav = menu({ '': 1_326, icons: 700, tight: 1_080 });
    expect(fit(nav, true)).toBe('tight');
    expect(nav.dataset.fit).toBe('tight');
    expect(titles(nav)[0]).toBeNull();
  });

  it('shows icons alone when nothing wider fits, each label as a tooltip', () => {
    const nav = menu({ '': 1_326, icons: 700, tight: 1_080 }, 800);
    expect(fit(nav, true)).toBe('icons');
    // the label, not the badge's count beside it; a title already there kept
    expect(titles(nav)).toEqual([
      'Chat',
      'Let the page use the width of the window',
      'Injected item',
    ]);
  });

  it('goes back to the labels when the window grows, and takes only its own tooltips', () => {
    const nav = menu({ '': 1_326, icons: 700, tight: 1_080 }, 800);
    fit(nav, true);
    nav.room = 1_400;
    expect(fit(nav, true)).toBe('');
    expect(titles(nav)).toEqual([
      null,
      'Let the page use the width of the window',
      null,
    ]);
  });

  it('keeps the last step when even that does not fit, and the menu scrolls', () => {
    const nav = menu({ '': 1_326, icons: 900, tight: 1_080 }, 800);
    expect(fit(nav, true)).toBe('icons');
  });

  it('does nothing in the phone layout, which has its own bar', () => {
    const nav = menu({ '': 1_326, icons: 700, tight: 1_080 }, 800);
    nav.dataset.fit = 'icons';
    expect(fit(nav, false)).toBe('');
    expect(nav.dataset.fit).toBeUndefined();
  });
});

describe('labelOf', () => {
  it("is the item's own text, without a badge in it", () => {
    const item = document.createElement('div');
    item.innerHTML =
      '<i class="icon"></i> Rooms <span class="unread-badge">12</span>';
    expect(labelOf(item)).toBe('Rooms');
  });
});

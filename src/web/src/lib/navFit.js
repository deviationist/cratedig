/**
 * Fitting the desktop menu into the window it is in.
 *
 * Semantic's labelled icon menu gives every item at least 6em and 1.14em of
 * padding either side, so the fourteen items here need 1242px -- and one more,
 * a pending action, an update, Log Out, or an item a deployment injects, takes
 * it past a 1280px window. Past that the menu scrolls sideways with nothing to
 * say it does, and whatever is at its right-hand end is simply cut off.
 *
 * Which items are there changes while the app runs, so no fixed breakpoint is
 * right for every set of them. The menu is measured instead, and each step
 * tried until one fits: the items closer together first, then their icons
 * alone, each label kept for screen readers and given as a tooltip. A step
 * is a `data-fit` attribute on the menu; App.css draws it, inside the desktop
 * layout's media query only, since the phone layout has its own bar.
 */

// the desktop layout: App.css draws the menu across the top only here, and
// the phone layout's bar and panel otherwise. The same query as App.css's.
export const DESKTOP =
  '(min-width: 768px) and (min-height: 501px), (min-width: 768px) and (orientation: portrait)';

// in order: each is tried only if the one before still does not fit
export const STEPS = ['tight', 'icons'];

// marks a tooltip this module added, so it can take away exactly those
const OURS = 'fitTitle';

const items = (nav) => [...nav.querySelectorAll('.item')];

/**
 * An item's label: its own text, not a count badge's inside it.
 */
export const labelOf = (item) =>
  [...item.childNodes]
    .filter((node) => node.nodeType === Node.TEXT_NODE)
    .map((node) => node.textContent)
    .join('')
    .trim();

const tooltips = (nav, on) => {
  for (const item of items(nav)) {
    if (on && !item.title) {
      const label = labelOf(item);
      if (label) {
        item.title = label;
        item.dataset[OURS] = '';
      }
    } else if (!on && OURS in item.dataset) {
      item.removeAttribute('title');
      delete item.dataset[OURS];
    }
  }
};

const fits = (nav) => nav.scrollWidth <= nav.clientWidth;

/**
 * Set the widest step at which the menu fits, and return it: '' for the menu
 * as Semantic draws it. Past the last step the menu scrolls, as it did.
 */
export const fit = (nav, desktop = window.matchMedia?.(DESKTOP).matches) => {
  delete nav.dataset.fit;
  let step = '';
  if (desktop) {
    for (const next of STEPS) {
      if (fits(nav)) break;
      nav.dataset.fit = next;
      step = next;
    }
  }

  tooltips(nav, step === 'icons');
  return step;
};

/**
 * Keep the menu fitted: on a resize, and whenever its items change -- one
 * arriving, a badge's count, an item injected after the app drew the menu.
 * Measured once per frame at most. Returns the function that stops it.
 */
export const watch = (nav) => {
  let frame = 0;
  const schedule = () => {
    if (!frame) {
      frame = window.requestAnimationFrame(() => {
        frame = 0;
        fit(nav);
      });
    }
  };

  // the menu's own size, which a step changes too: the next measure then
  // finds the same step, so it settles rather than going round
  const sized = new ResizeObserver(schedule);
  sized.observe(nav);
  // what is in it; not attributes, which are this module's own writing
  const changed = new MutationObserver(schedule);
  changed.observe(nav, { characterData: true, childList: true, subtree: true });
  window.addEventListener('resize', schedule);
  schedule();

  return () => {
    window.cancelAnimationFrame(frame);
    sized.disconnect();
    changed.disconnect();
    window.removeEventListener('resize', schedule);
  };
};

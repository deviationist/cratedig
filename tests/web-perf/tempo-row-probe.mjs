/*
 * Does the tempo panel's bottom row -- MT, Fixed, Reset -- stay inside the
 * panel, in each of Fixed's three shapes?
 *
 * It did not while Fixed's tempo was being typed. The field in it was
 * `width: auto`, and an <input> with no width is as wide as its `size`, twenty
 * characters, whatever its flex-basis says; the row's middle column is never
 * narrower than its content (`minmax(max-content, 2fr)`, so `Fixed 120.25` is
 * not cut), so the column took the twenty characters, MT and Reset were left a
 * sliver each, and Reset, which cannot go under its own word, stood out past
 * the panel's edge.
 *
 * Needs no server: the panel's markup is written out here, as Tempo.jsx
 * renders it, and laid out with the built stylesheet, in Chromium and in
 * WebKit (the Mac app's engine), light and dark, every range chosen, and in
 * a phone's narrow window.
 *
 *   (cd src/web && npm run build)
 *   node tests/web-perf/tempo-row-probe.mjs [stylesheet] [screenshot folder] [name]
 *
 * The stylesheet defaults to the build's; another one (a build from before a
 * change) can be named to compare, and `name` then tells the two sets of
 * screenshots apart. Reports, per case: the row's width, MT's,
 * the middle's, the field's and Reset's, how far Reset stands out past the
 * row (`spill`), and a line for the rest of the panel -- the boxes of
 * everything above the row -- which should read the same in all three shapes.
 * Exits 1 if anything spills or the rest of the panel moves.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium, webkit } from 'playwright';

const here = dirname(fileURLToPath(import.meta.url));
const built = join(here, '../../src/web/build/static/css');
const sheet =
  process.argv[2] ||
  join(
    built,
    readdirSync(built).find((name) => /^main\..*\.css$/u.test(name)),
  );
const shots = process.argv[3] ?? null;
// a name for the screenshots, so two stylesheets' do not overwrite each other
const tag = process.argv[4] ?? 'now';
const css = readFileSync(sheet, 'utf8');

const RANGES = ['±6%', '±10%', '±16%', 'WIDE'];
const SPANS = [6, 10, 16, 100];

// Fixed's three shapes, as Tempo.jsx renders them
const FIXED = {
  set: `
    <div class="player-tempo-fixed">
      <button aria-pressed="true" type="button">Fixed<span class="player-tempo-fixed-value"> 126.25</span></button>
      <button aria-label="Clear the fixed tempo" class="player-tempo-clear" type="button"><svg width="12" height="12"></svg></button>
      <button aria-label="Change the fixed tempo" class="player-tempo-edit" type="button"><svg width="14" height="14"></svg></button>
    </div>`,
  text: `
    <div class="player-tempo-fixed">
      <button aria-pressed="false" type="button">Fixed</button>
    </div>`,
  typing: `
    <div class="player-tempo-fixed player-tempo-typing">
      <input aria-label="Fixed tempo in BPM" class="player-tempo-field" inputmode="decimal" placeholder="—" type="text" value="126.25" />
      <span class="player-tempo-unit">BPM</span>
    </div>`,
};

const markup = (shape, range) => `
  <div class="player player-wide" style="bottom: 0">
    <div class="player-tempo player-tempo-wide">
      <div aria-label="Tempo" class="player-tempo-panel" role="group">
        <button aria-label="Close tempo" class="player-icon-button player-tempo-close" type="button"></button>
        <div class="player-tempo-head">
          <input aria-label="Tempo in BPM" class="player-tempo-field" inputmode="decimal" type="text" value="126.25" />
          <span class="player-tempo-unit">BPM</span>
        </div>
        <div class="player-tempo-sub">
          <span class="player-tempo-change player-tempo-up">+1.00%</span>
          <span class="player-tempo-from">from 125.00</span>
        </div>
        <div class="player-tempo-row">
          <button aria-label="Slower" class="player-tempo-nudge" type="button">−</button>
          <input aria-label="Tempo fader" class="player-tempo-fader player-tempo-up" max="${SPANS[range]}" min="-${SPANS[range]}" step="0.02" type="range" value="1" />
          <button aria-label="Faster" class="player-tempo-nudge" type="button">+</button>
        </div>
        <div aria-hidden="true" class="player-tempo-scale">
          <span>−${SPANS[range]}</span><span>0</span><span>+${SPANS[range]}</span>
        </div>
        <div aria-label="Tempo range" class="player-tempo-ranges" role="radiogroup">
          ${RANGES.map((label, index) => `<button aria-checked="${index === range}" role="radio" type="button">${label}</button>`).join('')}
        </div>
        <div class="player-tempo-buttons">
          <button aria-label="Master Tempo" aria-pressed="true" type="button">MT</button>
          ${FIXED[shape]}
          <button type="button">Reset</button>
        </div>
      </div>
    </div>
  </div>`;

const measure = () => {
  const panel = document.querySelector('.player-tempo-panel');
  const row = panel.querySelector('.player-tempo-buttons');
  const rowRect = row.getBoundingClientRect();
  const width = (el) => (el ? Math.round(el.getBoundingClientRect().width) : null);
  // where a box is within the panel: left, top, width, height
  const panelRect = panel.getBoundingClientRect();
  const box = (el) => {
    const r = el.getBoundingClientRect();

    return [r.left - panelRect.left, r.top - panelRect.top, r.width, r.height]
      .map((n) => Math.round(n * 10) / 10)
      .join(' ');
  };
  const [mt, middle, reset] = row.children;

  return {
    field: width(row.querySelector('.player-tempo-field')),
    middle: width(middle),
    mt: width(mt),
    panel: `${Math.round(panelRect.width)}x${Math.round(panelRect.height)}`,
    reset: width(reset),
    // everything above the row, and the row's own place
    rest: [
      ...panel.querySelectorAll(
        '.player-tempo-head, .player-tempo-head *, .player-tempo-sub, .player-tempo-row *, .player-tempo-scale *, .player-tempo-ranges, .player-tempo-ranges *',
      ),
      row,
    ]
      .map(box)
      .join(' | '),
    row: width(row),
    // a word that does not fit its button is cut, not spilt: counted too
    short: [mt, reset].filter((el) => el.scrollWidth > el.clientWidth).length,
    spill: Math.max(
      0,
      Math.round(reset.getBoundingClientRect().right - rowRect.right),
    ),
  };
};

// the window: a desktop's, where the panel is its full 22rem, and a small
// phone's, where it is the window less its margins
const WIDE = 1280;
const CASES = [
  ['light', WIDE],
  ['dark', WIDE],
  ['light', 320],
];

let failed = false;
const pad = (value, width) => String(value ?? '-').padStart(width);

for (const [engine, type] of [
  ['chromium', chromium],
  ['webkit', webkit],
]) {
  const browser = await type.launch();

  for (const [theme, width] of CASES) {
    const page = await browser.newPage({ viewport: { height: 700, width } });

    console.log(`\n=== ${engine}, ${theme}, ${width}px window ===`);
    console.log('range shape   panel     row    mt middle field reset spill  rest');

    for (const range of RANGES.keys()) {
      let first = null;

      for (const shape of ['text', 'set', 'typing']) {
        await page.setContent(
          `<!doctype html><html class="${theme === 'dark' ? 'dark' : ''}"><head><style>${css}</style></head>` +
            `<body>${markup(shape, range)}</body></html>`,
        );

        if (shape === 'typing') {
          await page.focus('.player-tempo-buttons .player-tempo-field');
        }

        // the first page an engine lays out is measured with a fallback font
        // otherwise, a fraction of a pixel off the rest
        await page.evaluate(() => document.fonts.ready);

        const m = await page.evaluate(measure);

        first ??= m.rest;
        const same = m.rest === first;
        const bad = m.spill > 0 || m.short > 0 || !same;

        failed ||= bad;
        console.log(
          `${RANGES[range].padEnd(5)} ${shape.padEnd(6)} ${pad(m.panel, 8)} ${pad(m.row, 5)} ${pad(m.mt, 5)} ` +
            `${pad(m.middle, 6)} ${pad(m.field, 5)} ${pad(m.reset, 5)} ${pad(m.spill, 5)}  ` +
            `${same ? 'same' : 'MOVED'}${m.short > 0 ? '  CUT' : ''}`,
        );

        if (shots && width === WIDE) {
          await page
            .locator('.player-tempo-panel')
            .screenshot({
              path: join(
                shots,
                `${tag}-${engine}-${theme}-${RANGES[range].replace(/[^\dA-Z]/gu, '')}-${shape}.png`,
              ),
            });
        }
      }
    }

    await page.close();
  }

  await browser.close();
}

process.exit(failed ? 1 : 0);

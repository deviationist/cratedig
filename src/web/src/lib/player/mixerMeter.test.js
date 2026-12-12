import { dbfs, METER_FLOOR } from './meter';
import {
  CLIP_LAMP,
  drawMixerLeds,
  drawMixerPanel,
  drawStripLeds,
  drawStripPanel,
  LED_GHOST,
  LED_LIT,
  masterLit,
  MIXER_MARKS,
  MIXER_RELEASE_DB_S,
  mixerLayout,
  mixerPaint,
  onScale,
  release,
  STRIP_H,
  STRIP_MIN_W,
  stripLayout,
  toneOf,
} from './mixerMeter';

// the mixer-style meter: its scale, its two bars standing up in the wide bar
// and lying down in the drawer, and how it moves. The rules that keep it
// truthful are tested hardest: a row lights only at its mark, the red row only
// at full scale, nothing but the two bars ever, and CLIP only for a file that
// clips, whatever the level says

describe('the scale', () => {
  it('has its top mark at full scale, and 0 at -12 dBFS', () => {
    expect(onScale(0)).toBe(12);
    expect(onScale(-12)).toBe(0);
    expect(MIXER_MARKS[0]).toBe(12);
  });

  it('is printed as the hardware prints it, top to bottom', () => {
    expect(MIXER_MARKS).toEqual([
      12, 9, 6, 3, 0, -3, -6, -9, -12, -15, -18, -24,
    ]);
  });

  it('is red at the top, orange from +9 to 0, yellow-green below', () => {
    expect(MIXER_MARKS.map(toneOf)).toEqual([
      'red',
      'orange',
      'orange',
      'orange',
      'orange',
      'green',
      'green',
      'green',
      'green',
      'green',
      'green',
      'green',
    ]);
  });
});

describe('which rows light', () => {
  it('lights nothing for silence', () => {
    expect(masterLit(METER_FLOOR)).toBe(0);
    expect(masterLit(dbfs(0))).toBe(0);
  });

  it('lights a row at its mark and not a hair below it', () => {
    // -24 on the scale
    expect(masterLit(-36)).toBe(1);
    expect(masterLit(-36.5)).toBe(0);
    // 0 on the scale: 0 and everything under it
    expect(masterLit(-12)).toBe(8);
    expect(masterLit(-12.5)).toBe(7);
    // +9
    expect(masterLit(-3)).toBe(11);
  });

  it('lights the red row at full scale and only there', () => {
    expect(masterLit(-0.05)).toBe(11);
    expect(masterLit(0)).toBe(12);
  });

  it('lights it at 16-bit full scale whichever way the peak points', () => {
    // +32767 is 32767/32768 of the float full scale, -0.0003 dBFS; -32768 is
    // exactly -1. A clipped 16-bit file peaks at both
    expect(masterLit(dbfs(32_767 / 32_768))).toBe(12);
    expect(masterLit(dbfs(1))).toBe(12);
  });

  it('shows an overshoot past full scale as the top row, never more', () => {
    // a lossy decode of a clean file reaches +1.44 dBFS (meter.js)
    expect(masterLit(1.44)).toBe(MIXER_MARKS.length);
  });

  it('paints the two sides and CLIP, nothing else', () => {
    expect(mixerPaint([-20, -6], 'none')).toEqual({
      clip: 'none',
      master: [-20, -6],
    });
  });
});

describe('how it moves', () => {
  it('goes up at once', () => {
    expect(release(-3, -40, 16)).toBe(-3);
  });

  it('falls 20 dB in 1.7 s, the DIN peak meter’s fall', () => {
    expect(release(METER_FLOOR, 0, 1_700)).toBeCloseTo(-20, 6);
    expect(MIXER_RELEASE_DB_S).toBeCloseTo(11.76, 2);
  });

  it('is timed by the clock, so a faster screen does not fall faster', () => {
    // two 60 Hz frames and four 120 Hz frames cover the same 33 ms
    let at60 = 0;

    for (let index = 0; index < 2; index++) {
      at60 = release(METER_FLOOR, at60, 1_000 / 60);
    }

    let at120 = 0;

    for (let index = 0; index < 4; index++) {
      at120 = release(METER_FLOOR, at120, 1_000 / 120);
    }

    expect(at120).toBeCloseTo(at60, 9);
  });

  it('never falls below what is there, nor below the floor', () => {
    expect(release(-10, -9.9, 1_000)).toBe(-10);
    expect(release(METER_FLOOR, -59, 10_000)).toBe(METER_FLOOR);
  });
});

/* --- drawing --------------------------------------------------------------- */

// a context that records what was drawn, with the fill it was drawn in, so the
// picture can be asserted rather than eyeballed. Anything else a drawing asks
// of it is accepted and ignored
const fakeContext = () => {
  const calls = [];
  let fill = '';
  const target = {
    fill: () => calls.push({ args: [], fill, op: 'fill' }),
    fillRect: (...args) => calls.push({ args, fill, op: 'fillRect' }),
    fillText: (...args) => calls.push({ args, fill, op: 'fillText' }),
    stroke: () => calls.push({ args: [], fill, op: 'stroke' }),
  };
  const context = new Proxy(target, {
    get: (object, key) =>
      key === 'fillStyle' ? fill : key in object ? object[key] : () => {},
    set: (object, key, value) => {
      if (key === 'fillStyle') {
        fill = value;
      } else {
        object[key] = value;
      }

      return true;
    },
  });

  return { calls, context };
};

const BAR = mixerLayout(30, 70);
// a 390px phone's drawer, less its padding: the strip's usual width
const STRIP = stripLayout(350);
const LIT = new Set(Object.values(LED_LIT));
const GHOST = new Set(Object.values(LED_GHOST));
const INK = 'rgb(140, 140, 140)';

const paint = (over = {}) => ({
  clip: 'none',
  master: [METER_FLOOR, METER_FLOOR],
  ...over,
});

const rects = (calls) => calls.filter((call) => call.op === 'fillRect');
const texts = (calls) => calls.filter((call) => call.op === 'fillText');

describe('the wide bar: two columns standing up', () => {
  it('draws nothing over the still layer in silence', () => {
    const { calls, context } = fakeContext();
    drawMixerLeds(context, BAR, paint());
    expect(calls).toEqual([]);
  });

  it('lights each side’s own column from the bottom, in the row’s colour', () => {
    const { calls, context } = fakeContext();
    drawMixerLeds(context, BAR, paint({ master: [-12, -3] }));
    const left = rects(calls).filter(
      (call) => call.args[0] === BAR.master[0].x,
    );
    const right = rects(calls).filter(
      (call) => call.args[0] === BAR.master[1].x,
    );
    expect(left).toHaveLength(8);
    expect(right).toHaveLength(11);
    // the highest lit, the one nearest the top
    const top = left.toSorted((a, b) => a.args[1] - b.args[1])[0];
    expect(top.fill).toBe(LED_LIT.orange);
  });

  it('lights only the two columns, however loud', () => {
    const { calls, context } = fakeContext();
    drawMixerLeds(context, BAR, paint({ master: [3, 3] }));
    const lit = rects(calls).filter((call) => LIT.has(call.fill));
    expect(lit).toHaveLength(2 * MIXER_MARKS.length);

    for (const call of lit) {
      expect([BAR.master[0].x, BAR.master[1].x]).toContain(call.args[0]);
    }
  });

  it('has CLIP as a lamp over the pair, answering about the file', () => {
    const loud = fakeContext();
    drawMixerLeds(loud.context, BAR, paint({ master: [1.44, 1.44] }));
    expect(
      rects(loud.calls).filter((call) => call.args[1] === BAR.clip.y),
    ).toEqual([]);

    const here = fakeContext();
    drawMixerLeds(here.context, BAR, paint({ clip: 'here' }));
    expect(here.calls).toEqual([
      {
        args: [BAR.clip.x, BAR.clip.y, BAR.clip.w, BAR.clip.h],
        fill: CLIP_LAMP.here,
        op: 'fillRect',
      },
    ]);
  });

  it('is the bars alone: no panel, no print, unlit LEDs faint and see-through', () => {
    const { calls, context } = fakeContext();
    drawMixerPanel(context, BAR);
    expect(calls.filter((call) => call.op !== 'fillRect')).toEqual([]);
    const leds = rects(calls).filter((call) => call.args[1] >= BAR.rows[0].y);
    expect(leds).toHaveLength(MIXER_MARKS.length * 2);

    for (const call of leds) {
      expect(GHOST.has(call.fill)).toBe(true);
    }

    expect(rects(calls).find((call) => call.args[1] === BAR.clip.y)?.fill).toBe(
      LED_GHOST.red,
    );

    for (const ghost of GHOST) {
      expect(ghost).toMatch(/^rgba\(.*,\s*0?\.\d+\)$/u);
    }
  });

  it('fits the bar: every row inside it, each LED at least two pixels tall', () => {
    expect(BAR.rows).toHaveLength(MIXER_MARKS.length);

    for (const row of BAR.rows) {
      expect(row.h).toBeGreaterThanOrEqual(2);
      expect(row.y).toBeGreaterThanOrEqual(0);
      expect(row.y + row.h).toBeLessThanOrEqual(BAR.h);
    }

    const [left, right] = BAR.master;
    expect(left.x).toBeGreaterThan(0);
    expect(right.x).toBeGreaterThan(left.x + left.w);
    expect(right.x + right.w).toBeLessThan(BAR.w);
  });
});

describe('the drawer: the two bars on their side', () => {
  it('has twelve segments, the quietest mark on the left', () => {
    expect(STRIP.cells.map((cell) => cell.mark)).toEqual(
      [...MIXER_MARKS].reverse(),
    );

    for (let index = 1; index < STRIP.cells.length; index++) {
      const before = STRIP.cells[index - 1];
      expect(STRIP.cells[index].x).toBeGreaterThan(before.x + before.w);
    }
  });

  it('prints each mark once, over its own segment, with L, R and CLIP', () => {
    const { calls, context } = fakeContext();
    drawStripPanel(context, STRIP, INK);
    const printed = texts(calls);

    for (const cell of STRIP.cells) {
      const mark = printed.filter((call) => call.args[0] === String(cell.mark));
      expect(mark).toHaveLength(1);
      expect(mark[0].args[1]).toBeCloseTo(cell.x + cell.w / 2, 6);
      expect(mark[0].fill).toBe(INK);
    }

    for (const word of ['L', 'R', 'CLIP']) {
      expect(printed.filter((call) => call.args[0] === word)).toHaveLength(1);
    }

    expect(printed.find((call) => call.args[0] === 'CLIP')?.fill).toBe(
      CLIP_LAMP.none,
    );
  });

  it('has no panel: every segment unlit as the see-through tint of its colour', () => {
    const { calls, context } = fakeContext();
    drawStripPanel(context, STRIP, INK);
    expect(
      calls.filter((call) => ['fill', 'stroke'].includes(call.op)),
    ).toEqual([]);
    const segments = rects(calls);
    expect(segments).toHaveLength(MIXER_MARKS.length * 2);

    for (const call of segments) {
      expect(GHOST.has(call.fill)).toBe(true);
    }
  });

  it('lights each side’s own bar from the left, in the mark’s colour', () => {
    const { calls, context } = fakeContext();
    drawStripLeds(context, STRIP, paint({ master: [-12, -3] }));
    const top = rects(calls).filter((call) => call.args[1] === STRIP.bars[0].y);
    const bottom = rects(calls).filter(
      (call) => call.args[1] === STRIP.bars[1].y,
    );
    expect(top).toHaveLength(8);
    expect(bottom).toHaveLength(11);
    expect(top[0].args[0]).toBe(STRIP.cells[0].x);
    expect(top[0].fill).toBe(LED_LIT.green);
    expect(top[7].fill).toBe(LED_LIT.orange);
  });

  it('lights nothing in silence, and the red end at full scale only', () => {
    const quiet = fakeContext();
    drawStripLeds(quiet.context, STRIP, paint());
    expect(quiet.calls).toEqual([]);

    const near = fakeContext();
    drawStripLeds(near.context, STRIP, paint({ master: [-0.05, -0.05] }));
    expect(
      rects(near.calls).filter((call) => call.fill === LED_LIT.red),
    ).toEqual([]);

    const full = fakeContext();
    drawStripLeds(full.context, STRIP, paint({ master: [0, 0] }));
    expect(
      rects(full.calls).filter((call) => call.fill === LED_LIT.red),
    ).toHaveLength(2);
  });

  it('has CLIP answer about the file, not the level', () => {
    const loud = fakeContext();
    drawStripLeds(loud.context, STRIP, paint({ master: [1.44, 1.44] }));
    expect(texts(loud.calls)).toEqual([]);

    const here = fakeContext();
    drawStripLeds(here.context, STRIP, paint({ clip: 'here' }));
    expect(here.calls).toEqual([
      {
        args: ['CLIP', STRIP.clip.x, STRIP.clip.y],
        fill: CLIP_LAMP.here,
        op: 'fillText',
      },
    ]);
  });

  it('fits: everything inside the strip, segments wide enough for their mark', () => {
    for (const layout of [
      STRIP,
      stripLayout(STRIP_MIN_W),
      stripLayout(300),
      stripLayout(500),
    ]) {
      expect(layout.h).toBe(STRIP_H);
      const first = layout.cells[0];
      const last = layout.cells.at(-1);
      expect(first.x).toBeGreaterThan(layout.sideX);
      expect(last.x + last.w).toBeLessThan(layout.clip.x - 12);
      expect(layout.clip.x + 12).toBeLessThanOrEqual(layout.w);

      for (const bar of layout.bars) {
        expect(bar.y + bar.h).toBeLessThanOrEqual(layout.h);
      }

      expect(layout.bars[0].y).toBeGreaterThan(
        layout.print.y + layout.print.font / 2,
      );
      expect(layout.bars[1].y).toBeGreaterThan(
        layout.bars[0].y + layout.bars[0].h,
      );
      // the widest mark, "-24", is 1.45 of its size wide (13px at 9px, 11.6px
      // at 8px, Chromium): each mark's centre that far from the next, plus 2px
      const pitch = layout.cells[1].x - layout.cells[0].x;
      expect(pitch).toBeGreaterThanOrEqual(1.45 * layout.print.font + 2);
    }
  });

  it('prints the marks a size smaller when narrow', () => {
    expect(stripLayout(STRIP_MIN_W).print.font).toBe(8);
    expect(stripLayout(223).print.font).toBe(8);
    expect(stripLayout(300).print.font).toBe(9);
  });
});

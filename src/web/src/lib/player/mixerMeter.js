/*
 * The output meter drawn as a club mixer's: LED columns modelled on the master
 * section of Pioneer's XDJ-RX2. The meter's default look; off, the player draws
 * the ladder in meter.js, which nothing here changes, nor the audio graph: this
 * reads the same two analyser taps.
 *
 * Where. The wide bar has the two bars standing up, 30x70, no print
 * (mixerLayout); the phone's drawer has them on their side across its width,
 * the marks printed above (stripLayout).
 *
 * Two bars, left and right: the master section only. MASTER is what you hear,
 * one block per row. The hardware's channel columns are left out: the player
 * is one deck, and a CH1 (the same sound again) and a CH2 (a channel with
 * nothing on it) would say nothing the pair does not.
 *
 * Where 0 sits. Pioneer publishes no dBFS figure for its meters. The
 * DJM-900NXS2 manual gives three numbers that agree: MASTER1 has a standard
 * output of +6 dBu and a rated maximum of +25 dBu -- 19 dB above the level the
 * meter calls 0 -- and DIGITAL MASTER OUT LEVEL comes set to -19 dB, so the
 * digital output reaches full scale where the analogue one reaches its maximum.
 * Read together, the hardware's 0 is about -19 dBFS and its top mark, +12, is
 * still 7 dB short of full scale; its manuals ask for peaks around 0 dB, with
 * the TRIM doing the work.
 *
 * This player has no trim, and the tracks it plays are mastered to peak within
 * a dB of full scale. Mapped like the hardware, every one of them would sit
 * past the top mark from the first beat, and a meter pinned in the red says
 * nothing. So the scale is anchored to the one level that means the same for
 * every file: the top mark, +12, is 0 dBFS, and 0 on the scale is -12 dBFS. A
 * row lights at or above its mark. A loud master peaks in the orange, the way a
 * hot channel does on the hardware; the red row lights only when the stream
 * reaches full scale -- which the lossy decode of a clean file can, so like the
 * ladder's red it means loud, not clipped (see meter.js).
 *
 * How it moves. Attack is the analyser's: the sample peak of the last 1024
 * samples (~21 ms), read every frame, as the ladder reads it. Pioneer's manuals
 * give no release time and no peak hold, so the release is the broadcast peak
 * meter's instead: IEC 60268-10 Type I (DIN) falls back 20 dB in 1.7 s. Timed
 * by the clock, not per frame, so a 120 Hz screen does not fall twice as fast.
 * No peak-hold LED: the hardware shows none.
 *
 * CLIP answers about the file, as the ladder's light does: faint when it does
 * not clip, dim when it clips somewhere, bright while the playhead is on the
 * clipping (clipState). Lit from the meter's own reading it would light on
 * clean files, for the lossy-decode reason above.
 */

import { METER_FLOOR } from './meter';

// the marks beside the columns, top to bottom; one row of LEDs each
export const MIXER_MARKS = [12, 9, 6, 3, 0, -3, -6, -9, -12, -15, -18, -24];

// 0 on the printed scale, in dBFS. The top mark is then full scale
export const MIXER_ZERO_DBFS = -12;

// how fast lit LEDs fall back, in dB a second: 20 dB in 1.7 s
export const MIXER_RELEASE_DB_S = 20 / 1.7;

// the colour a row is printed in, by its mark: red at the top, orange from +9
// down to 0, yellow-green below
export const toneOf = (mark) =>
  mark >= 12 ? 'red' : mark >= 0 ? 'orange' : 'green';

// a level in dBFS, on the printed scale
export const onScale = (dbfs) => dbfs - MIXER_ZERO_DBFS;

// a level this close under a mark still lights it. 16-bit audio's positive full
// scale is 32767/32768 of the float one, -0.0003 dBFS, and a file at full scale
// must light the top row whichever way its peak points
export const MIXER_SLACK_DB = 0.01;

// whether a level, dBFS, lights an LED whose mark is `mark` on the scale
export const lights = (dbfs, mark) => onScale(dbfs) + MIXER_SLACK_DB >= mark;

// how many rows are lit, counted from the bottom
export const masterLit = (dbfs) =>
  MIXER_MARKS.filter((mark) => lights(dbfs, mark)).length;

// the level shown, after the release: up at once, down no faster than
// MIXER_RELEASE_DB_S. `ms` is the time since `shown` was drawn
export const release = (db, shown, ms) => {
  if (db >= shown) {
    return db;
  }

  return Math.max(
    db,
    METER_FLOOR,
    shown - (MIXER_RELEASE_DB_S * Math.max(0, ms)) / 1_000,
  );
};

/* --- the colours ------------------------------------------------------------- */

// lit. Unlit is the same colour faint and see-through (LED_GHOST): neither
// shape has a panel behind it, so the player's own surface shows through, light
// theme or dark
export const LED_LIT = { green: '#b9f22f', orange: '#ffa024', red: '#ff3b2f' };
export const LED_GHOST = {
  green: 'rgba(185,242,47,.25)',
  orange: 'rgba(255,160,36,.25)',
  red: 'rgba(255,59,47,.25)',
};

// CLIP: unlit as faint as the LEDs, dim when the file clips somewhere, bright
// while the playhead is on it
export const CLIP_LAMP = {
  here: '#ff4136',
  none: LED_GHOST.red,
  somewhere: '#a52a22',
};

const FONT = 'system-ui, -apple-system, "Segoe UI", sans-serif';

// what to light: the two sides as shown (after the release), and CLIP
export const mixerPaint = (shown, clip) => ({ clip, master: shown });

/* --- the wide bar: two columns standing up ----------------------------------- */

/*
 * Where everything goes in the bar's meter, `width` x `height` CSS pixels: the
 * pair in the middle, CLIP a lamp over them, no print -- at the bar's height
 * twelve rows of print would be 3px type.
 */
export const mixerLayout = (width, height) => {
  const clipH = 3;
  const clipY = 4;
  const top = clipY + clipH + 3;
  const bottom = height - 4;
  const pitch = (bottom - top) / MIXER_MARKS.length;
  const ledH = pitch * 0.64;
  const rows = MIXER_MARKS.map((_, index) => ({
    h: ledH,
    y: top + index * pitch + (pitch - ledH) / 2,
  }));
  const middle = width / 2;
  const masterW = Math.max(4, width * 0.24);
  const gap = Math.max(1.5, width * 0.03);
  const master = [
    { h: bottom - top, w: masterW, x: middle - gap / 2 - masterW, y: top },
    { h: bottom - top, w: masterW, x: middle + gap / 2, y: top },
  ];
  const pair = masterW * 2 + gap;

  return {
    clip: { h: clipH, w: pair, x: middle - pair / 2, y: clipY },
    h: height,
    master,
    rows,
    w: width,
  };
};

// everything that does not move, every LED unlit. Drawn once per size into a
// layer of its own, so a frame is that layer and the lit LEDs over it
export const drawMixerPanel = (context, layout) => {
  context.clearRect(0, 0, layout.w, layout.h);

  for (const [index, mark] of MIXER_MARKS.entries()) {
    const row = layout.rows[index];
    context.fillStyle = LED_GHOST[toneOf(mark)];

    for (const column of layout.master) {
      context.fillRect(column.x, row.y, column.w, row.h);
    }
  }

  context.fillStyle = CLIP_LAMP.none;
  context.fillRect(layout.clip.x, layout.clip.y, layout.clip.w, layout.clip.h);
};

// the LEDs that are lit, over drawMixerPanel's layer
export const drawMixerLeds = (context, layout, paint) => {
  const count = MIXER_MARKS.length;

  for (const [side, db] of paint.master.entries()) {
    const lit = masterLit(db);
    const column = layout.master[side];

    for (let index = count - lit; index < count; index++) {
      const row = layout.rows[index];
      context.fillStyle = LED_LIT[toneOf(MIXER_MARKS[index])];
      context.fillRect(column.x, row.y, column.w, row.h);
    }
  }

  if (paint.clip !== 'none') {
    context.fillStyle = CLIP_LAMP[paint.clip];
    context.fillRect(
      layout.clip.x,
      layout.clip.y,
      layout.clip.w,
      layout.clip.h,
    );
  }
};

/* --- the drawer: the same two bars on their side -------------------------------
 *
 * A phone's drawer is tall and narrow, and a standing panel there would be a
 * box in one corner. Laid on its side the meter runs across the drawer under
 * the clock, L over R, quietest mark on the left, the hardware's twelve
 * segments under the twelve printed marks, CLIP at the loud end. Under 14px a
 * segment, the marks are printed a size smaller to keep them apart. */

// the strip's height, CSS pixels: a row of print and two bars
export const STRIP_H = 34;

// the narrowest the strip is drawn, CSS pixels: the marks at 8px still apart
// ("-24" is 11.6px at 8px in Chromium, on 14.5px centres here)
export const STRIP_MIN_W = 220;

const STRIP_SIDE_W = 12;
const STRIP_CLIP_W = 30;
const STRIP_GAP = 2;

export const stripLayout = (width, height = STRIP_H) => {
  const barH = 8;
  const bars = [
    { h: barH, y: 13 },
    { h: barH, y: 13 + barH + 4 },
  ];
  const x0 = STRIP_SIDE_W + 2;
  const x1 = width - STRIP_CLIP_W - 4;
  const marks = [...MIXER_MARKS].reverse();
  const cellW = (x1 - x0 - STRIP_GAP * (marks.length - 1)) / marks.length;
  const cells = marks.map((mark, index) => ({
    mark,
    w: cellW,
    x: x0 + index * (cellW + STRIP_GAP),
  }));
  const font = cellW < 14 ? 8 : 9;

  return {
    bars,
    cells,
    clip: {
      font,
      x: width - STRIP_CLIP_W / 2,
      y: (bars[0].y + bars[1].y + barH) / 2,
    },
    h: height,
    print: { font, y: 5 },
    sideX: STRIP_SIDE_W / 2,
    w: width,
  };
};

const drawStripClip = (context, layout, clip) => {
  context.textBaseline = 'middle';
  context.textAlign = 'center';
  context.font = `700 ${layout.clip.font}px ${FONT}`;
  context.fillStyle = CLIP_LAMP[clip];
  context.fillText('CLIP', layout.clip.x, layout.clip.y);
};

/*
 * Everything that does not move: the marks, L and R, CLIP unlit and every
 * segment unlit. `ink` is the player's dim text colour, read off the canvas, so
 * the print follows the theme.
 */
export const drawStripPanel = (context, layout, ink) => {
  context.clearRect(0, 0, layout.w, layout.h);
  context.textBaseline = 'middle';
  context.textAlign = 'center';
  context.fillStyle = ink;
  context.font = `600 ${layout.print.font}px ${FONT}`;

  for (const cell of layout.cells) {
    context.fillText(String(cell.mark), cell.x + cell.w / 2, layout.print.y);
  }

  context.font = `700 ${layout.print.font}px ${FONT}`;
  const [left, right] = layout.bars;
  context.fillText('L', layout.sideX, left.y + left.h / 2);
  context.fillText('R', layout.sideX, right.y + right.h / 2);

  for (const cell of layout.cells) {
    context.fillStyle = LED_GHOST[toneOf(cell.mark)];

    for (const bar of layout.bars) {
      context.fillRect(cell.x, bar.y, cell.w, bar.h);
    }
  }

  drawStripClip(context, layout, 'none');
};

// the segments that are lit, over drawStripPanel's layer, from the quiet end up
// to the level, each in its mark's colour
export const drawStripLeds = (context, layout, paint) => {
  for (const [side, db] of paint.master.entries()) {
    const bar = layout.bars[side];

    for (const cell of layout.cells.slice(0, masterLit(db))) {
      context.fillStyle = LED_LIT[toneOf(cell.mark)];
      context.fillRect(cell.x, bar.y, cell.w, bar.h);
    }
  }

  if (paint.clip !== 'none') {
    drawStripClip(context, layout, paint.clip);
  }
};

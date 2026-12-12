import { clipState, METER_FLOOR } from '../../lib/player/meter';
import {
  drawMixerLeds,
  drawMixerPanel,
  drawStripLeds,
  drawStripPanel,
  mixerLayout,
  mixerPaint,
  release,
  STRIP_H,
  stripLayout,
} from '../../lib/player/mixerMeter';
import React, { useCallback, useEffect, useRef, useState } from 'react';

/*
 * The mixer-style meter on screen: lib/player/mixerMeter.js's drawing, on a
 * canvas, from the levels the player already reads every frame.
 *
 * `bar`: the wide bar, 30x70 -- two columns standing up, no print. The bar has
 * 56px inside its padding; 70px reaches 7px into the padding either side
 * (.player-mixer in Player.css), so the rows are as tall as the bar allows
 * without the bar growing.
 *
 * `strip`: the phone's drawer, the two bars on their side under the clock, at
 * most 90% of the width, centred. STRIP_H tall, the marks printed above.
 */

export const MIXER_SIZE = { bar: { h: 70, w: 30 } };

export const MIXER_TITLE =
  'MASTER: the left and right of what you hear. 0 on the scale is −12 dBFS, so the top mark lights at full scale — loud, not clipping (a lossy decode overshoots). CLIP: whether the file itself clips — faint none, dim somewhere, bright here.';

// the still layer, drawn once per shape, size, pixel ratio and text colour.
// Module state: every copy of the meter at one size draws the same picture
const layers = new Map();

const layerFor = (key, width, height, dpr, draw) => {
  if (layers.has(key)) {
    return layers.get(key);
  }

  const layer = document.createElement('canvas');
  layer.width = Math.round(width * dpr);
  layer.height = Math.round(height * dpr);
  const context = layer.getContext('2d');

  if (context) {
    context.setTransform(dpr, 0, 0, dpr, 0, 0);
    draw(context);
  }

  layers.set(key, context ? layer : null);

  return context ? layer : null;
};

// sharp on the screen it is on, in steps of a half: a window moved to another
// screen redraws sharp on its next frame
const pixelRatio = () =>
  Math.max(1, Math.min(3, Math.round((window.devicePixelRatio || 1) * 2) / 2));

// the strip's width: whatever the drawer gives it, followed as it changes
const useWidth = (ref, on) => {
  const [width, setWidth] = useState(0);

  useEffect(() => {
    const element = ref.current;

    if (!on || !element) {
      return undefined;
    }

    const apply = () => setWidth(Math.round(element.clientWidth));
    apply();

    if (typeof ResizeObserver === 'undefined') {
      return undefined;
    }

    const observer = new ResizeObserver(apply);
    observer.observe(element);

    return () => observer.disconnect();
  }, [on, ref]);

  return width;
};

/**
 * The meter, drawn every frame while it plays.
 * @param {object} props - The meter's inputs.
 * @param {object} props.levels - A ref to the peak of each side this frame, dBFS: the player's own reading.
 * @param {boolean} props.live - Whether it is playing. Stopped, the LEDs go out at once rather than falling: a release
 * with nothing left to release reads as a stuck meter.
 * @param {Array<number>|undefined} props.clipLane - The file's clipping lane, for CLIP.
 * @param {object} props.clipAt - A ref to when the playhead last crossed clipping.
 * @param {string} props.shape - 'bar' or 'strip'.
 * @returns {object} The canvas.
 */
const MixerMeter = ({ clipAt, clipLane, levels, live, shape }) => {
  const ref = useRef(null);
  // what is lit now, after the release, and when it was drawn
  const shown = useRef({ at: 0, db: [METER_FLOOR, METER_FLOOR] });
  const strip = shape === 'strip';
  const measured = useWidth(ref, strip);
  const width = strip ? measured : MIXER_SIZE.bar.w;
  const height = strip ? STRIP_H : MIXER_SIZE.bar.h;
  const dpr = pixelRatio();

  const draw = useCallback(() => {
    const canvas = ref.current;
    const context = canvas?.getContext('2d');

    if (!canvas || !context || !width) {
      return;
    }

    const now = performance.now();
    const was = shown.current;
    const ms = was.at ? now - was.at : 0;
    const db = live
      ? levels.current.map((level, side) => release(level, was.db[side], ms))
      : [METER_FLOOR, METER_FLOOR];
    shown.current = { at: now, db };

    context.setTransform(dpr, 0, 0, dpr, 0, 0);
    context.clearRect(0, 0, width, height);
    const since = clipAt.current
      ? Date.now() - clipAt.current
      : Number.POSITIVE_INFINITY;
    const paint = mixerPaint(db, clipState(clipLane, since));

    if (strip) {
      // the print in the player's dim text colour, so it follows the theme
      const ink = getComputedStyle(canvas).color || '#888';
      const layout = stripLayout(width, height);
      const still = layerFor(
        `strip ${width}x${height}@${dpr} ${ink}`,
        width,
        height,
        dpr,
        (layer) => drawStripPanel(layer, layout, ink),
      );

      if (still) {
        context.drawImage(still, 0, 0, width, height);
      } else {
        drawStripPanel(context, layout, ink);
      }

      drawStripLeds(context, layout, paint);
    } else {
      const layout = mixerLayout(width, height);
      const still = layerFor(
        `bar ${width}x${height}@${dpr}`,
        width,
        height,
        dpr,
        (layer) => drawMixerPanel(layer, layout),
      );

      if (still) {
        context.drawImage(still, 0, 0, width, height);
      } else {
        drawMixerPanel(context, layout);
      }

      drawMixerLeds(context, layout, paint);
    }
  }, [clipAt, clipLane, dpr, height, levels, live, strip, width]);

  // every frame while it plays; once when it stops, which puts the LEDs out
  useEffect(() => {
    if (!live) {
      draw();
      return undefined;
    }

    let frame = 0;
    const tick = () => {
      draw();
      frame = requestAnimationFrame(tick);
    };

    frame = requestAnimationFrame(tick);

    return () => cancelAnimationFrame(frame);
  }, [draw, live]);

  return (
    <canvas
      aria-hidden="true"
      className={strip ? 'player-mixer player-strip' : 'player-mixer'}
      data-shape={shape}
      height={Math.round(height * dpr)}
      ref={ref}
      style={strip ? { height } : { height, width }}
      title={MIXER_TITLE}
      width={Math.round((width || 1) * dpr)}
    />
  );
};

export default MixerMeter;

import {
  bpmAt,
  describeRate,
  direction,
  rangeLabel,
  RANGES,
  signed,
  SPAN,
  STEP,
} from '../../lib/player/tempoControl';
import { CloseIcon } from './Icons';
import React, { useEffect, useRef } from 'react';

/*
 * The tempo control on the player bar: a readout that is also the button, and
 * the panel it opens. The rules are in lib/player/tempoControl.js; this is
 * only how they are shown and moved.
 *
 * The readout says the change, signed and coloured by its direction, and the
 * BPM the track plays at where the analysis measured one. In the wide bar the
 * panel opens above it, over the page; in the phone's drawer it opens in the
 * drawer, under it, where there is room. The mini bar has no room for either,
 * and says the change in its second line instead (PlayerBar.jsx).
 *
 * Escape closes the panel before anything else of the player's: the bar asks
 * `open` first (PlayerBar.jsx, the keyboard), and the panel takes an Escape
 * pressed in its fader, which the bar leaves to whatever has focus.
 */

export const PANEL_ID = 'player-tempo-panel';

export const TempoControl = ({ bpm, changes, onOpen, open, player, shape }) => {
  const { masterTempo, pct, range } = player.tempo;
  const way = direction(pct);
  const change = signed(pct);
  const playsAt = bpmAt(bpm, pct);
  const span = SPAN[range];
  const wrapper = useRef(null);
  const button = useRef(null);
  const panel = useRef(null);

  // closed, focus goes back to the readout if it was in the panel, so a
  // keyboard is not left on nothing
  const close = () => {
    const inside = wrapper.current?.contains(document.activeElement);
    onOpen(false);

    if (inside) {
      button.current?.focus();
    }
  };

  // a press anywhere else closes it, as a menu does: in the wide bar only,
  // where it lies over the page. in the drawer it is part of the drawer
  const latestClose = useRef(close);
  latestClose.current = close;

  useEffect(() => {
    if (!open || shape !== 'wide') {
      return undefined;
    }

    const away = (event) => {
      if (!wrapper.current?.contains(event.target)) {
        latestClose.current();
      }
    };

    document.addEventListener('pointerdown', away);

    return () => document.removeEventListener('pointerdown', away);
  }, [open, shape]);

  // in the drawer it opens under the transport, which on a phone is below the
  // screen's edge: brought up into view, rather than opening out of sight
  useEffect(() => {
    if (open && shape === 'full') {
      panel.current?.scrollIntoView?.({ block: 'nearest' });
    }
  }, [open, shape]);

  // the lit part of the slot runs from the centre to the cap, in the change's
  // colour: a glance says which way, and how far
  const at = ((pct + span) / (2 * span)) * 100;
  const fill = {
    '--player-tempo-hi': `${Math.max(50, at)}%`,
    '--player-tempo-lo': `${Math.min(50, at)}%`,
  };

  const line = describeRate(bpm, pct);

  return (
    <div
      className={`player-tempo player-tempo-${shape}`}
      ref={wrapper}
    >
      <button
        aria-controls={PANEL_ID}
        aria-expanded={open}
        aria-label={`Tempo ${change}${playsAt ? `, ${playsAt}` : ''}`}
        className={`player-tempo-button player-tempo-${way}`}
        onClick={() => (open ? close() : onOpen(true))}
        ref={button}
        title="Tempo"
        type="button"
      >
        <span className="player-tempo-change">{change}</span>
        {playsAt && <span className="player-tempo-bpm">{playsAt}</span>}
      </button>
      {open && (
        // its keys are its own: Escape in the fader closes it, and nothing
        // pressed in it is the player's to act on as well
        // eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions
        <div
          aria-label="Tempo"
          className="player-tempo-panel"
          id={PANEL_ID}
          onKeyDown={(event) => {
            if (event.key === 'Escape') {
              event.preventDefault();
              close();
            }
          }}
          ref={panel}
          role="group"
        >
          <button
            aria-label="Close tempo"
            className="player-icon-button player-tempo-close"
            onClick={close}
            title="Close"
            type="button"
          >
            <CloseIcon />
          </button>
          <div className="player-tempo-readout">
            <span className={`player-tempo-change player-tempo-${way}`}>
              {change}
            </span>
            {line && (
              <span
                className="player-tempo-bpms"
                title={
                  changes
                    ? 'The tempo at the start: this track’s tempo changes'
                    : 'The measured tempo, and the tempo it plays at'
                }
              >
                {line}
                {changes && ' at the start'}
              </span>
            )}
          </div>
          <input
            aria-label="Tempo fader"
            aria-valuetext={change}
            className={`player-tempo-fader player-tempo-${way}`}
            max={span}
            min={-span}
            onChange={(event) => player.setTempo(Number(event.target.value))}
            step={STEP[range]}
            style={fill}
            type="range"
            value={pct}
          />
          <div
            aria-hidden="true"
            className="player-tempo-scale"
          >
            <span>−{span}%</span>
            <span>0</span>
            <span>+{span}%</span>
          </div>
          <div className="player-tempo-buttons">
            <div
              aria-label="Tempo range"
              className="player-tempo-ranges"
              role="radiogroup"
            >
              {RANGES.map((value) => (
                <button
                  aria-checked={range === value}
                  key={value}
                  onClick={() => player.setTempoRange(value)}
                  role="radio"
                  type="button"
                >
                  {rangeLabel(value)}
                </button>
              ))}
            </div>
            <button
              aria-pressed={masterTempo}
              onClick={() => player.setMasterTempo(!masterTempo)}
              title="Master Tempo: keep the key when the tempo changes. Off, the pitch follows the tempo, as on a turntable"
              type="button"
            >
              Master Tempo
            </button>
            <button
              disabled={way === 'zero'}
              onClick={() => player.setTempo(0)}
              title="Back to the track as recorded"
              type="button"
            >
              Reset
            </button>
          </div>
        </div>
      )}
    </div>
  );
};

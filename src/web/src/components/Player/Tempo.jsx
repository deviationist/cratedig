import { tagBpmText } from '../../lib/player/tempo';
import {
  bpmAt,
  clampPct,
  deckBpm,
  direction,
  parseBpm,
  rangeLabel,
  RANGES,
  signed,
  SPAN,
  STEP,
} from '../../lib/player/tempoControl';
import { CloseIcon } from './Icons';
import React, { useCallback, useEffect, useRef, useState } from 'react';

// how long − or + is held before it repeats, and how often it then steps
const HOLD_DELAY_MS = 400;
const REPEAT_MS = 80;

/**
 * Press and hold for − and +, as a CDJ's tempo buttons do: a press steps once
 * at once, and held past a moment it steps on until the pointer lets go or
 * leaves the button, or the button is disabled at the range's end. A click
 * with no pointer press behind it (a key, which repeats by itself when held, or
 * a script) steps once; the click that ends a press is not a second step.
 * @param {Function} onStep - Moves the tempo one step; read anew on each step.
 * @param {boolean} disabled - Whether the button is disabled.
 * @returns {object} Handlers for the button.
 */
const useHoldRepeat = (onStep, disabled) => {
  const step = useRef(onStep);
  step.current = onStep;
  const timers = useRef({});

  const stop = useCallback(() => {
    clearTimeout(timers.current.delay);
    clearInterval(timers.current.repeat);
    timers.current = {};
  }, []);

  useEffect(() => stop, [stop]);
  useEffect(() => {
    if (disabled) {
      stop();
    }
  }, [disabled, stop]);

  return {
    onBlur: stop,
    // a long press on a phone is a hold here, not a menu
    onContextMenu: (event) => event.preventDefault(),
    onClick: (event) => {
      if (event.detail === 0) {
        step.current();
      }
    },
    onPointerCancel: stop,
    onPointerDown: (event) => {
      if (event.button !== 0) {
        return;
      }

      stop();
      step.current();
      timers.current.delay = setTimeout(() => {
        timers.current.repeat = setInterval(() => step.current(), REPEAT_MS);
      }, HOLD_DELAY_MS);
    },
    onPointerLeave: stop,
    onPointerUp: stop,
  };
};

/*
 * The tempo control on the player bar, laid out as a Pioneer deck's: a readout
 * that is also the button, and the panel it opens. The rules are in
 * lib/player/tempoControl.js; this is only how they are shown and moved.
 *
 * The readout reads like a CDJ's display: the BPM the track plays at, large, to
 * one decimal ('--.-' where none was measured), with the change small and
 * raised beside it -- green faster, red slower, dim at 0 -- and the range and
 * an MT lamp underneath.
 *
 * The panel, on its centre line, top to bottom: the BPM it plays at, largest,
 * as a field to type one into; the change and the measured BPM it is from,
 * smaller; the fader between − and +, and its scale; the range as four
 * segments; MT, Match and Reset as three equal buttons. The words are in
 * tooltips, and one line of text appears only when something did not happen.
 *
 * In the wide bar the panel opens above the readout, over the page; in the
 * phone's drawer it opens in the drawer, under it, where there is room. The
 * mini bar has no room for either, and says the change in its second line
 * instead (PlayerBar.jsx).
 *
 * Escape closes the innermost thing first: an edit in the BPM field, then the
 * panel, then the player. The bar asks `open` first (PlayerBar.jsx, the
 * keyboard), and the panel takes an Escape pressed inside it, which the bar
 * leaves to whatever has focus.
 *
 * Nothing here plays, pauses or loads anything: every control sets a tempo,
 * and the tempo is only ever a rate (PlayerContext.jsx). A press on the fader
 * is the fader's, not the bar's.
 */

export const PANEL_ID = 'player-tempo-panel';

// the BPM the change is from: the measured one, or the file's own tag, which
// says so, since a tag is only what someone typed in
const FromBpm = ({ bpm, changes, from }) => {
  if (!bpm) {
    return null;
  }

  const tag = from === 'tag';
  const title = tag
    ? 'The file’s own BPM tag: no tempo was measured'
    : changes
      ? 'The measured tempo at the start: this track’s tempo changes'
      : 'The measured tempo';

  return (
    <span
      className="player-tempo-from"
      title={title}
    >
      {tag
        ? `from ${tagBpmText(bpm)}, the file’s tag`
        : `from ${bpm.toFixed(2)}`}
    </span>
  );
};

export const TempoControl = ({ changes, onOpen, open, player, shape }) => {
  const {
    bpm,
    bpmFrom,
    fader,
    masterTempo,
    match,
    matchBpm,
    measuring,
    pct,
    range,
  } = player.tempo;
  const matching = match !== null;
  const way = direction(pct);
  const change = signed(pct, range);
  const playsAt = bpmAt(bpm, pct);
  const span = SPAN[range];
  const step = STEP[range];
  const shown = matching ? pct : fader;
  const wrapper = useRef(null);
  const button = useRef(null);
  const panel = useRef(null);
  // what the last typed BPM could not do, until the next one
  const [note, setNote] = useState('');

  // − and +, pressed or held. Each step goes on from the one before it, not
  // from the fader as last drawn, so steps held faster than the panel redraws
  // still add up
  const aim = useRef(fader);
  aim.current = fader;
  const nudge = (delta) => {
    aim.current = clampPct(aim.current + delta, range);
    player.setTempo(aim.current);
  };

  const slowerOff = matching || fader <= -span;
  const fasterOff = matching || fader >= span;
  const slower = useHoldRepeat(() => nudge(-step), slowerOff);
  const faster = useHoldRepeat(() => nudge(step), fasterOff);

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
  const at =
    ((Math.min(span, Math.max(-span, shown)) + span) / (2 * span)) * 100;
  const fill = {
    '--player-tempo-hi': `${Math.max(50, at)}%`,
    '--player-tempo-lo': `${Math.min(50, at)}%`,
  };

  // the one BPM field: the BPM every track is matched to while Match is on,
  // otherwise this track's
  const commit = (value) => {
    const done = player.setTempoBpm(value);
    setNote(
      done === 'edge'
        ? `${value.toFixed(2)} is beyond ${rangeLabel(range)}: set to the edge`
        : '',
    );
  };

  const why = player.tempo.why
    ? `Plays as recorded: ${player.tempo.why}`
    : note;

  const fieldTitle = matching
    ? 'Every track plays at this BPM, from its own'
    : bpm
      ? 'The tempo it plays at: type one to set it'
      : measuring
        ? 'The BPM is being measured'
        : 'This track has no measured BPM';

  return (
    <div
      className={`player-tempo player-tempo-${shape}`}
      ref={wrapper}
    >
      <button
        aria-controls={PANEL_ID}
        aria-expanded={open}
        aria-label={`Tempo ${change}${playsAt === null ? '' : `, ${deckBpm(playsAt)} BPM`}`}
        className={`player-tempo-button player-tempo-${way}`}
        onClick={() => (open ? close() : onOpen(true))}
        ref={button}
        title="Tempo"
        type="button"
      >
        {/* the grid on a span inside the button, not on the button: WebKit
            lays a grid set on a <button> out too narrow, and the BPM ran
            into the change beside it */}
        <span className="player-tempo-face">
          <span className="player-tempo-bpm">
            {playsAt === null ? '--.-' : deckBpm(playsAt)}
          </span>
          <sup className="player-tempo-change">{change}</sup>
          <span className="player-tempo-label">BPM</span>
          <span className="player-tempo-label player-tempo-range-label">
            {rangeLabel(range)}
            {masterTempo && (
              <span
                className="player-tempo-mt"
                title="Master Tempo: the key is kept"
              >
                {' MT'}
              </span>
            )}
          </span>
        </span>
      </button>
      {open && (
        // its keys are its own: Escape in it closes it, once nothing inside
        // has taken the press, and nothing pressed in it is the player's to
        // act on as well
        // eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions
        <div
          aria-label="Tempo"
          className="player-tempo-panel"
          id={PANEL_ID}
          onKeyDown={(event) => {
            if (event.key === 'Escape' && !event.isDefaultPrevented()) {
              event.preventDefault();
              close();
            }
          }}
          ref={panel}
          role="group"
        >
          {/* the way out, top right, for a finger: a phone has no Escape. first,
              so the tab order meets it where the eye does; out of the flow, so
              the BPM keeps the panel's centre line */}
          <button
            aria-label="Close tempo"
            className="player-icon-button player-tempo-close"
            onClick={close}
            title="Close"
            type="button"
          >
            <CloseIcon />
          </button>
          <div className="player-tempo-head">
            <BpmField
              disabled={!matching && !bpm}
              label={
                matching
                  ? 'Tempo every track is matched to, in BPM'
                  : 'Tempo in BPM'
              }
              onCommit={commit}
              title={fieldTitle}
              value={matching ? matchBpm : playsAt}
            />
            <span className="player-tempo-unit">BPM</span>
          </div>
          {/* the change, and -- smaller -- the BPM it is from: the measured
              one, else the file's own tag, which says so */}
          <div className="player-tempo-sub">
            <span className={`player-tempo-change player-tempo-${way}`}>
              {change}
            </span>
            <FromBpm
              bpm={bpm}
              changes={changes}
              from={bpmFrom}
            />
          </div>
          <div className="player-tempo-row">
            <button
              aria-label="Slower"
              className="player-tempo-nudge"
              disabled={slowerOff}
              title="Slower: hold to keep going"
              type="button"
              {...slower}
            >
              −
            </button>
            {/* driven by Match while Match is on: it shows what Match chose,
                and moving it would be a second author of one number */}
            <input
              aria-label="Tempo fader"
              aria-valuetext={change}
              className={`player-tempo-fader player-tempo-${way}`}
              disabled={matching}
              max={span}
              min={-span}
              onChange={(event) => player.setTempo(Number(event.target.value))}
              step={step}
              style={fill}
              type="range"
              value={shown}
            />
            <button
              aria-label="Faster"
              className="player-tempo-nudge"
              disabled={fasterOff}
              title="Faster: hold to keep going"
              type="button"
              {...faster}
            >
              +
            </button>
          </div>
          <div
            aria-hidden="true"
            className="player-tempo-scale"
          >
            <span>−{span}</span>
            <span>0</span>
            <span>+{span}</span>
          </div>
          {/* the range button, as a CDJ has one: four positions, one lit */}
          <div
            aria-label="Tempo range"
            className="player-tempo-ranges"
            role="radiogroup"
            title="Tempo range"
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
          <div className="player-tempo-buttons">
            <button
              aria-label="Master Tempo"
              aria-pressed={masterTempo}
              onClick={() => player.setMasterTempo(!masterTempo)}
              title="Master Tempo: keep the key when the tempo changes. Off, the pitch follows the tempo, as on a turntable"
              type="button"
            >
              MT
            </button>
            <button
              aria-label="Match"
              aria-pressed={matching}
              onClick={() => player.setTempoMatch(!matching)}
              title="Match: play every track at the BPM above, worked out from its own"
              type="button"
            >
              Match
            </button>
            <button
              disabled={!matching && fader === 0}
              onClick={() => {
                player.resetTempo();
                setNote('');
              }}
              title="Back to the track as recorded"
              type="button"
            >
              Reset
            </button>
          </div>
          {why && (
            <p
              className="player-tempo-why"
              role="status"
            >
              {why}
            </p>
          )}
        </div>
      )}
    </div>
  );
};

/*
 * The BPM, as a field to type one into.
 *
 * Shows the tempo while nobody is typing, and what is typed while someone is:
 * applied on Enter or on leaving the field, never per keystroke, so the "1" and
 * "12" on the way to "124" are never played, and only when something was typed.
 * Whole or one or two decimals, `.` or `,`; anything else is marked and not
 * applied. Escape puts the tempo back. Text rather than a number field: that
 * drops a comma, and a phone's decimal keypad (`inputMode`) is what is wanted
 * anyway.
 */
const BpmField = ({ disabled, label, onCommit, title, value }) => {
  const [text, setText] = useState(null);
  // what the field holds while it is edited, and what it held when the edit
  // began, read by the handlers without waiting for a render: Escape then blur
  // in one tick must see the cancel, not the text it cancelled
  const editing = useRef(null);
  const edit = (next) => {
    editing.current = next;
    setText(next?.text ?? null);
  };

  const shown = text ?? (value == null ? '' : value.toFixed(2));
  const invalid =
    text !== null && text.trim() !== '' && parseBpm(text) === null;

  const commit = () => {
    const was = editing.current;
    edit(null);

    if (!was || was.text === was.from) {
      return;
    }

    const typed = parseBpm(was.text);

    if (typed !== null) {
      onCommit(typed);
    }
  };

  return (
    <input
      aria-invalid={invalid || undefined}
      aria-label={label}
      className="player-tempo-field"
      disabled={disabled}
      inputMode="decimal"
      onBlur={commit}
      onChange={(event) =>
        edit({ from: editing.current?.from ?? shown, text: event.target.value })
      }
      onFocus={(event) => {
        edit({ from: shown, text: shown });
        event.currentTarget.select();
      }}
      onKeyDown={(event) => {
        if (event.key === 'Enter') {
          event.preventDefault();
          commit();
        }

        // cancelling an edit is this field's Escape: the panel leaves a
        // handled press alone, and the next Escape closes it
        if (event.key === 'Escape' && editing.current !== null) {
          event.preventDefault();
          edit(null);
        }
      }}
      placeholder="—"
      title={title}
      type="text"
      value={shown}
    />
  );
};

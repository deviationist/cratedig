import { useEffect, useRef } from 'react';

/*
 * A press outside an open panel closes it, and does nothing else.
 *
 * The tempo panel in the wide bar lies over the page, and a press anywhere else
 * closes it, as a menu does. That press used to go on to whatever was under
 * it: a row of the table, whose click opened its details or played it, so
 * putting the panel away also did something nobody asked for. The press that
 * closes is now only that: its click is stopped in the capture phase, before
 * React's root or the element under it hears it.
 *
 * Armed per press. A primary press that starts outside `inside` while
 * `active()` says the panel is open closes it (`dismiss`) and arms the stop;
 * the next click is swallowed and disarms it. `inside` holds the button that
 * opens the panel as well, which closes it by its own click and must keep
 * working. A press that ends in no click must not leave it armed for a later
 * one (a key's Enter, say), so it is disarmed by a cancelled pointer (a scroll
 * on a phone), by the next press, and SETTLE_MS after the release: the click
 * follows the release at once.
 *
 * Listening for the life of the control, not only while the panel is open:
 * the panel is gone by the time the click comes.
 */

// how long after a release its click may still arrive, in ms
export const SETTLE_MS = 500;

/**
 * @param {object} inside - A ref to what a press may land on without closing.
 * @param {Function} active - Whether the panel is open and closes this way.
 * @param {Function} dismiss - Closes it.
 */
export const useQuietDismiss = (inside, active, dismiss) => {
  // the latest of each, read by listeners added once
  const latest = useRef();
  latest.current = { active, dismiss };

  useEffect(() => {
    let armed = false;
    let timer;
    const disarm = () => {
      armed = false;
      clearTimeout(timer);
    };

    const down = (event) => {
      disarm();

      if (event.button !== 0 || !latest.current.active()) {
        return;
      }

      if (inside.current?.contains(event.target)) {
        return;
      }

      armed = true;
      latest.current.dismiss();
    };

    const up = () => {
      if (!armed) {
        return;
      }

      clearTimeout(timer);
      timer = setTimeout(disarm, SETTLE_MS);
    };

    const click = (event) => {
      if (!armed) {
        return;
      }

      disarm();
      event.preventDefault();
      event.stopImmediatePropagation();
    };

    const options = { capture: true };
    document.addEventListener('pointerdown', down, options);
    document.addEventListener('pointerup', up, options);
    document.addEventListener('pointercancel', disarm, options);
    document.addEventListener('click', click, options);

    return () => {
      disarm();
      document.removeEventListener('pointerdown', down, options);
      document.removeEventListener('pointerup', up, options);
      document.removeEventListener('pointercancel', disarm, options);
      document.removeEventListener('click', click, options);
    };
  }, [inside]);
};

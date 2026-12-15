/*
 * The last phrase searched for, offered back in an emptied search box.
 *
 * A search empties the box, ready for the next one. When the next one is a
 * variation of the last -- another word, a typo fixed -- retyping it is the
 * chore, so the box shows the last phrase as its placeholder and Tab puts it
 * back. Off with the server's searches.recall_last_phrase.
 *
 * Kept for the browser tab (sessionStorage), so the Dashboard's box and the
 * Searches page offer the same phrase, and a reload does not lose it.
 */

const KEY = 'slskd-last-search-phrase';

// storage is read inside the try: even reaching window.sessionStorage throws
// where the browser forbids it
export const rememberPhrase = (phrase, storage = undefined) => {
  if (!phrase) return;

  try {
    (storage ?? window.sessionStorage).setItem(KEY, phrase);
  } catch {
    // storage refused (private mode, quota): the phrase is just not offered
  }
};

export const lastPhrase = (storage = undefined) => {
  try {
    return (storage ?? window.sessionStorage).getItem(KEY) ?? '';
  } catch {
    return '';
  }
};

/*
 * The phrase a key press puts back in the box, or undefined to let the key do
 * what it always does. Only a bare Tab in an empty box: Tab with something
 * typed, or with Shift, still moves focus, so the box is never a trap for the
 * keyboard.
 */
export const phraseForKey = ({
  altKey = false,
  ctrlKey = false,
  enabled,
  key,
  metaKey = false,
  phrase,
  shiftKey = false,
  value,
}) => {
  if (!enabled || !phrase || value) return undefined;
  if (key !== 'Tab' || shiftKey || altKey || ctrlKey || metaKey)
    return undefined;

  return phrase;
};

/*
 * The box's placeholder: the last phrase and how to get it back, where there
 * is a Tab key to press -- a phone's keyboard has none, so there it keeps the
 * plain prompt.
 */
export const placeholderFor = ({ enabled, fallback, hasTab, phrase }) =>
  enabled && hasTab && phrase ? `${phrase}  ·  Tab to reuse` : fallback;

// a device with a hovering pointer has a keyboard with a Tab key, near enough
export const deviceHasTab = () =>
  window.matchMedia?.('(hover: hover)')?.matches ?? true;

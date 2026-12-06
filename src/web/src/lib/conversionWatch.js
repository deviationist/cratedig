import { batchSummary, registeredFiles } from './conversion';

// a batch's files are asked about this often while any is waiting or running
const POLL_MS = 500;
const POLL_AGAIN_MS = 2_000;

/*
 * The batch of files that are not downloads being converted now
 * (docs/audio-conversion.md, "Files that are not downloads"), watched once for
 * the whole page: the Convert page and the progress dialog show it, and when
 * every file has ended, `onEnded` is told, whichever of them is open, or
 * neither. A batch sent while one is running joins it.
 */
let batch = null;
let timer = null;
let endedHandler = null;
const listeners = new Set();

const tell = () => {
  for (const listener of listeners) listener(batch);
};

const poll = async () => {
  timer = null;
  if (!batch || batch.ended) return;

  try {
    const all = await registeredFiles();
    const ids = new Set(batch.ids);
    const files = all.filter((file) => ids.has(file.id));
    const summary = batchSummary(files);
    // a file forgotten by the server (cleared, or expired) counts as ended
    const ended =
      summary.ended + (batch.ids.length - files.length) >= batch.ids.length;

    batch = { ...batch, ended, files };
    tell();

    if (ended) {
      endedHandler?.(batchSummary(files));
      return;
    }

    timer = setTimeout(poll, POLL_MS);
  } catch {
    timer = setTimeout(poll, POLL_AGAIN_MS);
  }
};

/**
 * Watches conversions just sent: a new batch, or more for the one running.
 * @param {string[]} ids - The files sent.
 */
export const watchBatch = (ids) => {
  if (!ids?.length) return;

  const running = batch && !batch.ended;

  batch = {
    ended: false,
    files: running ? batch.files : [],
    ids: running ? [...new Set([...batch.ids, ...ids])] : [...ids],
  };
  tell();

  if (timer) clearTimeout(timer);
  poll();
};

/**
 * The batch, as last read: its ids, its files and whether it has ended; or null.
 * @returns {object|null} The batch.
 */
export const currentBatch = () => batch;

/**
 * Hears of the batch each time it is read. Returns what stops it.
 * @param {Function} listener - Called with the batch.
 * @returns {Function} What stops listening.
 */
export const subscribe = (listener) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};

/**
 * What is done when a batch ends, with its summary: one handler, the last set.
 * Returns what takes it away.
 * @param {Function} handler - Called with the batch's summary.
 * @returns {Function} What takes it away.
 */
export const onEnded = (handler) => {
  endedHandler = handler;
  return () => {
    if (endedHandler === handler) endedHandler = null;
  };
};

/**
 * Forgets the batch, for a test.
 */
export const reset = () => {
  if (timer) clearTimeout(timer);
  timer = null;
  batch = null;
  listeners.clear();
  endedHandler = null;
};

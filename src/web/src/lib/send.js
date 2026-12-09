import api from './api';
import { isConvertible } from './conversion';

/**
 * Send: finished downloads sent on to named destinations (a folder another
 * program watches, say), each through its connector on the server
 * (`transfers.send`, docs/send.md). A send is queued and the server delivers
 * it; this asks, and watches where each one stands.
 *
 * Nothing here knows a connector. What a destination offers -- a name per
 * file, copy or move, replacing a file with the name -- comes from the server
 * with the destination, and the dialog shows only what applies.
 */

/**
 * The states a send goes through, as the server names them.
 */
export const STATES = Object.freeze({
  cancelled: 'cancelled',
  failed: 'failed',
  queued: 'queued',
  refused: 'refused',
  sending: 'sending',
  sent: 'sent',
  waiting: 'waiting',
});

const ENDED = new Set([
  STATES.cancelled,
  STATES.failed,
  STATES.refused,
  STATES.sent,
]);

/**
 * The code the server gives a send refused because a different file has its
 * name at the destination: the dialog offers another name, or replacing it.
 */
export const EXISTS = 'exists';

/**
 * The code the server gives a download already sent to a destination.
 */
export const ALREADY_SENT = 'sent';

/**
 * How often the dialog asks how its sends stand, while any has not ended.
 */
export const POLL_MS = 1_000;

/**
 * Whether Send is offered: on, with at least one destination configured
 * (in the YAML map, or on one line). Off, or with nowhere to send to, no
 * control is drawn. Options arrive over the hub, so this is false until they
 * do.
 * @param {object} [options] - The server's options.
 * @returns {boolean} Whether it is offered.
 */
export const isEnabled = (options) => {
  const settings = options?.transfers?.send;

  return (
    settings?.enabled === true &&
    (Object.keys(settings.destinations ?? {}).length > 0 ||
      String(settings.foldersLine ?? '').trim() !== '')
  );
};

/**
 * Whether a download can be sent: finished, its file there, and audio, as the
 * server decides again for itself.
 * @param {object} file - The row.
 * @returns {boolean} Whether it can.
 */
export const isSendable = (file) => isConvertible(file);

/**
 * Whether a send has ended.
 * @param {string} state - The send's state.
 * @returns {boolean} Whether it has.
 */
export const isEnded = (state) => ENDED.has(state);

/**
 * A file name's extension, with its dot, lower case; '' for none.
 * @param {string} name - The name.
 * @returns {string} The extension.
 */
export const extensionOf = (name) => {
  const dot = String(name ?? '').lastIndexOf('.');
  return dot > 0 ? String(name).slice(dot).toLowerCase() : '';
};

/**
 * A file name without its extension.
 * @param {string} name - The name.
 * @returns {string} The stem.
 */
export const stemOf = (name) => {
  const text = String(name ?? '');
  const dot = text.lastIndexOf('.');
  return dot > 0 ? text.slice(0, dot) : text;
};

const FORBIDDEN = /[/\\:*?"<>|]/u;

/**
 * What is wrong with a name a file is to have at a destination, or null: the
 * server's own rule (SendNames), checked here so the dialog can say so before
 * anything is sent.
 * @param {string} stem - The name without its extension.
 * @returns {string|null} The problem, or null.
 */
export const nameProblem = (stem) => {
  const text = String(stem ?? '');

  if (text.trim() === '') return 'The name is empty';
  if (text !== text.trim()) return 'The name starts or ends with a space';
  if (text.startsWith('.')) return 'The name starts with a dot';
  if (text.endsWith('.')) return 'The name ends with a dot';
  // eslint-disable-next-line no-control-regex
  if (FORBIDDEN.test(text) || /[\u0000-\u001F]/u.test(text)) {
    return 'The name holds one of / \\ : * ? " < > |';
  }

  if (text.length > 230) return 'The name is too long';
  return null;
};

/**
 * The file name a row has now: the one its download recorded, as the dialog
 * starts each name from.
 * @param {object} file - The row.
 * @returns {string} The name.
 */
export const fileNameOf = (file) => {
  const path = String(file?.localFilename || file?.filename || '');
  return path.split(/[/\\]/u).pop();
};

/**
 * What the chosen destinations offer between them: a name per file where any
 * takes one, copy or move where any offers both, replacing where any does.
 * A choice a destination does not offer is left at its own default by the
 * server, which is never the riskier choice.
 * @param {object[]} picked - The chosen destinations.
 * @returns {object} names, modes, replace, defaultMode, removeRow.
 */
export const offersOf = (picked) => {
  const chosen = picked ?? [];
  const modes = new Set();

  for (const destination of chosen) {
    for (const mode of destination.capabilities?.modes ?? []) modes.add(mode);
  }

  const defaults = new Set(
    chosen.map((d) => d.capabilities?.modes?.[0]).filter(Boolean),
  );

  return {
    defaultMode: defaults.size === 1 ? [...defaults][0] : 'copy',
    modes: ['copy', 'move'].filter((mode) => modes.has(mode)),
    names: chosen.some((d) => d.capabilities?.names === true),
    removeRow: chosen.length > 0 && chosen.every((d) => d.removeRow === true),
    replace: chosen.some((d) => d.capabilities?.replace === true),
  };
};

/**
 * The rows that were sent to a destination before, by id, from the sends
 * each row carries.
 * @param {object[]} files - The rows.
 * @param {string[]} chosen - The destinations' names.
 * @returns {Set<string>} Their ids.
 */
export const sentBefore = (files, chosen) => {
  const names = new Set(chosen);

  return new Set(
    (files ?? [])
      .filter((file) =>
        (file.sends ?? []).some(
          (each) => names.has(each.destination) && each.state === STATES.sent,
        ),
      )
      .map((file) => file.id),
  );
};

const percentOf = (progress) =>
  typeof progress === 'number' ? ` (${Math.round(progress * 100)}%)` : '';

/**
 * How a row's Send control looks, from its sends: the latest that has not
 * ended wins, else the latest that has.
 * @param {object[]} [sends] - The row's sends, one per destination.
 * @returns {object} icon, color, loading and tip.
 */
export const describeRow = (sends) => {
  const all = sends ?? [];

  if (all.length === 0) {
    return { color: 'grey', icon: 'paper plane', loading: false, tip: 'Send' };
  }

  const running = all.find((each) => !isEnded(each.state));
  const latest =
    running ??
    [...all].sort((a, b) => String(b.at).localeCompare(String(a.at)))[0];
  const where = latest.destination;
  const words = latest.message ? `: ${latest.message}` : '';

  switch (latest.state) {
    case STATES.sending:
      return {
        color: 'blue',
        icon: 'spinner',
        loading: true,
        tip: `Sending to ${where}${percentOf(latest.progress)}`,
      };
    case STATES.queued:
    case STATES.waiting:
      return {
        color: 'grey',
        icon: 'hourglass half',
        loading: false,
        tip: `Waiting to send to ${where}${words}`,
      };
    case STATES.sent:
      return {
        color: 'green',
        icon: 'paper plane',
        loading: false,
        tip: `${latest.already ? 'Already in' : 'Sent to'} ${where}${
          latest.name ? ` as ${latest.name}` : ''
        }`,
      };
    case STATES.refused:
      return {
        color: 'orange',
        icon: 'ban',
        loading: false,
        tip: `Not sent to ${where}${words}`,
      };
    case STATES.failed:
      return {
        color: 'red',
        icon: 'paper plane',
        loading: false,
        tip: `Failed to send to ${where}${words}`,
      };
    default:
      return {
        color: 'grey',
        icon: 'paper plane',
        loading: false,
        tip: 'Send',
      };
  }
};

/**
 * One line for a send, for the dialog's list.
 * @param {object} each - The send's status.
 * @returns {string} The words.
 */
export const describeSend = (each) => {
  switch (each.state) {
    case STATES.queued:
      return each.attempts > 0
        ? `Will try again: ${each.message ?? ''}`.trim()
        : 'Queued';
    case STATES.waiting:
      return `Waiting: ${each.message ?? 'the destination is not ready'}`;
    case STATES.sending:
      return `Sending${percentOf(each.progress)}`;
    case STATES.sent:
      return each.already
        ? `Already there${each.name ? ` as ${each.name}` : ''}`
        : `Sent${each.name ? ` as ${each.name}` : ''}`;
    case STATES.refused:
      return `Not sent: ${each.message ?? ''}`.trim();
    case STATES.failed:
      return `Failed: ${each.message ?? ''}`.trim();
    case STATES.cancelled:
      return 'Cancelled';
    default:
      return each.state ?? '';
  }
};

/**
 * How many of some sends have ended, and how they ended.
 * @param {object[]} sends - The sends' statuses.
 * @returns {object} total, ended, sent, problems.
 */
export const summarise = (sends) => {
  const all = sends ?? [];

  return {
    ended: all.filter((each) => isEnded(each.state)).length,
    problems: all.filter(
      (each) => each.state === STATES.refused || each.state === STATES.failed,
    ).length,
    sent: all.filter((each) => each.state === STATES.sent).length,
    total: all.length,
  };
};

/**
 * The destinations configured, with what each offers and whether it is ready.
 * @returns {Promise<object[]>} The destinations.
 */
export const destinations = async () =>
  (await api.get('/send/destinations')).data;

/**
 * Queues downloads to be sent; answered at once, delivered on the server.
 * @param {object} request - The request.
 * @param {object[]} request.items - Each download: id, and the name it is to have.
 * @param {string[]} request.destinations - The destinations' names.
 * @param {string} [request.mode] - copy or move, where offered.
 * @param {boolean} [request.replace] - Whether a different file with a name may be replaced.
 * @param {boolean} [request.removeRow] - Whether each row is removed once sent.
 * @param {boolean} [request.again] - Whether downloads already sent are sent again.
 * @returns {Promise<object>} queued and refused.
 */
export const send = async ({
  again = false,
  destinations: names,
  items,
  mode,
  removeRow,
  replace = false,
}) =>
  (
    await api.post('/send', {
      again,
      destinations: names,
      items,
      mode,
      removeRow,
      replace,
    })
  ).data;

/**
 * A name for each download built from its file's own tags ("Artist - Title",
 * the mix in brackets where the file keeps it apart), with the tags behind
 * it, or why there is none. The server reads the tags and writes nothing.
 * @param {string[]} ids - The downloads.
 * @returns {Promise<object[]>} Each: id, name (extension included, or null), tags and reason.
 */
export const suggest = async (ids) =>
  (await api.post('/send/suggest', { ids })).data;

const TAG_WORDS = ['artist', 'title', 'mix'];

/**
 * What a suggestion was built from, or why there is none, in words for the
 * line under a name field.
 * @param {object} [suggestion] - The server's suggestion for a file.
 * @returns {string} The words; '' for no suggestion asked.
 */
export const describeSuggestion = (suggestion) => {
  if (!suggestion) return '';

  if (!suggestion.name) {
    return `No name from its tags: ${suggestion.reason ?? 'they say too little'}. The name stays as it is.`;
  }

  const parts = TAG_WORDS.filter((word) => suggestion.tags?.[word]).map(
    (word) => `${word} “${suggestion.tags[word]}”`,
  );

  return `From its tags: ${parts.join(', ')}`;
};

/**
 * The sends not ended, and those ended in the last hour.
 * @returns {Promise<object[]>} The sends.
 */
export const list = async () => (await api.get('/send')).data;

/**
 * Queues an ended send again: with another name, or to replace the file with
 * its name.
 * @param {number} id - The send.
 * @param {object} [changes] - name and replace.
 * @returns {Promise<object>} The send, queued.
 */
export const retry = async (id, changes = {}) =>
  (await api.post(`/send/${id}/retry`, changes)).data;

/**
 * Cancels a send that has not started.
 * @param {number} id - The send.
 * @returns {Promise<void>} Nothing.
 */
export const cancel = async (id) => {
  await api.delete(`/send/${id}`);
};

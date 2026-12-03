import { getFileName } from '../util';
import { isPlayable, trackOf } from './rows';

/*
 * Previous and next: the playable tracks either side of the one playing, in
 * the list it was played from, in the order that list shows them (its sort,
 * its filter). A list gives the player its rows (components/Player/PlayList);
 * what is not playable (running, failed, not audio) is passed over. The list
 * loops: after the last comes the first, and before the first the last.
 */

/**
 * The tracks either side of `id` in `rows`, round the ends; null where there
 * is none: the track is the list's only one, or not in it (any more).
 */
export const neighbours = (rows, id) => {
  const tracks = (rows ?? []).filter(isPlayable);
  const index = id ? tracks.findIndex((row) => row.id === id) : -1;

  if (index < 0 || tracks.length < 2) {
    return { next: null, previous: null };
  }

  return {
    next: trackOf(tracks[(index + 1) % tracks.length]),
    previous: trackOf(tracks[(index - 1 + tracks.length) % tracks.length]),
  };
};

/**
 * The order a folder's files are shown in, the cards' (TransferList): by file
 * name.
 */
export const byFileName = (a, b) =>
  getFileName(a.filename).localeCompare(getFileName(b.filename));

/**
 * The rows of the cards view, in the order shown: user by user as sorted, each
 * user's folders as they come, each folder's files by name. A folded card's
 * rows count too: folding hides them, it does not take them out of the list.
 */
export const cardRows = (users) =>
  (users ?? []).flatMap((user) =>
    (user.directories ?? []).flatMap((directory) =>
      [...(directory.files ?? [])].sort(byFileName),
    ),
  );

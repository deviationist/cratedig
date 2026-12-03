import React, {
  createContext,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';

/*
 * A list a track can be played from, for previous and next (lib/player/queue).
 *
 * A list wraps its rows in this, in the order it shows them; a row's play
 * button (Parts.jsx) hands the player the list it is in. What the player holds
 * reads the rows as they are now, so a list sorted or filtered since steps in
 * its new order, and as they were last shown once the list has gone (another
 * page), so previous and next go on working from anywhere.
 *
 * A track started elsewhere (a restored one, a compare dialog's row, an
 * injected script) has no list of its own and steps through the list shown
 * last.
 */

const PlayListContext = createContext(null);

// the lists on the page, most recently shown last; and the last one to go
const mounted = [];
let gone = null;

// what redraws when a list's rows change: the player's previous and next say
// what they would play, and a paused bar would go on saying it for the order
// the list had before it was sorted
const watchers = new Set();

/**
 * Redraws the component that calls it whenever a list's rows change; how many
 * times they have.
 */
export const useListChanges = () => {
  const [changes, setChanges] = useState(0);

  useEffect(() => {
    const watcher = () => setChanges((count) => count + 1);
    watchers.add(watcher);

    return () => {
      watchers.delete(watcher);
    };
  }, []);

  return changes;
};

/**
 * The list a row is in, as a function that reads its rows; null outside one.
 */
export const usePlayList = () => useContext(PlayListContext);

/**
 * The list shown most recently, for a track that has none of its own.
 */
export const shownList = () => mounted.at(-1) ?? gone;

export const PlayList = ({ children, rows }) => {
  const latest = useRef(rows);
  latest.current = rows;

  const list = useMemo(() => () => latest.current, []);

  useEffect(() => {
    for (const watcher of watchers) {
      watcher();
    }
  }, [rows]);

  useEffect(() => {
    mounted.push(list);

    return () => {
      mounted.splice(mounted.indexOf(list), 1);
      gone = list;
    };
  }, [list]);

  return (
    <PlayListContext.Provider value={list}>{children}</PlayListContext.Provider>
  );
};

// for the tests
export const resetPlayLists = () => {
  mounted.length = 0;
  gone = null;
};

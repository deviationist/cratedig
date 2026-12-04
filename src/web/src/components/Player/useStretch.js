import {
  elementBendsBadly,
  liveGraph,
  onLive,
} from '../../lib/player/audioGraph';
import { hasNativeAudio } from '../../lib/player/nativeAudio';
import { standsIn, StretchEngine } from '../../lib/player/stretch';
import { STRETCH_KEY } from '../../lib/player/stretchSetting';
import { useSetting } from './settings';
import { useEffect, useState } from 'react';

/*
 * Whether the Signalsmith stretcher (lib/player/stretch.js) stands in for the
 * player's element, and how it is doing: 'off', 'waiting' (for the page's
 * audio to start), 'loading', 'active' or 'failed'.
 *
 * One engine for the page, as there is one element. Made the first time it is
 * wanted, so with the setting off nothing of it is built or fetched.
 */

let engine = null;

// for a look from the browser's console while this is on trial
if (typeof window !== 'undefined') {
  window.cratedigStretch = () => engine;
}

const fetchAudio = async (src) => {
  const response = await fetch(src, { credentials: 'same-origin' });

  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }

  return response.arrayBuffer();
};

/**
 * `audio` is the player's element ref; `keepPitch` Master Tempo; `moved`
 * whether the tempo is off 0; `key` anything that should make it look again
 * (the track, a press of play).
 */
export const useStretch = (audio, { keepPitch, key, moved }) => {
  const on = useSetting(STRETCH_KEY);
  const [status, setStatus] = useState({ phase: 'off' });

  // the graph comes up a moment after the press that starts it (its context
  // resumes when it will, and the element is tapped then), so look again
  // when it does
  const [graphs, setGraphs] = useState(0);
  useEffect(() => onLive(() => setGraphs((count) => count + 1)), []);

  // the engine outlives the player; what it says goes nowhere once the
  // player is gone
  useEffect(
    () => () => {
      engine?.listen(() => {});
    },
    [],
  );

  // a browser's only: the Mac app plays every tempo itself, gaplessly, from the
  // file on disk (NativeAudio.swift), so there nothing of this is built
  const wanted =
    !hasNativeAudio() &&
    standsIn({ keepPitch, moved, on }, elementBendsBadly());

  useEffect(() => {
    const element = audio.current;

    if (!wanted || !element) {
      engine?.set({ keepPitch, on: false, src: element?.src ?? '' });
      setStatus({ phase: 'off' });
      return;
    }

    const graph = liveGraph(element);

    if (!graph) {
      // nothing pressed since the page loaded: iOS starts audio only inside a
      // press, and so the graph waits for one
      setStatus({ phase: 'waiting' });
      return;
    }

    engine ??= new StretchEngine({
      context: graph.context,
      element,
      fetchAudio,
      // on Apple's players the stretcher keeps time (lib/player/stretch.js)
      leads: elementBendsBadly(),
      // its own chunk, fetched the first time it is needed
      makeNode: async () => {
        const { default: SignalsmithStretch } = await import(
          'signalsmith-stretch'
        );

        return SignalsmithStretch(graph.context);
      },
      taps: graph.taps,
    });
    engine.listen(setStatus);
    engine.set({ keepPitch, on: true, src: element.src });
  }, [audio, graphs, keepPitch, key, wanted]);

  return status;
};

// for the tests: forget the engine
export const resetStretch = () => {
  engine?.dispose();
  engine = null;
};

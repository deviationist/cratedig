import http from '../../lib/api';
import {
  artUrl,
  audioUrl,
  failure,
  getTags,
  getTicket,
} from '../../lib/player/api';
import {
  previewCodec,
  primeAudio,
  setOutputLevel,
} from '../../lib/player/audioGraph';
import { playsOriginal } from '../../lib/player/formats';
import { isNativeAudio, nativeAudio } from '../../lib/player/nativeAudio';
import { neighbours } from '../../lib/player/queue';
import {
  AUTOPLAY_KEY,
  readFixed,
  readFixedBpm,
  readLast,
  readMasterTempo,
  readTempoRange,
  readVolume,
  settingOn,
  TEMPO_KEY,
  writeFixed,
  writeFixedBpm,
  writeLast,
  writeMasterTempo,
  writeTempoRange,
  writeVolume,
} from '../../lib/player/remember';
import { isPlayable, trackOf } from '../../lib/player/rows';
import {
  applyTempo,
  clampExact,
  clampPct,
  fixedPct,
  measuredBpm,
  rangeInUse,
  rateOf,
  stops,
} from '../../lib/player/tempoControl';
import { cachedAnalysis, useAnalysis } from './analysis';
import { shownList } from './PlayList';
import { useSetting } from './settings';
import { useStretch } from './useStretch';
import React, {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';

/*
 * One player for the whole app, and the one <audio> it plays through: in the
 * Mac app, the app's own player in the shape of one (lib/player/nativeAudio).
 *
 * Keyed by transfer id rather than by a path.
 *
 * The element belongs here rather than to the bar because more than one thing
 * commands it and needs to know what it is doing -- the bar's own button, the
 * ▶ on every row, the badge's findings -- and because the bar unmounts when the
 * player closes while this does not.
 *
 * The source is set by hand, inside the press, never by a render. iOS starts
 * sound only during the tap that asked for it; React 16 renders a click's state
 * change synchronously but runs effects after paint, which is outside the tap,
 * so a play() in an effect is refused there. That is also why the stream ticket
 * is held before anything is pressed (see StreamTickets.cs): the address has to
 * be known without a round trip.
 */

const PlayerContext = createContext(null);

// may be null: the player is off, or this is a relay agent
export const usePlayer = () => useContext(PlayerContext);

// asked once: a browser does not change vendor mid-page
const CODEC = previewCodec();

// a ticket idles out after an hour (StreamTickets.Idle); renewing at half that
// means the one in hand is always good for the next track
const TICKET_EVERY_MS = 30 * 60 * 1_000;

// how often the position is remembered while playing. paused, it is the exact
// second: that is when someone closes the tab
const POS_EVERY = 5;

const LOAD_FAILED = 'could not load the audio — press play to retry';

// a promise whose rejection means something, awaited without .then. the call
// that makes it -- play() -- has already happened, synchronously, in the press
const attempt = async (promise, onRejected) => {
  try {
    await promise;
  } catch (error) {
    onRejected(error);
  }
};

// a track's measured BPM in its analysis answer (./analysis.js): a number, null
// for none, undefined while it is still to come
const bpmOf = (answer) => {
  if (!answer || answer.state === 'pending' || answer.state === 'unavailable') {
    return undefined;
  }

  return answer.state === 'ready' ? measuredBpm(answer.analysis) : null;
};

// a track's BPM for the tempo control, and where it is from: the measured one,
// else the file's own tag. Undefined while a measurement is still to come, so
// Fixed does not move the track a second time when it arrives; the tag at once
// where nothing will be measured (analysis off, or not available)
const bpmSourced = (track, analysisOn) => {
  const tag = track?.bpmTag ?? null;
  const fromTag = { bpm: tag, from: tag ? 'tag' : null };
  const answer = analysisOn ? cachedAnalysis(track.id) : null;

  if (!analysisOn || answer?.state === 'unavailable') {
    return fromTag;
  }

  const measured = bpmOf(answer);

  if (measured === undefined) {
    return { bpm: undefined, from: null };
  }

  return measured ? { bpm: measured, from: 'measured' } : fromTag;
};

const bpmFor = (track, analysisOn) => bpmSourced(track, analysisOn).bpm;

// the rate and Master Tempo the element is given for a track: the setting
// off, every track plays at its own speed and in its own key. Fixed plays it
// at the one BPM, from its own where that is already known (an analysis asked
// about before); the fader, only on the track it was set on
const pctFor = ({ analysisOn, fixed, on, tempo }, { bpmTag, id }) => {
  if (!on) {
    return 0;
  }

  return fixed !== null
    ? fixedPct(fixed, bpmFor({ bpmTag, id }, analysisOn)).pct
    : tempo.id === id
      ? tempo.pct
      : 0;
};

const tempoFor = (now, track) =>
  now.on ? [rateOf(pctFor(now, track)), now.masterTempo] : [1, true];

const emit = (type, current) =>
  document.dispatchEvent(
    new CustomEvent('slskd:player', { detail: { current, type } }),
  );

export const PlayerProvider = ({ children, enabled = true, originals }) => {
  // the app's player where the Mac app offers one; else the <audio> below
  const native = nativeAudio();
  const audio = useRef(native);

  // the formats the server sends as they are (player.originals); held in a ref
  // so a track already loading is not reloaded when the options arrive
  const offered = useRef(originals);
  offered.current = originals;

  const ticket = useRef(null);
  const [hasTicket, setHasTicket] = useState(false);
  const [available, setAvailable] = useState(enabled);
  const [analysisOn, setAnalysisOn] = useState(false);

  // restored paused, never autoplayed: a page that starts making noise on its
  // own is what browsers spent a decade stamping out
  const restored = useRef(readLast());
  const [current, setCurrent] = useState(() =>
    restored.current
      ? {
          artist: null,
          file: restored.current.file,
          format: restored.current.format,
          id: restored.current.id,
          title: restored.current.title,
          username: restored.current.username,
        }
      : null,
  );
  const resumeAt = useRef(restored.current?.at ?? 0);
  const [playing, setPlaying] = useState(false);
  const [loading, setLoading] = useState(false);
  const [at, setAt] = useState(restored.current?.at ?? 0);
  const [ended, setEnded] = useState(false);
  const [failed, setFailed] = useState('');
  const pressed = useRef(false);

  // whether the element is playing a file as it is, and the tracks whose file
  // the browser said it plays and then would not: those are transcoded
  const original = useRef(false);
  const refused = useRef(new Set());
  const currentRef = useRef(current);
  currentRef.current = current;

  // --- the tempo -------------------------------------------------------------

  // the fader and the track it was set on (lib/player/tempoControl.js): any
  // other track plays at 0. a reload brings back the restored track's, inside
  // the range the fader has now -- exactly, as a typed BPM set it
  const [tempoRange, setTempoRange] = useState(readTempoRange);
  const [tempo, setTempo] = useState(() => ({
    id: restored.current?.id ?? null,
    pct: clampExact(restored.current?.tempo ?? 0, tempoRange),
  }));
  const [masterTempo, setMasterTempo] = useState(readMasterTempo);
  const [fixedOn, setFixedOn] = useState(readFixed);
  // Fixed's tempo, on or off (it can be set before Fixed is turned on); null
  // when none is set
  const [fixedBpm, setFixedBpm] = useState(readFixedBpm);
  const tempoOn = useSetting(TEMPO_KEY);

  // the track's measured BPM, for Fixed and the readout. read from the shared
  // answers rather than the hook's own state, which still holds the last
  // track's answer for the render that brings a new one: Fixed would put the
  // last track's tempo on the new one for that render
  useAnalysis(current?.id, { enabled: analysisOn && tempoOn, wait: true });
  const { bpm, from: bpmFrom } = current
    ? bpmSourced(current, analysisOn)
    : { bpm: null, from: null };

  // the tempo every track plays at, or null with Fixed off. on with no tempo
  // is off: a browser that turned Match on while 124 stood in for a tempo
  // nobody typed
  const fixed = fixedOn && fixedBpm !== null ? fixedBpm : null;
  const fader = tempoOn && tempo.id === current?.id ? tempo.pct : 0;
  const fixedHere = tempoOn && fixed !== null ? fixedPct(fixed, bpm) : null;
  const tempoPct = fixedHere ? fixedHere.pct : fader;
  const why = fixedHere?.why ?? null;
  // the narrowest range Fixed needs for this track, and the range in use: the
  // chosen one, widened while Fixed needs more. the chosen one is not written
  const needs = fixedHere?.range ?? null;
  const rangeShown = rangeInUse(tempoRange, needs);

  // the latest of it, for a press to read without waiting for a render
  const tempoNow = useRef();
  tempoNow.current = {
    analysisOn,
    bpm,
    fixed,
    fixedBpm,
    masterTempo,
    on: tempoOn,
    range: tempoRange,
    tempo,
  };

  // --- the ticket ------------------------------------------------------------

  const renew = useCallback(async () => {
    try {
      const issued = await getTicket();
      ticket.current = issued.ticket;
      setAnalysisOn(issued.analysis === true);
      setHasTicket(true);
      setAvailable(true);

      return ticket.current;
    } catch (error) {
      // the player is off on this server; nothing to draw
      if (error?.response?.status === 404) {
        setAvailable(false);
      }

      return null;
    }
  }, []);

  useEffect(() => {
    if (!enabled) {
      setAvailable(false);
      return undefined;
    }

    renew();
    const timer = setInterval(renew, TICKET_EVERY_MS);

    return () => clearInterval(timer);
  }, [enabled, renew]);

  // --- playing ---------------------------------------------------------------

  // what to say when play() rejects -- which is not always a failure. an
  // AbortError is the load() just before it, and the track goes on to play; a
  // refused autoplay is the ordinary end of a restore and says nothing
  const started = useCallback((error, unattended = false) => {
    if (error?.name === 'AbortError') {
      return;
    }

    setLoading(false);

    if (unattended && error?.name === 'NotAllowedError') {
      return;
    }

    if (audio.current?.error) {
      setFailed(LOAD_FAILED);
      return;
    }

    setFailed(
      error?.name === 'NotAllowedError'
        ? 'the browser blocked playback — press play'
        : 'the browser would not start it',
    );
  }, []);

  // the bottom of WIDE stops the track, as a CDJ's does: the player plays on,
  // held, with the element paused under it, and the fader moved up starts it
  // again. a pause, not a rate of 0, because every player (the browser's, the
  // Mac app's, Signalsmith) handles one, and a paused element reports no stall.
  // nothing else pauses for a tempo
  const held = useRef(false);

  // play the element, or, at a tempo that stops the track, hold it
  const go = useCallback(
    (element, track) => {
      if (stops(pctFor(tempoNow.current, track))) {
        held.current = true;
        setLoading(false);
        setPlaying(true);
        setEnded(false);
        emit('play', track);
        return;
      }

      setLoading(true);
      attempt(element.play(), started);
    },
    [started],
  );

  // a pause pressed while held: the element is paused already, so it says
  // nothing, and the player is told here
  const pauseHeld = useCallback(() => {
    held.current = false;
    setPlaying(false);
    emit('pause', currentRef.current);
  }, []);

  // point the element at a track, inside the press. `autoplay` false readies it
  // without fetching: preload is none, so nothing is pulled until it is played
  const load = useCallback(
    (track, { autoplay = true, from = 0 } = {}) => {
      const element = audio.current;

      if (!element || !ticket.current) {
        return false;
      }

      resumeAt.current = from;
      held.current = false;
      setAt(from);
      setFailed('');
      setEnded(false);
      original.current =
        !refused.current.has(track.id) &&
        playsOriginal(element, track.format, offered.current);
      // before the source, so a track never starts at the last one's tempo
      // while the effect that sets it waits for a render
      applyTempo(element, ...tempoFor(tempoNow.current, track));

      // the Mac app reads the download itself where it may, when it is the
      // file as it is that is asked for (lib/player/nativeAudio.js)
      if (isNativeAudio(element)) {
        element.file = original.current ? track.file ?? null : null;
      }

      element.src = audioUrl(track.id, ticket.current, CODEC, {
        original: original.current,
      });
      element.load();

      if (autoplay) {
        go(element, track);
      }

      return true;
    },
    [go],
  );

  // a restored track gets its source once there is a ticket for it
  useEffect(() => {
    if (
      hasTicket &&
      current &&
      audio.current &&
      !audio.current.getAttribute('src')
    ) {
      load(current, { autoplay: false, from: resumeAt.current });
    }
    // only when the ticket arrives; a press loads for itself
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [hasTicket]);

  const begin = useCallback(
    (track, from = 0) => {
      pressed.current = true;
      // inside the press, which is the only moment iOS allows it
      primeAudio(audio.current);

      // another track starts as recorded: the last one's tempo is a speed
      // nobody chose for this one
      if (tempoNow.current.tempo.id !== track.id) {
        tempoNow.current.tempo = { id: track.id, pct: 0 };
        setTempo(tempoNow.current.tempo);
      }

      setCurrent(track);

      if (!load(track, { from })) {
        // no ticket yet: fetch one and try. on iOS the tap may be lost by then,
        // and the player says press play
        (async () => {
          if (await renew()) {
            load(track, { from });
          }
        })();
      }
    },
    [load, renew],
  );

  const stop = useCallback(() => {
    // pause it, do not merely forget it: an element whose src is removed keeps
    // playing, so the bar would vanish with the music still going
    const element = audio.current;

    if (element) {
      element.pause();
      element.removeAttribute('src');
      element.load();
    }

    held.current = false;
    resumeAt.current = 0;
    // and played again, it is a new start, at 0
    tempoNow.current.tempo = { id: null, pct: 0 };
    setTempo(tempoNow.current.tempo);
    setCurrent(null);
    setPlaying(false);
    setLoading(false);
    setAt(0);
    setEnded(false);
    setFailed('');
    writeLast(null);
    emit('stop', null);
  }, []);

  const seek = useCallback((seconds) => {
    const element = audio.current;

    if (element && Number.isFinite(seconds) && seconds >= 0) {
      element.currentTime = seconds;
      setAt(seconds);

      if (!element.duration || seconds < element.duration) {
        setEnded(false);
      }
    }
  }, []);

  // the list the track was played from, for previous and next (PlayList.jsx):
  // null for one played from no list, which steps through the list shown last
  const queue = useRef(null);

  const toggle = useCallback(
    (track = currentRef.current, { list } = {}) => {
      if (!track) {
        return;
      }

      if (list || currentRef.current?.id !== track.id) {
        queue.current = list ?? null;
      }

      const element = audio.current;
      pressed.current = true;
      primeAudio(element);

      if (!currentRef.current || currentRef.current.id !== track.id) {
        begin(track);
        return;
      }

      if (!element) {
        return;
      }

      // a restored track whose source never arrived, or one that failed
      if (!element.getAttribute('src') || element.error) {
        load(track, {
          from: element.error ? element.currentTime : resumeAt.current,
        });
        return;
      }

      // from the top, explicitly: play() rewinds an ended element only while it
      // still counts as ended
      if (ended) {
        element.currentTime = 0;
        setAt(0);
      }

      if (held.current) {
        pauseHeld();
      } else if (element.paused) {
        go(element, track);
      } else {
        element.pause();
      }
    },
    [begin, ended, go, load, pauseHeld],
  );

  // play a track from a point: the same track seeks and plays on, another
  // one loads there
  const play = useCallback(
    (track, { at: from = 0 } = {}) => {
      const element = audio.current;

      if (
        currentRef.current?.id !== track.id ||
        !element?.getAttribute('src')
      ) {
        begin(track, from);
        return;
      }

      pressed.current = true;
      primeAudio(element);
      seek(from);

      if (element.paused && !held.current) {
        go(element, track);
      }
    },
    [begin, go, seek],
  );

  // --- previous and next ---------------------------------------------------

  // the tracks either side of this one in its list, as the list is now
  const around = useCallback(
    () =>
      neighbours(
        (queue.current ?? shownList())?.() ?? [],
        currentRef.current?.id,
      ),
    [],
  );

  const next = useCallback(() => {
    const { next: track } = around();

    if (track) {
      begin(track);
    }
  }, [around, begin]);

  const previous = useCallback(() => {
    const { previous: track } = around();

    if (track) {
      begin(track);
    }
  }, [around, begin]);

  // --- what the bar says about the track -----------------------------------

  const id = current?.id;

  useEffect(() => {
    if (!id) {
      return undefined;
    }

    const controller = new AbortController();

    (async () => {
      try {
        const tags = await getTags(id, { signal: controller.signal });
        setCurrent((was) =>
          was?.id === id
            ? {
                ...was,
                album: tags.album ?? null,
                artist: tags.artist ?? null,
                title: tags.title || was.title,
              }
            : was,
        );
      } catch {
        // the file name stands
      }
    })();

    return () => controller.abort();
  }, [id]);

  // remembered: the track, and where it is, at POS_EVERY while it plays and
  // to the second when it stops
  const whole = Math.floor(at);
  const position = playing ? Math.floor(whole / POS_EVERY) * POS_EVERY : whole;

  useEffect(() => {
    if (current) {
      writeLast({
        at: position,
        file: current.file ?? null,
        format: current.format,
        id: current.id,
        tempo: fader,
        title: current.title,
        username: current.username,
      });
    }
  }, [current, fader, position]);

  // an <audio> error says nothing about why. the tags route answers with the
  // reason the file cannot be read (gone, still arriving, refused); a good
  // answer there means it was the ticket, and a new one is tried once
  const recover = useCallback(async () => {
    const track = currentRef.current;
    const element = audio.current;

    if (!track || !element) {
      return;
    }

    setLoading(false);

    try {
      await getTags(track.id);
    } catch (error) {
      setFailed(failure(error));
      return;
    }

    const was = element.currentTime;

    if (await renew()) {
      load(track, { autoplay: pressed.current, from: was });
    } else {
      setFailed(LOAD_FAILED);
    }
  }, [load, renew]);

  // what the element's events do. listened to rather than given as props, so
  // the app's player, which is not an element, hears them the same; through a
  // ref, so the listeners are added once and always call the latest
  const handlers = useRef({});
  handlers.current = {
    ended: () => {
      setEnded(true);
      emit('ended', currentRef.current);

      // and on to the next, where the player's settings say so: read now, so a
      // switch flipped mid-track counts for this track's end
      if (!settingOn(AUTOPLAY_KEY)) {
        return;
      }

      next();
    },
    error: () => {
      const element = audio.current;

      if (!element?.getAttribute('src')) {
        return;
      }

      // the browser said it plays this format and then would not: the same
      // track again, transcoded, from where it was
      if (original.current && currentRef.current) {
        refused.current.add(currentRef.current.id);
        load(currentRef.current, {
          autoplay: pressed.current,
          from: element.currentTime,
        });
        return;
      }

      recover();
    },
    loadedmetadata: (event) => {
      // the one moment a seek sticks: setting currentTime before the
      // metadata is discarded, silently
      const want = resumeAt.current;
      resumeAt.current = 0;
      const element = event.currentTarget;

      if (
        want > 0 &&
        Number.isFinite(element.duration) &&
        want < element.duration - 1
      ) {
        element.currentTime = want;
        setAt(want);
      }
    },
    pause: () => {
      setLoading(false);

      // the tempo's stop: the player still plays
      if (held.current) {
        return;
      }

      setPlaying(false);
      emit('pause', currentRef.current);
    },
    play: () => {
      setPlaying(true);
      setEnded(false);
      setFailed('');
      emit('play', currentRef.current);
    },
    // `playing`, not `play`: play fires when playback is asked for, which is
    // when the wait begins rather than when it ends
    playing: () => {
      setLoading(false);
      setFailed('');
    },
    timeupdate: (event) => setAt(event.currentTarget.currentTime),
    waiting: () => setLoading(true),
  };

  useEffect(() => {
    const element = audio.current;

    if (!element) {
      return undefined;
    }

    const listeners = Object.keys(handlers.current).map((type) => {
      const listener = (event) => handlers.current[type](event);
      element.addEventListener(type, listener);
      return [type, listener];
    });

    return () => {
      for (const [type, listener] of listeners) {
        element.removeEventListener(type, listener);
      }
    };
  }, []);

  // the volume. full scale unless the control is switched on, so "no control"
  // can never mean "stuck at 30% from last week"
  const [volume, setVolume] = useState(readVolume);
  const [muted, setMuted] = useState(false);

  const changeVolume = useCallback((value) => {
    setVolume(value);
    writeVolume(value);

    // moving the slider is asking to hear something, so it lifts a mute
    if (value > 0) {
      setMuted(false);
    }
  }, []);

  const volumeOn = useSetting('slskd-player-volume-control');

  // through the graph's gain once the meter has tapped the element, since
  // WebKit ignores an element's own volume then (lib/player/audioGraph)
  useEffect(() => {
    setOutputLevel(audio.current, volumeOn ? (muted ? 0 : volume) : 1);
  }, [id, muted, volume, volumeOn]);

  // the tempo on the element, as the fader or Fixed, Master Tempo and the
  // setting say. keyed on the track as well: a new one is given its own at once.
  // a rate only, never a play, a pause or a source: nothing here can stop the
  // track (Tempo.test.jsx)
  useEffect(() => {
    applyTempo(audio.current, rateOf(tempoPct), tempoOn ? masterTempo : true);
  }, [id, masterTempo, tempoOn, tempoPct]);

  // except at the bottom of WIDE, which stops the track, as a CDJ's does (see
  // `held`); up from it, the track plays on from where it stopped
  useEffect(() => {
    const element = audio.current;

    if (!element?.getAttribute('src')) {
      return;
    }

    const stopped = tempoOn && stops(tempoPct);

    if (stopped && !held.current && !element.paused) {
      held.current = true;
      element.pause();
    } else if (!stopped && held.current) {
      held.current = false;
      setLoading(true);
      attempt(element.play(), started);
    }
  }, [id, started, tempoOn, tempoPct]);

  // and its sound through Signalsmith Stretch, where the player's settings
  // say so (an experiment: lib/player/stretch.js). the element stays the
  // player, silenced while the stretcher is heard
  useStretch(audio, {
    keepPitch: tempoOn ? masterTempo : true,
    key: `${id}|${playing}`,
    moved: tempoPct !== 0,
  });

  const changeTempo = useCallback(
    (pct) => {
      const track = currentRef.current;

      if (track) {
        setTempo({ id: track.id, pct: clampPct(pct, tempoRange) });
      }
    },
    [tempoRange],
  );

  const changeTempoRange = useCallback((range) => {
    setTempoRange(range);
    writeTempoRange(range);
    // narrowing the range brings the fader inside it now, rather than the
    // track playing past the end of the fader it is shown on
    setTempo((was) => ({ ...was, pct: clampPct(was.pct, range) }));
  }, []);

  const changeMasterTempo = useCallback((on) => {
    setMasterTempo(on);
    writeMasterTempo(on);
  }, []);

  // Fixed on only with a tempo set; otherwise refused, and it stays off
  const changeFixed = useCallback((on) => {
    const allowed = on && tempoNow.current.fixedBpm !== null;
    setFixedOn(allowed);
    writeFixed(allowed);
  }, []);

  // sets Fixed's tempo, and turns Fixed on when `on` says so: one call, as the
  // tempo just typed is not yet in tempoNow. any tempo from 0 (a standstill)
  const changeFixedBpm = useCallback((value, on = false) => {
    if (!Number.isFinite(value) || value < 0) {
      return;
    }

    tempoNow.current.fixedBpm = value;
    setFixedBpm(value);
    writeFixedBpm(value);

    if (on) {
      setFixedOn(true);
      writeFixed(true);
    }
  }, []);

  // no tempo, and Fixed off
  const clearFixed = useCallback(() => {
    tempoNow.current.fixedBpm = null;
    setFixedBpm(null);
    writeFixedBpm(null);
    setFixedOn(false);
    writeFixed(false);
  }, []);

  // a BPM typed into the panel's top field: this track's tempo, exactly rather
  // than on the fader's steps. says whether it was set, set at the range's edge
  // (out of its reach), or could not be (no BPM to work it out from). Fixed's
  // tempo has its own field (`setTempoFixedBpm`): this is not a second way to
  // set it
  const changeTempoBpm = useCallback((value) => {
    const now = tempoNow.current;
    const track = currentRef.current;

    if (!track || !now.bpm) {
      return 'none';
    }

    const want = (value / now.bpm - 1) * 100;
    const pct = clampExact(want, now.range);
    setTempo({ id: track.id, pct });

    return Math.abs(pct - want) > 1e-6 ? 'edge' : 'set';
  }, []);

  // back to the track as recorded: the fader to 0, and Fixed off (its tempo
  // kept, for the next time it is pressed)
  const resetTempo = useCallback(() => {
    const track = currentRef.current;

    if (track) {
      setTempo({ id: track.id, pct: 0 });
    }

    setFixedOn(false);
    writeFixed(false);
  }, []);

  const api = useMemo(
    () => ({
      analysisOn,
      around,
      art: current && hasTicket ? artUrl(current.id, ticket.current) : null,
      at,
      audio,
      available,
      current,
      ended,
      failed,
      loading,
      muted,
      next,
      play,
      playing,
      previous,
      resetTempo,
      seek,
      setMasterTempo: changeMasterTempo,
      setMuted,
      setTempo: changeTempo,
      clearTempoFixed: clearFixed,
      setTempoBpm: changeTempoBpm,
      setTempoFixed: changeFixed,
      setTempoFixedBpm: changeFixedBpm,
      // sets the chosen range
      setTempoRange: changeTempoRange,
      setVolume: changeVolume,
      stop,
      tempo: {
        // the track's BPM: the measured one, else the file's own tag; null for
        // none or not yet
        bpm: bpm ?? null,
        // where it is from: 'measured', 'tag', or null
        bpmFrom,
        // the fader's own position, kept while Fixed is on
        fader,
        // the BPM every track plays at, or null with Fixed off
        fixed,
        // Fixed's tempo, on or off; null when none is set
        fixedBpm,
        masterTempo,
        // the BPM is still being measured
        measuring: bpm === undefined,
        // the narrowest range Fixed needs for this track while it is on;
        // narrower ones are not offered. null with Fixed off, or unable to
        // move this track
        needs,
        on: tempoOn,
        // what the track plays at, in percent: the fader's, or Fixed's
        pct: tempoPct,
        // the range in use: the chosen one, widened while Fixed needs more
        range: rangeShown,
        // why Fixed plays this track as recorded, when it does
        why,
      },
      toggle,
      volume,
    }),
    [
      analysisOn,
      around,
      at,
      available,
      bpm,
      bpmFrom,
      changeFixed,
      changeFixedBpm,
      changeMasterTempo,
      changeTempo,
      changeTempoBpm,
      changeTempoRange,
      changeVolume,
      clearFixed,
      current,
      ended,
      fader,
      failed,
      fixed,
      fixedBpm,
      hasTicket,
      loading,
      masterTempo,
      muted,
      needs,
      next,
      play,
      playing,
      previous,
      rangeShown,
      resetTempo,
      seek,
      stop,
      tempoOn,
      tempoPct,
      toggle,
      volume,
      why,
    ],
  );

  // the hook the scripts injected into this page use, so an injected control
  // plays a file through here rather than through a player of its own. by
  // row, so a caller needs nothing but what the row already says
  const apiRef = useRef(api);
  apiRef.current = api;

  useEffect(() => {
    window.slskd = window.slskd ?? {};
    // by id, or by the peer and the remote name -- what Compare in
    // slskd-ingest.js knows a copy by -- looked up in this user's downloads
    const find = async ({ filename, id: known, username }) => {
      if (known) {
        return { filename, id: known, username };
      }

      if (!username || !filename) {
        return null;
      }

      const { data } = await http.get(
        `/transfers/downloads/${encodeURIComponent(username)}`,
      );
      const files = (data?.directories ?? []).flatMap(
        (directory) => directory.files ?? [],
      );

      return files.find((file) => file.filename === filename) ?? null;
    };

    window.slskd.player = {
      current: () => apiRef.current.current,
      pause: () => (held.current ? pauseHeld() : audio.current?.pause()),
      play: async (wanted) => {
        const found = await find(wanted ?? {});
        const row = {
          direction: 'Download',
          state: 'Completed, Succeeded',
          username: wanted?.username,
          ...found,
        };

        if (found && isPlayable(row)) {
          apiRef.current.toggle(trackOf(row));
        }
      },
    };

    return () => {
      delete window.slskd.player;
    };
  }, [pauseHeld]);

  return (
    <PlayerContext.Provider value={available ? api : null}>
      {children}
      {/* one element for the app, which outlives the bar. music, so there is
          nothing to caption */}
      {native ? null : (
        // eslint-disable-next-line jsx-a11y/media-has-caption
        <audio
          preload="none"
          ref={audio}
        />
      )}
    </PlayerContext.Provider>
  );
};

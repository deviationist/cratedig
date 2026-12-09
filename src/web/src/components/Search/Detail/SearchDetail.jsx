import { errorMessage } from '../../../lib/errors';
import { tableView } from '../../../lib/layout';
import { usePullRefresh } from '../../../lib/pullToRefresh';
import {
  addResponseChunk,
  emptyResponseBuffer,
  filterResponse,
  flattenResponses,
  getResponses,
  getStatus,
  indexDownloads,
  isResponseStreamComplete,
  parseFiltersFromString,
} from '../../../lib/searches';
import { toast } from '../../../lib/toast';
import { getAll as getTransfers } from '../../../lib/transfers';
import * as watchLibrary from '../../../lib/watches';
import AppContext from '../../AppContext';
import ErrorSegment from '../../Shared/ErrorSegment';
import LoaderSegment from '../../Shared/LoaderSegment';
import Switch from '../../Shared/Switch';
import FlatFileList from '../FlatFileList';
import Response from '../Response';
import WatchModal from '../WatchModal';
import SearchDetailHeader from './SearchDetailHeader';
import WatchPanel from './WatchPanel';
import React, {
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import {
  Button,
  Checkbox,
  Dropdown,
  Icon,
  Input,
  Popup,
  Segment,
} from 'semantic-ui-react';

const sortDropdownOptions = [
  {
    key: 'uploadSpeed',
    text: 'Upload Speed (Fastest to Slowest)',
    value: 'uploadSpeed',
  },
  {
    key: 'queueLength',
    text: 'Queue Depth (Least to Most)',
    value: 'queueLength',
  },
];

/**
 * The footer under the grouped results: more to show, or why some are not.
 *
 * Its own component because the page it sits on is at the linter's complexity
 * ceiling, and a nested ternary in the middle of a long render is the first
 * thing worth lifting out of one.
 * @param {object} params
 * @param {number} params.filteredCount - Results hidden by the filters.
 * @param {Function} params.onShowMore - Reveals the next page.
 * @param {number} params.remainingCount - Results not yet drawn.
 * @returns {object} The footer, or nothing when there is neither to report.
 */
const ShowMore = ({ filteredCount, onShowMore, remainingCount }) => {
  if (remainingCount > 0) {
    return (
      <Button
        className="showmore-button"
        fluid
        onClick={onShowMore}
        primary
        size="large"
      >
        Show {remainingCount > 5 ? 5 : remainingCount} More Results{' '}
        {`(${remainingCount} remaining, ${filteredCount} hidden by filter(s))`}
      </Button>
    );
  }

  if (filteredCount > 0) {
    return (
      <Button
        className="showmore-button"
        disabled
        fluid
        size="large"
      >{`All results shown. ${filteredCount} results hidden by filter(s)`}</Button>
    );
  }

  return null;
};

/*
 * The on/off choices above the results, remembered per browser: whether they
 * are drawn as one row per file or one card per user, and whether locked
 * results and peers with no free slot are hidden. Each says how the operator
 * reads results at all rather than anything about one search, so the last one
 * chosen holds for the next search and across a reload.
 *
 * Guarded on both sides because localStorage throws outright in a browser with
 * site data blocked, and the read runs on first render -- an exception there
 * would cost the whole page rather than a preference.
 */
const FLAT_STORAGE_KEY = 'slskd-search-flat-results';
const HIDE_LOCKED_STORAGE_KEY = 'slskd-search-hide-locked';
const HIDE_NO_FREE_SLOTS_STORAGE_KEY = 'slskd-search-hide-no-free-slots';

// null where the toggle has never been used here, or holds something other
// than what it writes: its default then decides
const readStoredToggle = (key) => {
  try {
    const stored = window.localStorage.getItem(key);
    if (stored === 'true' || stored === 'false') {
      return stored === 'true';
    }

    return null;
  } catch {
    return null;
  }
};

const storeToggle = (key, on) => {
  try {
    window.localStorage.setItem(key, String(on));
  } catch {
    // a preference that cannot be saved is still a preference for this tab
  }
};

// the table view's default is the server's (web.default_table_view)
const readStoredFlat = () => readStoredToggle(FLAT_STORAGE_KEY);
const storeFlat = (flat) => storeToggle(FLAT_STORAGE_KEY, flat);

/**
 * A toggle that remembers its last state in this browser.
 * @param {string} key - The localStorage key.
 * @param {boolean} fallback - The state where none is stored.
 * @returns {Array} The state, and a setter that also stores it.
 */
const useStoredToggle = (key, fallback) => {
  const [on, setOn] = useState(() => readStoredToggle(key) ?? fallback);

  const set = useCallback(
    (next) => {
      setOn(next);
      storeToggle(key, next);
    },
    [key],
  );

  return [on, set];
};

/*
 * The filter new searches open with, saved in this browser with Save as
 * default. It wins over the server's (searches.default_filter) until Reset
 * clears it. Written as JSON so that a saved empty filter -- open with none --
 * reads back as itself, and anything that is not a string the page wrote reads
 * as nothing saved.
 */
const DEFAULT_FILTER_STORAGE_KEY = 'slskd-search-default-filter';

// null where none is saved, or what is stored is not what this writes
const readStoredFilter = () => {
  try {
    const stored = window.localStorage.getItem(DEFAULT_FILTER_STORAGE_KEY);
    if (stored === null) {
      return null;
    }

    const filter = JSON.parse(stored);
    return typeof filter === 'string' ? filter : null;
  } catch {
    return null;
  }
};

const storeFilter = (filter) => {
  try {
    if (filter === null) {
      window.localStorage.removeItem(DEFAULT_FILTER_STORAGE_KEY);
    } else {
      window.localStorage.setItem(
        DEFAULT_FILTER_STORAGE_KEY,
        JSON.stringify(filter),
      );
    }
  } catch {
    // a default that cannot be saved still applies to this tab
  }
};

/**
 * The filter saved as the default in this browser, as useStoredToggle keeps a
 * toggle.
 * @returns {Array} The saved filter or null, and a setter that also stores it
 * (null clears it).
 */
const useStoredFilter = () => {
  const [saved, setSaved] = useState(readStoredFilter);

  const set = useCallback((next) => {
    setSaved(next);
    storeFilter(next);
  }, []);

  return [saved, set];
};

// a filter as a popup names it
const describeFilter = (filter) => (filter ? `"${filter}"` : 'no filter');

/**
 * Save as default and Reset, beside the filter box. The bookmark is filled
 * while a default saved in this browser applies, and outlined while the
 * server's does; its popup says which, and what it is.
 * @param {object} params
 * @param {string} params.filter - The filter box's contents.
 * @param {string|null} params.savedFilter - The default saved in this browser.
 * @param {string} params.serverFilter - The server's default.
 * @param {Function} params.setSavedFilter - Saves a default, or clears it with null.
 * @returns {object} The buttons.
 */
const DefaultFilterButtons = ({
  filter,
  savedFilter,
  serverFilter,
  setSavedFilter,
}) => {
  const saved = savedFilter !== null;
  const applies = saved
    ? `New searches open with your saved default: ${describeFilter(savedFilter)}.`
    : `New searches open with the server's default: ${describeFilter(serverFilter)}.`;

  return (
    <Button.Group
      basic
      className="search-filter-defaults"
    >
      <Popup
        content={`Save this filter as the default for new searches, in this browser. ${applies}`}
        trigger={
          <Button
            aria-label="Save as default"
            className="search-filter-save"
            icon={saved ? 'bookmark' : 'bookmark outline'}
            onClick={() => {
              setSavedFilter(filter);
              toast.success('Saved as the default filter');
            }}
          />
        }
      />
      {saved && (
        <Popup
          content={`Reset to the server's default: ${describeFilter(serverFilter)}.`}
          trigger={
            <Button
              aria-label="Reset to the server's default"
              className="search-filter-reset"
              icon="undo"
              onClick={() => {
                setSavedFilter(null);
                toast.success("The server's default filter applies again");
              }}
            />
          }
        />
      )}
    </Button.Group>
  );
};

/**
 * What has been downloaded, so a result can say that it already has been.
 *
 * Polled rather than pushed: there is no transfers hub, and the transfers page
 * itself polls this endpoint every second. Five is the interval for a
 * secondary signal on another page -- enough that a row lights up shortly
 * after its download is enqueued from here, cheap enough not to matter.
 *
 * Only while the flat list is showing. The grouped view marks nothing, so
 * polling behind it would be a request a second for nothing.
 * @param {boolean} active - Whether the list that uses this is on screen.
 * @returns {object} The index, empty until the first answer arrives.
 */
const useDownloads = (active) => {
  const [downloads, setDownloads] = useState(() => indexDownloads());

  useEffect(() => {
    if (!active) {
      return undefined;
    }

    let cancelled = false;

    const poll = async () => {
      try {
        const users = await getTransfers({ direction: 'download' });

        if (!cancelled) {
          setDownloads(indexDownloads(users));
        }
      } catch {
        // a failed poll leaves the last answer in place: marks going stale for
        // five seconds is a better outcome than the list losing them entirely
      }
    };

    poll();

    const interval = window.setInterval(poll, 5_000);

    return () => {
      cancelled = true;
      window.clearInterval(interval);
    };
  }, [active]);

  return downloads;
};

/**
 * The controls above the results: how they are sorted, what is hidden, and
 * which of the two views is drawn.
 *
 * Its own component because the page around it was at the linter's complexity
 * ceiling and this is where most of its branches were.
 * @param {object} params
 * @param {boolean} params.flatResults - Whether the table view is on.
 * @param {boolean} params.foldResults - Whether the cards start folded.
 * @param {boolean} params.hideLocked - Whether locked results are hidden.
 * @param {boolean} params.hideNoFreeSlots - Whether peers with no free slot are hidden.
 * @param {string} params.resultFilters - The filter box's contents.
 * @param {string} params.resultSort - Which peer ordering is chosen.
 * @param {string|null} params.savedFilter - The default filter saved in this browser.
 * @param {string} params.serverFilter - The server's default filter.
 * @param {Function} params.setFlatResults - Switches between the two views.
 * @param {Function} params.setFoldResults - Folds or unfolds the cards.
 * @param {Function} params.setHideLocked - Shows or hides locked results.
 * @param {Function} params.setHideNoFreeSlots - Shows or hides peers with no free slot.
 * @param {Function} params.setResultFilters - Sets the filter.
 * @param {Function} params.setResultSort - Sets the peer ordering.
 * @param {Function} params.setSavedFilter - Saves the default filter, or clears it with null.
 * @returns {object} The options segment.
 */
const SearchOptions = ({
  flatResults,
  foldResults,
  hideLocked,
  hideNoFreeSlots,
  resultFilters,
  resultSort,
  savedFilter,
  serverFilter,
  setFlatResults,
  setFoldResults,
  setHideLocked,
  setHideNoFreeSlots,
  setResultFilters,
  setResultSort,
  setSavedFilter,
}) => (
  <Segment
    className="search-options"
    raised
  >
    <div className="search-options-row">
      <div className="search-option-toggles">
        <Checkbox
          checked={hideLocked}
          className="search-options-hide-locked"
          label="Hide Locked Results"
          onChange={() => setHideLocked(!hideLocked)}
          toggle
        />
        <Checkbox
          checked={hideNoFreeSlots}
          className="search-options-hide-no-slots"
          label="Hide Results with No Free Slots"
          onChange={() => setHideNoFreeSlots(!hideNoFreeSlots)}
          toggle
        />
        <Checkbox
          checked={flatResults}
          className="search-options-flat-results"
          label="Table View"
          onChange={() => {
            setFlatResults(!flatResults);
            storeFlat(!flatResults);
          }}
          toggle
        />
        {/*
         * Folding is a property of a per-user card and the table has none, so
         * it goes away entirely rather than sitting there disabled.
         *
         * After Table View, not before it, which is what makes that safe: a
         * control that vanishes drags everything to its right along with it,
         * and the one thing that must not move is the switch you would use to
         * bring it back.
         */}
        {!flatResults && (
          <Checkbox
            checked={foldResults}
            className="search-options-fold-results"
            label="Fold Results"
            onChange={() => setFoldResults(!foldResults)}
            toggle
          />
        )}
      </div>
      {/*
       * The dropdown sorts whole peers, which is the only thing that
       * can be sorted when the results are one card each. The flat list
       * sorts files, from its own column headers -- so it is hidden
       * there rather than left as a second control answering a
       * different question about the same list.
       *
       * It still runs underneath: with no column chosen the rows arrive
       * in the order it put the peers in, which is the same default the
       * list has always had.
       */}
      {!flatResults && (
        <Dropdown
          button
          className="search-options-sort icon"
          floating
          icon="sort"
          labeled
          onChange={(_event, { value }) => setResultSort(value)}
          options={sortDropdownOptions}
          text={sortDropdownOptions.find((o) => o.value === resultSort).text}
        />
      )}
    </div>
    <div className="search-filter-row">
      <Input
        action={
          Boolean(resultFilters) && {
            color: 'red',
            icon: 'x',
            onClick: () => setResultFilters(''),
          }
        }
        className="search-filter"
        label={{ content: 'Filter', icon: 'filter' }}
        onChange={(_event, data) => setResultFilters(data.value)}
        placeholder="
                    lackluster container -bothersome iscbr|isvbr islossless|islossy 
                    minbitrate:320 minbitdepth:24 minfilesize:10 minfilesinfolder:8 minlength:5000
                  "
        value={resultFilters}
      />
      <DefaultFilterButtons
        filter={resultFilters}
        savedFilter={savedFilter}
        serverFilter={serverFilter}
        setSavedFilter={setSavedFilter}
      />
    </div>
  </Segment>
);

/**
 * The filter box's contents, starting from the default saved in this browser,
 * or else `searches.default_filter`.
 *
 * Undefined until the box is touched, so that until then it follows the
 * default -- the server's arrives over the options hub, after the first render,
 * and a saved one can be saved or reset while the page is open. Once edited,
 * even to empty, the edit is what applies: clearing a default filter has to
 * stay cleared.
 * @param {string|null} savedFilter - The default saved in this browser, or null.
 * @param {string} [defaultFilter] - The server's starting filter.
 * @returns {Array} The filter in force, and its setter.
 */
const useResultFilters = (savedFilter, defaultFilter) => {
  const [edited, setEdited] = useState(undefined);

  return [edited ?? savedFilter ?? defaultFilter ?? '', setEdited];
};

// how long a gap in the streamed responses may stay before subscribing again
const GAP_WAIT_MS = 2_000;
// how long the server may say nothing about a running search before asking
// whether it ended
const QUIET_MS = 20_000;
// how often to look for either of those
const WATCHDOG_MS = 1_000;
// how long to wait for the closing chunk after the search's update says it
// ended, before fetching the responses instead
const CLOSE_WAIT_MS = 3_000;

// the line shown while a search runs
const describeProgress = ({
  fileCount,
  lockedFileCount,
  responseCount,
  state,
}) =>
  state === 'InProgress'
    ? `Found ${fileCount} files ${
        lockedFileCount > 0 ? `(plus ${lockedFileCount} locked) ` : ''
      }from ${responseCount} users`
    : 'Loading results...';

const SearchDetail = ({
  creating,
  disabled,
  hub,
  hubReconnects = 0,
  onCreate,
  onRemove,
  onRerun,
  onSearchChanged,
  onStop,
  onWatchChanged,
  removing,
  search,
  stopping,
}) => {
  const { id, isComplete } = search;

  /*
   * Whether the server will hand a finished file back to the browser. Arrives
   * over the options hub, so it is false until that connects -- which errs
   * towards not offering something that would not work.
   */
  const { options } = useContext(AppContext) ?? {};
  const retrievalEnabled = options?.remoteFileRetrieval === true;

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(undefined);

  // the watch on this search, owned here because both the header and the panel
  // below it need the same answer -- the header to decide whether to offer one,
  // the panel to show the one that exists
  const [watch, setWatch] = useState(undefined);
  const [watching, setWatching] = useState(false);

  const [results, setResults] = useState([]);

  // filters and sorting options
  const [hiddenResults, setHiddenResults] = useState([]);
  const [resultSort, setResultSort] = useState('uploadSpeed');
  const [hideLocked, setHideLocked] = useStoredToggle(
    HIDE_LOCKED_STORAGE_KEY,
    true,
  );
  const [hideNoFreeSlots, setHideNoFreeSlots] = useStoredToggle(
    HIDE_NO_FREE_SLOTS_STORAGE_KEY,
    false,
  );
  const [foldResults, setFoldResults] = useState(false);
  const [storedFlat, setStoredFlat] = useState(readStoredFlat);
  const flatResults = tableView(storedFlat, options);
  const downloads = useDownloads(flatResults);
  const [savedFilter, setSavedFilter] = useStoredFilter();
  const [resultFilters, setResultFilters] = useResultFilters(
    savedFilter,
    options?.searches?.defaultFilter,
  );
  const [displayCount, setDisplayCount] = useState(5);

  // A search in progress streams its responses: the page subscribes over the
  // hub, which answers with those received so far, then sends the rest in
  // numbered chunks and closes with a chunk naming the total, once they are
  // saved. Holding the total means holding them all, so nothing is fetched
  // again. Each way this can go wrong has a fallback:
  //
  // - a chunk lost on the way leaves a gap the later ones wait behind; if it
  //   is still there after GAP_WAIT_MS, subscribe again for a fresh snapshot
  // - the search's own update saying it ended can be lost, and the closing
  //   chunk with it; after QUIET_MS without a word, ask for its state
  // - the closing chunk can be lost alone; the search's update still arrives,
  //   and after CLOSE_WAIT_MS the responses are fetched in full
  const streamRef = useRef(emptyResponseBuffer);
  const streamingRef = useRef(false);
  const lastHeardRef = useRef(Date.now());
  const [streamComplete, setStreamComplete] = useState(false);

  // every update to the search counts as hearing from the server
  useEffect(() => {
    lastHeardRef.current = Date.now();
  }, [search]);

  // ask the server for the search's state, and take it if it has ended: for
  // when the update saying so went missing
  const checkEnded = async () => {
    try {
      const status = await getStatus({ id });

      if (status?.isComplete) {
        onSearchChanged?.(status);
      }
    } catch (statusError) {
      console.warn('could not check whether the search ended', statusError);
    }
  };

  const checkEndedRef = useRef(checkEnded);
  checkEndedRef.current = checkEnded;

  useEffect(() => {
    // a search that had already ended when the page opened has nothing to
    // stream; its responses are fetched below
    if (!hub || search.isComplete) {
      return undefined;
    }

    let active = true;
    // when the oldest chunk still waiting for a gap to fill arrived
    let gapSince;
    streamRef.current = emptyResponseBuffer;
    streamingRef.current = true;
    setStreamComplete(false);

    const apply = (chunk) => {
      if (!active || !chunk || chunk.searchId !== id) return;

      lastHeardRef.current = Date.now();
      streamRef.current = addResponseChunk(streamRef.current, chunk);
      setResults(streamRef.current.responses);

      if (streamRef.current.pending.length === 0) {
        gapSince = undefined;
      } else {
        gapSince ??= Date.now();
      }

      if (isResponseStreamComplete(streamRef.current)) {
        setStreamComplete(true);
      }
    };

    const subscribe = async () => {
      try {
        const snapshot = await hub.invoke('Subscribe', id);

        if (!active) return;

        // the search is no longer running: its responses are saved, and
        // its update saying so is on the way, or was lost
        if (!snapshot) {
          streamingRef.current = false;
          checkEndedRef.current();
          return;
        }

        apply(snapshot);
      } catch (subscribeError) {
        // not fatal: the responses are fetched in full once it ends
        console.warn('could not subscribe to search responses', subscribeError);
        streamingRef.current = false;
      }
    };

    const watchdog = setInterval(() => {
      const now = Date.now();

      if (gapSince !== undefined && now - gapSince > GAP_WAIT_MS) {
        gapSince = undefined;
        subscribe();
      }

      if (now - lastHeardRef.current > QUIET_MS) {
        lastHeardRef.current = now;
        checkEndedRef.current();
      }
    }, WATCHDOG_MS);

    hub.on('responses', apply);
    subscribe();

    return () => {
      active = false;
      streamingRef.current = false;
      clearInterval(watchdog);
      hub.off('responses', apply);
    };
    // started once per run of the search -- a search run again in place keeps
    // its id, and gets a new start time -- and again after the hub reconnects,
    // since the subscription belonged to the connection that dropped; it
    // follows the search's state through refs
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [hub, hubReconnects, id, search.startedAt]);

  // leaving the search ends the subscription. Kept apart from the run above
  // so that a run starting again in place does not unsubscribe: the server
  // may take the two calls in either order, and could end with no
  // subscription at all
  useEffect(() => {
    if (!hub) {
      return undefined;
    }

    return () => {
      (async () => {
        try {
          await hub.invoke('Unsubscribe', id);
        } catch {
          // the connection is gone, and the subscription with it
        }
      })();
    };
  }, [hub, id]);

  // the closing chunk says the search ended even when its update went missing
  useEffect(() => {
    if (streamComplete && !isComplete) {
      checkEndedRef.current();
    }
  }, [isComplete, streamComplete]);

  // once the search has ended: nothing to do if the stream delivered every
  // response. Otherwise fetch them -- without a loader when some streamed in,
  // and after giving the closing chunk CLOSE_WAIT_MS to arrive, since the
  // search's update usually overtakes it
  useEffect(() => {
    if (!isComplete || streamComplete) {
      return undefined;
    }

    let active = true;
    const streamed = streamRef.current.responses.length > 0;

    const get = async () => {
      try {
        if (!streamed) setLoading(true);

        const responses = await getResponses({ id });

        if (active) {
          setResults(responses);
          setLoading(false);
        }
      } catch (getError) {
        if (active) {
          setError(getError);
          setLoading(false);
        }
      }
    };

    const timer = setTimeout(get, streamingRef.current ? CLOSE_WAIT_MS : 0);

    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [id, isComplete, streamComplete]);

  // apply sorting and filters.  this can take a while for larger result
  // sets, so memoize it.
  const sortedAndFilteredResults = useMemo(() => {
    const sortOptions = {
      queueLength: { field: 'queueLength', order: 'asc' },
      uploadSpeed: { field: 'uploadSpeed', order: 'desc' },
    };

    const { field, order } = sortOptions[resultSort];

    const filters = parseFiltersFromString(resultFilters);

    return results
      .filter((r) => !hiddenResults.includes(r.username))
      .map((r) => {
        if (hideLocked) {
          return { ...r, lockedFileCount: 0, lockedFiles: [] };
        }

        return r;
      })
      .map((response) => filterResponse({ filters, response }))
      .filter((r) => r.fileCount + r.lockedFileCount > 0)
      .filter((r) => !(hideNoFreeSlots && !r.hasFreeUploadSlot))
      .sort((a, b) => {
        if (order === 'asc') {
          return a[field] - b[field];
        }

        return b[field] - a[field];
      });
  }, [
    hiddenResults,
    hideLocked,
    hideNoFreeSlots,
    resultFilters,
    resultSort,
    results,
  ]);

  // the files the table would list without the filter box's text, for the line
  // above it: only while there is text. The hide switches still apply; they
  // are how the results are looked at, and Hide Locked Results is on to begin
  // with, so counting them as a filter would give two counts nearly always
  const unfilteredFileCount = useMemo(() => {
    if (!resultFilters?.trim()) {
      return undefined;
    }

    return results
      .filter((r) => !hiddenResults.includes(r.username))
      .filter((r) => !(hideNoFreeSlots && !r.hasFreeUploadSlot))
      .reduce(
        (count, r) =>
          count +
          (r.files?.length ?? 0) +
          (hideLocked ? 0 : r.lockedFiles?.length ?? 0),
        0,
      );
  }, [hiddenResults, hideLocked, hideNoFreeSlots, resultFilters, results]);

  // when a user uses the action buttons, we will *probably* re-use this component,
  // but with a new search ID.  clear everything to prepare for the transition
  const reset = () => {
    setLoading(false);
    setError(undefined);
    setResults([]);
    streamRef.current = emptyResponseBuffer;
    setHiddenResults([]);
    setDisplayCount(5);
  };

  // Search Again: a new search, or this one run again in place, by option
  const searchAgainInPlace = options?.searches?.searchAgain === 'rerun';

  const create = async ({ navigate, search: searchForCreate }) => {
    reset();

    if (searchAgainInPlace) {
      onRerun(search);
      return;
    }

    onCreate({ navigate, search: searchForCreate });
  };

  const remove = async () => {
    reset();
    onRemove(search);
  };

  // from the filtered responses, never from `results`: every filter on this
  // page -- the filter box, hide-locked, hide-no-free-slots, and hiding a user
  // -- works on responses, so flattening afterwards inherits all four
  const flatRows = useMemo(
    () => flattenResponses({ responses: sortedAndFilteredResults }),
    [sortedAndFilteredResults],
  );

  const progress = describeProgress(search);

  const filteredCount = results?.length - sortedAndFilteredResults.length;
  const remainingCount = sortedAndFilteredResults.length - displayCount;
  // the list behind this page badges a search from a map it loaded once, so a
  // watch created, changed or deleted here has to be reported back -- otherwise
  // returning to the list shows what was true when the page was opened, and the
  // badge only appears after a manual refresh
  const loadWatch = async () => {
    try {
      const found = await watchLibrary.get({ id });

      setWatch(found);
      onWatchChanged?.({ searchId: id, watch: found });
      return found;
    } catch {
      // a 404 is the ordinary case: most searches are not watched
      setWatch(undefined);
      onWatchChanged?.({ searchId: id, watch: undefined });
      return undefined;
    }
  };

  useEffect(() => {
    loadWatch();
  }, [id]); // eslint-disable-line react-hooks/exhaustive-deps

  // the responses again, without the loader (a finished search can still gain
  // late responses), and its watch; a search still running streams in by itself
  usePullRefresh(async () => {
    await Promise.all([
      loadWatch(),
      isComplete && getResponses({ id }).then(setResults),
    ]);
  });

  const loaded = !removing && !creating && !loading && results;

  if (error) {
    return <ErrorSegment caption={error?.message ?? error} />;
  }

  return (
    <>
      <SearchDetailHeader
        creating={creating}
        disabled={disabled}
        loaded={loaded}
        loading={loading}
        onCreate={create}
        onRemove={remove}
        onStop={onStop}
        onWatch={() => setWatching(true)}
        removing={removing}
        search={search}
        searchAgainInPlace={searchAgainInPlace}
        stopping={stopping}
        watch={watch}
      />
      <Switch
        loading={loading && <LoaderSegment />}
        searching={
          !isComplete &&
          results.length === 0 && <LoaderSegment>{progress}</LoaderSegment>
        }
      >
        {!isComplete && (
          <Segment
            className="search-progress"
            raised
          >
            <Icon
              loading
              name="circle notch"
            />
            {progress}
          </Segment>
        )}
        <WatchPanel
          onWatchChanged={loadWatch}
          searchId={search.id}
          searchText={search.searchText}
          watch={watch}
        />
        {loaded && (
          <SearchOptions
            flatResults={flatResults}
            foldResults={foldResults}
            hideLocked={hideLocked}
            hideNoFreeSlots={hideNoFreeSlots}
            resultFilters={resultFilters}
            resultSort={resultSort}
            savedFilter={savedFilter}
            serverFilter={options?.searches?.defaultFilter ?? ''}
            setFlatResults={setStoredFlat}
            setFoldResults={setFoldResults}
            setHideLocked={setHideLocked}
            setHideNoFreeSlots={setHideNoFreeSlots}
            setResultFilters={setResultFilters}
            setResultSort={setResultSort}
            setSavedFilter={setSavedFilter}
          />
        )}
        {loaded && flatResults && (
          <FlatFileList
            defaultSort={options?.searches?.defaultSort}
            disabled={disabled}
            downloads={downloads}
            filterQuery={resultFilters}
            retrievalEnabled={retrievalEnabled}
            rows={flatRows}
            searchId={search.id}
            total={search.fileCount + search.lockedFileCount}
            unfiltered={unfilteredFileCount}
          />
        )}
        {loaded &&
          !flatResults &&
          sortedAndFilteredResults.slice(0, displayCount).map((r) => (
            <Response
              disabled={disabled}
              isInitiallyFolded={foldResults}
              key={r.username}
              onHide={() => setHiddenResults([...hiddenResults, r.username])}
              response={r}
              searchId={search.id}
            />
          ))}
        {loaded && !flatResults && (
          <ShowMore
            filteredCount={filteredCount}
            onShowMore={() => setDisplayCount(displayCount + 5)}
            remainingCount={remainingCount}
          />
        )}
      </Switch>
      {watching && (
        <WatchModal
          onClose={() => setWatching(false)}
          onSave={async (created) => {
            try {
              await watchLibrary.put({ id, watch: created });
              await loadWatch();
              setWatching(false);
              toast.success(`Watching '${search.searchText}'`);
            } catch (watchError) {
              console.error(watchError);
              toast.error(errorMessage(watchError));
            }
          }}
          open
          searchText={search.searchText}
          // the search already exists and the watch's memory will be keyed on
          // its id, so the phrase is settled -- but this is still a new watch,
          // which is what keeps the seeding switch on offer
          searchTextFixed
        />
      )}
    </>
  );
};

export default SearchDetail;

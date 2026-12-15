import './Search.css';
import { errorMessage } from '../../lib/errors';
import { createSearchHubConnection } from '../../lib/hubFactory';
import { superviseHub } from '../../lib/hubSupervisor';
import {
  deviceHasTab,
  lastPhrase,
  phraseForKey,
  placeholderFor,
  rememberPhrase,
} from '../../lib/lastPhrase';
import { usePullRefresh } from '../../lib/pullToRefresh';
import { createEnterToSearch } from '../../lib/searchEnter';
import * as library from '../../lib/searches';
import { toast } from '../../lib/toast';
import * as watchLibrary from '../../lib/watches';
import AppContext from '../AppContext';
import ErrorSegment from '../Shared/ErrorSegment';
import LoaderSegment from '../Shared/LoaderSegment';
import PlaceholderSegment from '../Shared/PlaceholderSegment';
import SearchDetail from './Detail/SearchDetail';
import ClearSearchesModal from './List/ClearSearchesModal';
import SearchList from './List/SearchList';
import WatchModal from './WatchModal';
import React, { useContext, useEffect, useMemo, useRef, useState } from 'react';
import { useHistory, useParams, useRouteMatch } from 'react-router-dom';
import { Button, Icon, Input, Popup, Segment } from 'semantic-ui-react';
import { v4 as uuidv4 } from 'uuid';

const Searches = ({ server } = {}) => {
  const [connecting, setConnecting] = useState(true);
  const [error, setError] = useState(undefined);
  const [searches, setSearches] = useState({});

  const [removing, setRemoving] = useState(false);
  const [stopping, setStopping] = useState(false);
  const [creating, setCreating] = useState(false);
  const [watchDraft, setWatchDraft] = useState(undefined);
  const [watches, setWatches] = useState({});
  const [clearing, setClearing] = useState(false);
  const [confirmingClear, setConfirmingClear] = useState(false);
  // the hub connection, shared with the detail view so it can subscribe to
  // the responses of the search it shows
  const [hub, setHub] = useState(undefined);
  // counts the hub's reconnects: a search's responses go to the connection
  // that subscribed to them, so the detail view subscribes again on each
  const [reconnects, setReconnects] = useState(0);

  const inputRef = useRef();
  // the last phrase searched for from the box, offered back once it empties
  // (lib/lastPhrase)
  const [recalled, setRecalled] = useState(() => lastPhrase());

  const remember = (phrase) => {
    rememberPhrase(phrase);
    setRecalled(lastPhrase() || phrase);
  };

  const { id: searchId } = useParams();
  const history = useHistory();
  const match = useRouteMatch();

  const onConnecting = () => {
    setConnecting(true);
  };

  const onConnected = () => {
    setConnecting(false);
    setError(undefined);
  };

  const onConnectionError = (connectionError) => {
    setConnecting(false);
    setError(connectionError);
  };

  const onUpdate = (update) => {
    setSearches(update);
    onConnected();
  };

  const loadWatches = async () => {
    try {
      const all = await watchLibrary.getAll();

      setWatches(
        all.reduce((accumulator, watch) => {
          accumulator[watch.searchId] = watch;
          return accumulator;
        }, {}),
      );
    } catch (watchError) {
      // a list that cannot be badged is still a usable list
      console.error(watchError);
    }
  };

  // the hub keeps the list current; a pull reloads it from the server anyway,
  // with the watches it is badged by
  usePullRefresh(async () => {
    const [all] = await Promise.all([library.getAll(), loadWatches()]);

    setSearches(
      all.reduce((accumulator, search) => {
        accumulator[search.id] = search;
        return accumulator;
      }, {}),
    );
  });

  useEffect(() => {
    onConnecting();

    const searchHub = createSearchHubConnection();
    setHub(searchHub);

    searchHub.on('list', (searchesEvent) => {
      onUpdate(
        searchesEvent.reduce((accumulator, search) => {
          accumulator[search.id] = search;
          return accumulator;
        }, {}),
      );
      onConnected();
    });

    searchHub.on('update', (search) => {
      onUpdate((old) => ({ ...old, [search.id]: search }));
    });

    searchHub.on('delete', (search) => {
      onUpdate((old) => {
        delete old[search.id];
        return { ...old };
      });
    });

    searchHub.on('create', (search) => {
      onUpdate((old) => ({ ...old, [search.id]: search }));
    });

    // a drop is reconnected under the page, which stays as it is: the server
    // sends the list again to the new connection, and the application's
    // notice says so if it takes a while (lib/hubSupervisor)
    const supervisor = superviseHub(searchHub, {
      onReconnected: () => setReconnects((count) => count + 1),
    });

    const connect = async () => {
      try {
        onConnecting();
        await supervisor.start();
      } catch (connectionError) {
        // the page's own connection, also shown on the page: a toast only
        // (lib/toast)
        toast.error(connectionError?.message ?? 'Failed to connect', {
          notify: false,
        });
        onConnectionError(connectionError?.message ?? 'Failed to connect');
      }
    };

    connect();

    loadWatches();

    return () => {
      supervisor.stop();
    };
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const openSearch = (id) =>
    history.push(`${match.url.replace(`/${searchId}`, '')}/${id}`);

  // create a new search, and optionally navigate to it to display the details
  // we do this if the user clicks the search icon, or repeats an existing search.
  // resolves to the new search's id, or undefined when it could not be created
  const create = async ({ navigate = false, search } = {}) => {
    const ref = inputRef?.current?.inputRef?.current;
    const searchText = search || ref.value;
    const id = uuidv4();

    try {
      setCreating(true);
      await library.create({ id, searchText });

      // emptied only when the text came from it: a search repeated from a row
      // or a search's page leaves whatever is being typed there alone
      if (!search) {
        remember(searchText);

        try {
          ref.value = '';
          ref.focus();
        } catch {
          // the input isn't mounted: no-op
        }
      }

      setCreating(false);

      if (navigate) {
        openSearch(id);
      }

      return id;
    } catch (createError) {
      console.error(createError);
      toast.error(errorMessage(createError));
      setCreating(false);
      return undefined;
    }
  };

  // Enter once searches and stays, twice opens it (lib/searchEnter). Made once,
  // since it remembers the last Enter; it reaches the current render's
  // functions through a ref
  const latestRef = useRef();
  latestRef.current = { create, openSearch };
  const onEnter = useMemo(
    () =>
      createEnterToSearch({
        // the text is the box's, so create reads it from there: handed over as
        // `search` it would count as a search repeated from a row, and the box
        // would keep it
        create: () => latestRef.current.create(),
        open: (id) => latestRef.current.openSearch(id),
      }),
    [],
  );

  // create the search, then watch it. a watch is an extension of a search rather
  // than a thing of its own -- what it has already reported is keyed on the
  // search's id -- so there is nothing to watch until the search exists
  const createWatch = async (watch) => {
    const ref = inputRef?.current?.inputRef?.current;
    const searchText = watchDraft?.searchText ?? ref?.value;

    try {
      const { id, watch: saved } = await watchLibrary.createWatchedSearch({
        searchText,
        watch,
      });

      setWatches((old) => ({ ...old, [id]: saved }));
      setWatchDraft(undefined);
      remember(searchText);

      try {
        ref.value = '';
      } catch {
        // the input is not mounted; nothing to clear
      }

      toast.success(`Watching '${searchText}'`);
    } catch (watchError) {
      console.error(watchError);
      toast.error(errorMessage(watchError));
    }
  };

  // the detail page owns the watch it is showing, and the list badges searches
  // from this map -- so the two have to be kept level, or a watch added or
  // removed in there is invisible here until the page is reloaded
  const onWatchChanged = ({ searchId: id, watch }) => {
    setWatches((old) => {
      if (!watch) {
        delete old[id];
        return { ...old };
      }

      return { ...old, [id]: watch };
    });
  };

  // take a search's state from a REST call, for when the hub's update saying
  // it ended went missing.  a search no longer listed stays gone
  const onSearchChanged = (changed) => {
    setSearches((old) =>
      old[changed.id] ? { ...old, [changed.id]: changed } : old,
    );
  };

  // delete a search
  const remove = async (search) => {
    try {
      setRemoving(true);

      await library.remove({ id: search.id });
      setSearches((old) => {
        delete old[search.id];
        return { ...old };
      });

      setRemoving(false);
    } catch (removeError) {
      console.error(removeError);
      toast.error(errorMessage(removeError));
      setRemoving(false);
    }
  };

  /*
   * Clear the searches that are finished and not being watched.
   *
   * One request each rather than a bulk endpoint, because there is not one --
   * and the hub reports each deletion as it lands, so the list empties as it
   * goes rather than in a jump at the end. Failures are counted and named
   * once: a peer's search that will not delete is not a reason to stop
   * deleting the other forty.
   */
  const clear = async () => {
    const doomed = library.clearableSearches({ searches, watches });

    setClearing(true);
    setConfirmingClear(false);

    const failed = [];

    for (const search of doomed) {
      try {
        // eslint-disable-next-line no-await-in-loop
        await library.remove({ id: search.id });
        setSearches((old) => {
          delete old[search.id];
          return { ...old };
        });
      } catch (clearError) {
        console.error(clearError);
        failed.push(search.searchText);
      }
    }

    setClearing(false);

    if (failed.length > 0) {
      toast.error(
        `Could not remove ${failed.length} of ${doomed.length}: ${failed.slice(0, 3).join(', ')}`,
      );
      return;
    }

    toast.success(
      `Removed ${doomed.length} search${doomed.length === 1 ? '' : 'es'}`,
    );
  };

  // run a finished search again in place: same id and row, its results
  // replaced. the hub's create message brings the new run's state
  const rerun = async (search) => {
    try {
      setCreating(true);
      await library.rerun({ id: search.id });
    } catch (rerunError) {
      console.error(rerunError);
      toast.error(errorMessage(rerunError));
    } finally {
      setCreating(false);
    }
  };

  // Search Again from a row of the list, as the search's own Search Again does
  // it (searches.search_again): a new search beside the old one, so the two
  // can be compared, or the same one run again in place. Either way the list
  // stays on screen
  const { options } = useContext(AppContext) ?? {};
  const searchAgainInPlace = options?.searches?.searchAgain === 'rerun';
  // on unless turned off; on, too, before the options have arrived
  const recallLastPhrase = options?.searches?.recallLastPhrase !== false;

  const searchAgain = (search) =>
    searchAgainInPlace ? rerun(search) : create({ search: search.searchText });

  // stop an in-progress search
  const stop = async (search) => {
    try {
      setStopping(true);
      await library.stop({ id: search.id });
      setStopping(false);
    } catch (stoppingError) {
      console.error(stoppingError);
      toast.error(errorMessage(stoppingError));
      setStopping(false);
    }
  };

  // focus the field when it appears and when a modal over it closes -- not on
  // every render. The hub pushes search updates continuously, and anything
  // else that re-renders the page did it too: opening the phone menu put the
  // caret in the field behind it and brought up the keyboard over the menu,
  // and an open modal had focus pulled out from under it several times a
  // second.
  useEffect(() => {
    if (!watchDraft) {
      inputRef?.current?.inputRef?.current?.focus();
    }
  }, [connecting, error, searchId, watchDraft]);

  if (connecting) {
    return <LoaderSegment />;
  }

  if (error) {
    return <ErrorSegment caption={error?.message ?? error} />;
  }

  // if searchId is not null, there's an id in the route.
  // display the details for the search, if there is one
  if (searchId) {
    if (searches[searchId]) {
      return (
        <SearchDetail
          creating={creating}
          disabled={!server?.isConnected}
          hub={hub}
          hubReconnects={reconnects}
          onCreate={create}
          onRemove={remove}
          onRerun={rerun}
          onSearchChanged={onSearchChanged}
          onStop={stop}
          onWatchChanged={onWatchChanged}
          removing={removing}
          search={searches[searchId]}
          stopping={stopping}
        />
      );
    }

    // if the searchId doesn't match a search we know about, chop
    // the id off of the url and force navigation back to the list
    history.replace(match.url.replace(`/${searchId}`, ''));
  }

  return (
    <>
      <Segment
        className="search-segment"
        raised
      >
        <div className="search-segment-icon">
          <Icon
            name="search"
            size="big"
          />
        </div>
        <Input
          action={
            <>
              <Button
                disabled={creating || !server?.isConnected}
                icon="plus"
                onClick={create}
              />
              <Popup
                content="Re-run this search on a schedule and email me what is new"
                position="bottom center"
                trigger={
                  <Button
                    disabled={creating || !server.isConnected}
                    icon="clock outline"
                    onClick={() => {
                      const searchText =
                        inputRef?.current?.inputRef?.current?.value ?? '';
                      const validation = library.validateSearchText(searchText);

                      // refused here rather than at the end of the modal: this
                      // button is the only one of the three that does not reach
                      // the server, and a modal that cannot be saved is a worse
                      // way to learn there is nothing to search for
                      if (!validation.ok) {
                        toast.error(validation.reason);
                        return;
                      }

                      setWatchDraft({ searchText });
                    }}
                  />
                }
              />
              <Button
                disabled={creating || !server?.isConnected}
                icon="search"
                onClick={() => create({ navigate: true })}
              />
            </>
          }
          className="search-input"
          // not disabled while creating: a disabled field loses focus, and
          // the second Enter of a double Enter would land nowhere
          disabled={!server?.isConnected}
          input={
            <input
              data-lpignore="true"
              placeholder={
                server?.isConnected
                  ? placeholderFor({
                      enabled: recallLastPhrase,
                      fallback: 'Search phrase',
                      hasTab: deviceHasTab(),
                      phrase: recalled,
                    })
                  : 'Connect to server to perform a search'
              }
              type="search"
            />
          }
          loading={creating}
          onKeyDown={(keyDownEvent) => {
            const phrase = phraseForKey({
              altKey: keyDownEvent.altKey,
              ctrlKey: keyDownEvent.ctrlKey,
              enabled: recallLastPhrase,
              key: keyDownEvent.key,
              metaKey: keyDownEvent.metaKey,
              phrase: recalled,
              shiftKey: keyDownEvent.shiftKey,
              value: keyDownEvent.target.value,
            });

            if (phrase) {
              keyDownEvent.preventDefault();
              keyDownEvent.target.value = phrase;
            }
          }}
          onKeyUp={(keyUpEvent) => {
            if (keyUpEvent.key === 'Enter') onEnter(keyUpEvent.target.value);
          }}
          placeholder="Search phrase"
          ref={inputRef}
          size="big"
        />
      </Segment>
      {Object.keys(searches).length === 0 ? (
        <PlaceholderSegment
          caption="No searches to display"
          icon="search"
        />
      ) : (
        <SearchList
          clearable={library.clearableSearches({ searches, watches }).length}
          clearing={clearing}
          connecting={connecting}
          error={error}
          onClear={() => setConfirmingClear(true)}
          onRemove={remove}
          onSearchAgain={searchAgain}
          onStop={stop}
          searchAgainInPlace={searchAgainInPlace}
          searches={searches}
          watches={watches}
        />
      )}
      {confirmingClear && (
        <ClearSearchesModal
          busy={clearing}
          onCancel={() => setConfirmingClear(false)}
          onConfirm={clear}
          plan={library.describeClear({
            clearable: library.clearableSearches({ searches, watches }),
            searches,
            watches,
          })}
        />
      )}
      {watchDraft && (
        <WatchModal
          onClose={() => setWatchDraft(undefined)}
          onSave={createWatch}
          onSearchTextChange={(searchText) => {
            setWatchDraft({ searchText });

            // the field underneath is uncontrolled and read from a ref, so it
            // has to be written to directly; leaving the two to disagree would
            // mean closing the modal silently reverted what was typed in it
            const input = inputRef?.current?.inputRef?.current;

            if (input) {
              input.value = searchText;
            }
          }}
          open
          searchText={watchDraft.searchText}
        />
      )}
    </>
  );
};

export default Searches;

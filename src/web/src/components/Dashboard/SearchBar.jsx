import '../Search/Search.css';
import { urlBase } from '../../config';
import { errorMessage } from '../../lib/errors';
import {
  deviceHasTab,
  lastPhrase,
  phraseForKey,
  placeholderFor,
  rememberPhrase,
} from '../../lib/lastPhrase';
import { createEnterToSearch } from '../../lib/searchEnter';
import * as library from '../../lib/searches';
import { toast } from '../../lib/toast';
import * as watchLibrary from '../../lib/watches';
import AppContext from '../AppContext';
import WatchModal from '../Search/WatchModal';
import React, { useContext, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useHistory } from 'react-router-dom';
import { Button, Icon, Input, Popup, Segment } from 'semantic-ui-react';
import { v4 as uuidv4 } from 'uuid';

const SearchBar = ({ server } = {}) => {
  const [creating, setCreating] = useState(false);
  const [watchDraft, setWatchDraft] = useState(undefined);

  const inputRef = useRef();
  // the last phrase searched for, offered back once the box empties; shared
  // with the Searches page's box (lib/lastPhrase)
  const [recalled, setRecalled] = useState(() => lastPhrase());
  const { options } = useContext(AppContext) ?? {};
  // on unless turned off; on, too, before the options have arrived
  const recallLastPhrase = options?.searches?.recallLastPhrase !== false;

  const remember = (phrase) => {
    rememberPhrase(phrase);
    setRecalled(lastPhrase() || phrase);
  };

  // the "started" toast of the last search, taken down if a second Enter opens it
  const toastRef = useRef();
  const history = useHistory();

  const openSearch = (id) => {
    toast.dismiss(toastRef.current);
    history.push(`${urlBase}/searches/${id}`);
  };

  // resolves to the new search's id, or undefined when it could not be created
  const create = async ({ navigate = false, search } = {}) => {
    const ref = inputRef?.current?.inputRef?.current;
    const searchText = search || ref.value;
    const id = uuidv4();

    try {
      setCreating(true);
      await library.create({ id, searchText });
      remember(searchText);

      ref.value = '';
      ref.focus();

      setCreating(false);

      if (navigate) {
        openSearch(id);
      } else {
        const label =
          searchText.length > 30 ? `${searchText.slice(0, 15)}...` : searchText;
        toastRef.current = toast.info(
          <span>
            Search for &lsquo;{label}&rsquo; started.{' '}
            <Link to={`${urlBase}/searches/${id}`}>View results</Link>
          </span>,
        );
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
        create: (search) => latestRef.current.create({ search }),
        open: (id) => latestRef.current.openSearch(id),
      }),
    [],
  );

  const createWatch = async (watch) => {
    const ref = inputRef?.current?.inputRef?.current;
    const searchText = watchDraft?.searchText ?? ref?.value;

    try {
      const { id } = await watchLibrary.createWatchedSearch({
        searchText,
        watch,
      });

      setWatchDraft(undefined);
      remember(searchText);

      try {
        ref.value = '';
      } catch {
        // the input is not mounted; nothing to clear
      }

      toast.success(
        <span>
          Watching &lsquo;{searchText}&rsquo;.{' '}
          <Link to={`${urlBase}/searches/${id}`}>View</Link>
        </span>,
      );
    } catch (watchError) {
      console.error(watchError);
      toast.error(errorMessage(watchError));
    }
  };

  useEffect(() => {
    inputRef?.current?.inputRef?.current?.focus();
  }, []);

  return (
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
                  disabled={creating || !server?.isConnected}
                  icon="clock outline"
                  onClick={() => {
                    const searchText =
                      inputRef?.current?.inputRef?.current?.value ?? '';
                    const validation = library.validateSearchText(searchText);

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
      {watchDraft && (
        <WatchModal
          onClose={() => setWatchDraft(undefined)}
          onSave={createWatch}
          onSearchTextChange={(searchText) => {
            setWatchDraft({ searchText });

            // the field underneath is uncontrolled and read from a ref, so it
            // has to be written to directly
            const input = inputRef?.current?.inputRef?.current;

            if (input) {
              input.value = searchText;
            }
          }}
          open
          searchText={watchDraft.searchText}
        />
      )}
    </Segment>
  );
};

export default SearchBar;

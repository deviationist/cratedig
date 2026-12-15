import * as watchLibrary from '../../../lib/watches';
import Timestamp from '../../Shared/Timestamp';
import SearchStatusIcon from '../SearchStatusIcon';
import SearchActionIcon from './SearchActionIcon';
import React, { useState } from 'react';
import { Link, useHistory, useRouteMatch } from 'react-router-dom';
import { Icon, Label, Popup, Table } from 'semantic-ui-react';

const SearchListRow = ({
  onRemove,
  onSearchAgain = undefined,
  onStop,
  search,
  searchAgainInPlace = false,
  watch = undefined,
}) => {
  const [working, setWorking] = useState(false);
  const match = useRouteMatch();
  const history = useHistory();
  const badge = watchLibrary.watchBadge({ watch });

  const invoke = async (function_) => {
    setWorking(true);

    try {
      await function_();
    } catch (error) {
      console.error(error);
    } finally {
      setWorking(false);
    }
  };

  const to = `${match.url}/${search.id}`;

  // The whole row opens the search, not only its phrase: on a wide screen the
  // counts are far from the phrase, and the row is what the eye is following.
  const open = (event) => {
    // a popup's content is rendered elsewhere in the page, but React still
    // hands its clicks to the row it came from
    if (working || !event.currentTarget.contains(event.target)) {
      return;
    }

    // the action cell's buttons do their own thing, and a link has already
    // gone where it points
    if (event.target.closest('.search-list-action-cell, a')) {
      return;
    }

    // dragging across a phrase to copy it ends in a click too
    if (window.getSelection()?.toString()) {
      return;
    }

    // a modified click asks for a new tab, as it would on the phrase's link
    if (event.ctrlKey || event.metaKey) {
      window.open(history.createHref({ pathname: to }), '_blank', 'noopener');
      return;
    }

    history.push(to);
  };

  return (
    <Table.Row
      className="search-list-row"
      disabled={working}
      onClick={open}
      style={{ cursor: working ? 'wait' : 'pointer' }}
    >
      <Table.Cell className="search-list-status-cell">
        <SearchStatusIcon state={search.state} />
      </Table.Cell>
      <Table.Cell className="search-list-phrase-cell">
        <Link to={to}>{search.searchText}</Link>
        {badge && (
          <Popup
            content={`${watchLibrary.describeRecurrence(watch.rrule)} — next run ${watchLibrary.describeNextRun({ watch })}`}
            position="right center"
            trigger={
              <Label
                color={badge.color}
                size="tiny"
              >
                <Icon name={badge.icon} />
                {badge.label}
              </Label>
            }
          />
        )}
      </Table.Cell>
      <Table.Cell className="search-list-files-cell">
        {search.fileCount}
      </Table.Cell>
      <Table.Cell className="search-list-locked-cell">
        <Icon
          color="yellow"
          name="lock"
          size="small"
        />
        {search.lockedFileCount}
      </Table.Cell>
      <Table.Cell className="search-list-responses-cell">
        {search.responseCount}
      </Table.Cell>
      <Table.Cell
        className={`search-list-ended-cell${search.endedAt ? '' : ' search-list-ended-none'}`}
      >
        <Timestamp
          at={search.endedAt}
          placeholder="-"
        />
      </Table.Cell>
      <Table.Cell className="search-list-action-cell">
        {/* run it again from here, to see whether more has turned up since;
            only once it has finished, where the delete icon is beside it */}
        {onSearchAgain && !working && search.state.includes('Completed') && (
          <Popup
            content={
              searchAgainInPlace
                ? 'Search again, replacing these results'
                : 'Search again: a new search beside this one, to compare'
            }
            position="left center"
            trigger={
              <Icon
                aria-label="Search again"
                className="search-list-again"
                link
                name="refresh"
                onClick={() => invoke(() => onSearchAgain(search))}
                role="button"
              />
            }
          />
        )}
        <SearchActionIcon
          loading={working}
          onRemove={() => invoke(() => onRemove(search))}
          onStop={() => invoke(() => onStop(search))}
          search={search}
          style={{ cursor: 'pointer' }}
        />
      </Table.Cell>
    </Table.Row>
  );
};

export default SearchListRow;

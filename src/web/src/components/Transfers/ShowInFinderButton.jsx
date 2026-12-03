import * as desktopApp from '../../lib/desktopApp';
import React from 'react';
import { Icon, Popup, Table } from 'semantic-ui-react';

/**
 * Shows a finished download in Finder, selected in its folder. Drawn only in
 * the Mac app (lib/desktopApp), and only where the download has a file.
 */
const ShowInFinderButton = ({ file }) => {
  if (!desktopApp.canShowInFinder() || !desktopApp.hasFileToShow(file)) {
    return null;
  }

  const show = () => desktopApp.showInFinder(file.localFilename);

  return (
    <Popup
      content="Show in Finder"
      position="left center"
      trigger={
        <span
          aria-label="Show in Finder"
          className="transferlist-finder-button"
          onClick={show}
          onKeyDown={(event) => {
            if (event.key === 'Enter' || event.key === ' ') {
              event.preventDefault();
              show();
            }
          }}
          role="button"
          tabIndex={0}
        >
          <Icon
            color="grey"
            link
            name="folder open outline"
            size="small"
          />
        </span>
      }
    />
  );
};

/**
 * The cards' cell for it: there only in the Mac app, so a browser's table
 * keeps its columns. Its own component, which also keeps the row's function
 * below the complexity it is allowed.
 * @param {object} params
 * @param {object} params.file - The transfer.
 * @returns {React.ReactElement|null} The cell, or nothing outside the app.
 */
export const ShowInFinderCell = ({ file }) =>
  desktopApp.canShowInFinder() ? (
    <Table.Cell className="transferlist-finder">
      <ShowInFinderButton file={file} />
    </Table.Cell>
  ) : null;

export default ShowInFinderButton;

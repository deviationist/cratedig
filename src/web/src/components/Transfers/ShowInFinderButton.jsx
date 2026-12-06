import * as desktopApp from '../../lib/desktopApp';
import React from 'react';
import { Icon, Popup, Table } from 'semantic-ui-react';

/**
 * Shows a finished download in the app's file manager (Finder, Explorer),
 * selected in its folder. Drawn only in an app that takes `showInFinder`
 * (lib/desktopApp), and only where the download has a file.
 */
const ShowInFinderButton = ({ file }) => {
  if (!desktopApp.offers('showInFinder') || !desktopApp.hasFileToShow(file)) {
    return null;
  }

  const show = () => desktopApp.showInFinder(file.localFilename);
  const { showFile } = desktopApp.shellWords();

  return (
    <Popup
      content={showFile}
      position="left center"
      trigger={
        <span
          aria-label={showFile}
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
          />
        </span>
      }
    />
  );
};

/**
 * The cards' cell for it: there only in an app that shows files, so a browser's table
 * keeps its columns. Its own component, which also keeps the row's function
 * below the complexity it is allowed.
 * @param {object} params
 * @param {object} params.file - The transfer.
 * @returns {React.ReactElement|null} The cell, or nothing outside the app.
 */
export const ShowInFinderCell = ({ file }) =>
  desktopApp.offers('showInFinder') ? (
    <Table.Cell className="transferlist-finder">
      <ShowInFinderButton file={file} />
    </Table.Cell>
  ) : null;

export default ShowInFinderButton;

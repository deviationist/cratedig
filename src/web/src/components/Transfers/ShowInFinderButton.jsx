import * as desktopApp from '../../lib/desktopApp';
import React from 'react';
import { Icon, Popup } from 'semantic-ui-react';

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

export default ShowInFinderButton;

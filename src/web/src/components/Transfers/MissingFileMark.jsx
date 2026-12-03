import { describeMissing, isFileMissing } from '../../lib/transfers';
import React from 'react';
import { Popup } from 'semantic-ui-react';

/**
 * A small "file missing" mark on a finished download whose file has gone from
 * disk, so that it is visible without opening anything. Moving a finished file
 * into a library is the normal end of a download's life, so it is grey text,
 * not an error.
 *
 * Drawn from what the server already says on every listing
 * (`localFileExists`); nothing is asked here.
 * @param {object} params
 * @param {object} params.file - The transfer.
 * @returns {React.ReactElement|null} The mark, or nothing where the file is there or not known to be gone.
 */
const MissingFileMark = ({ file }) => {
  if (!isFileMissing(file)) {
    return null;
  }

  return (
    <Popup
      content={describeMissing}
      position="left center"
      trigger={<span className="transferlist-file-missing">file missing</span>}
    />
  );
};

export default MissingFileMark;

import { describeCopies } from '../../lib/conversionHistory';
import React from 'react';
import { Icon } from 'semantic-ui-react';

/**
 * A small mark beside the name of a download that has converted copies kept
 * beside it (`transfers.conversion.original: keep`), which the row would
 * otherwise say nothing of. Muted, as the converted mark is; the details
 * popup lists the copies.
 * @param {object} params
 * @param {object} params.file - The transfer.
 * @returns {React.ReactElement|null} The mark, or nothing for a row with no copies.
 */
const CopiesMark = ({ file }) => {
  const words = describeCopies(file);

  if (!words) {
    return null;
  }

  return (
    <Icon
      aria-label={words}
      className="transferlist-copies"
      color="grey"
      name="copy outline"
      title={words}
    />
  );
};

export default CopiesMark;

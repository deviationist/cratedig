import { describeReplaced } from '../../lib/conversionHistory';
import React from 'react';
import { Icon } from 'semantic-ui-react';

/**
 * A small mark beside the name of a download whose file a conversion
 * replaced, so the name and type shown, the converted file's, are not taken
 * for what was downloaded. Muted: it is a fact about the row, not a warning.
 *
 * Drawn from the history the downloads list carries (`conversionHistory`);
 * nothing is asked here.
 * @param {object} params
 * @param {object} params.file - The transfer.
 * @returns {React.ReactElement|null} The mark, or nothing for a row never replaced.
 */
const ConvertedMark = ({ file }) => {
  const words = describeReplaced(file);

  if (!words) {
    return null;
  }

  return (
    <Icon
      aria-label={words}
      className="transferlist-converted"
      color="grey"
      name="history"
      title={words}
    />
  );
};

export default ConvertedMark;

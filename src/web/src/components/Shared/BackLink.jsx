import { inDesktopApp } from '../../lib/desktopApp';
import React from 'react';
import { Link } from 'react-router-dom';
import { Icon } from 'semantic-ui-react';

/**
 * Back to the page a sub-page belongs to, such as from one search to the list
 * of them. Only in a desktop app (lib/desktopApp): its window has no back button,
 * where a browser has its own.
 *
 * A link to that page rather than to the previous one, so it goes to the same
 * place however the sub-page was reached (a search opened from Downloads still
 * goes back to Searches). A chevron at the start of the sub-page's header,
 * in front of its title, so it costs no line of its own: where it goes is in
 * its tooltip and its label for a screen reader.
 */
const BackLink = ({ label, to }) => {
  if (!inDesktopApp()) {
    return null;
  }

  return (
    <Link
      aria-label={`Back to ${label}`}
      className="back-link"
      title={`Back to ${label}`}
      to={to}
    >
      <Icon name="chevron left" />
    </Link>
  );
};

export default BackLink;

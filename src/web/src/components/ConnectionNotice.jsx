import { HubStatus } from '../lib/hubSupervisor';
import React from 'react';
import { Button, Icon } from 'semantic-ui-react';

/**
 * What the page says while its connection to the server is down
 * (lib/hubSupervisor): nothing for a short drop, a small hint once it has
 * been down a few seconds, and a plain "lost" with a way to try at once when
 * it stays down. Never in the way: the page under it stays as it was, and is
 * brought up to date when the connection comes back.
 * @param {object} params - The connection's state.
 * @param {Function} params.onRetry - Tries to reconnect now.
 * @param {string} params.status - A HubStatus.
 * @returns {React.ReactNode} The notice, or nothing.
 */
const ConnectionNotice = ({ onRetry, status }) => {
  if (status === HubStatus.reconnecting) {
    return (
      <div
        className="connection-notice"
        role="status"
      >
        <Icon
          loading
          name="sync alternate"
        />
        Reconnecting…
      </div>
    );
  }

  if (status === HubStatus.lost) {
    return (
      <div
        className="connection-notice connection-notice-lost"
        role="alert"
      >
        <Icon
          color="red"
          name="attention"
        />
        Lost connection to cratedig. Retrying…
        <Button
          compact
          onClick={onRetry}
          size="mini"
        >
          Retry now
        </Button>
      </div>
    );
  }

  return null;
};

export default ConnectionNotice;

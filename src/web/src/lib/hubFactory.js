import { hubBaseUrl } from '../config';
import { getToken, isPassthroughEnabled } from './token';
import {
  HubConnectionBuilder,
  JsonHubProtocol,
  LogLevel,
} from '@microsoft/signalr';

// No automatic reconnect: lib/hubSupervisor reconnects, for as long as it
// takes, and can try at once when the page comes back into view.
export const createHubConnection = ({ url }) =>
  new HubConnectionBuilder()
    .withUrl(url, {
      accessTokenFactory: isPassthroughEnabled() ? undefined : getToken,
      withCredentials: true,
    })
    .withHubProtocol(new JsonHubProtocol())
    .configureLogging(LogLevel.Warning)
    .build();

export const createApplicationHubConnection = () =>
  createHubConnection({ url: `${hubBaseUrl}/application` });

export const createLogsHubConnection = () =>
  createHubConnection({ url: `${hubBaseUrl}/logs` });

export const createSearchHubConnection = () =>
  createHubConnection({ url: `${hubBaseUrl}/search` });

export const createMetricsHubConnection = () =>
  createHubConnection({ url: `${hubBaseUrl}/metrics` });

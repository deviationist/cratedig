import { apiBaseUrl } from '../config';
import { logInAgain } from './appLogin';
import { offers } from './desktopShell';
import { clearToken, getToken, isPassthroughEnabled } from './token';
import axios from 'axios';

axios.defaults.baseURL = apiBaseUrl;

const api = axios.create({
  withCredentials: true,
});

api.interceptors.request.use((config) => {
  const token = getToken();

  config.headers['Content-Type'] = 'application/json';

  if (!isPassthroughEnabled() && token) {
    config.headers.Authorization = 'Bearer ' + token;
  }

  return config;
});

/*
 * In a desktop app that logs the page in (lib/appLogin.js), a
 * request the server refuses is sent again, once, with a new login from the
 * app: no reload, and no login form. A request sent with a login the page
 * has replaced since (several were refused at once) is sent again with the
 * one it has now, without asking the app again. The login itself (a wrong
 * password is a 401 too) is left alone.
 */
const refusedInApp = async (error) => {
  const { config } = error.response;
  if (
    config.sentAgain ||
    (config.method === 'post' && config.url === '/session')
  ) {
    throw error;
  }

  const current = getToken();
  const replaced =
    Boolean(current) && config.headers?.Authorization !== 'Bearer ' + current;
  const token = replaced ? current : await logInAgain();
  if (!token) {
    throw error;
  }

  console.debug('received 401 from api route, sent again with a new login');
  return api({ ...config, sentAgain: true });
};

api.interceptors.response.use(
  (response) => {
    return response;
  },
  (error) => {
    // a request that was aborted, or never reached the server, has no
    // response to look at
    if (error.response?.status === 401 && offers('login')) {
      return refusedInApp(error);
    }

    if (
      error.response?.status === 401 &&
      !['/session', '/server', '/application'].includes(
        error.response.config.url,
      )
    ) {
      console.debug('received 401 from api route, logging out');
      clearToken();
      window.location.reload(true);

      return Promise.reject(error);
    } else {
      return Promise.reject(error);
    }
  },
);

export default api;

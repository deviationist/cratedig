import 'react-toastify/dist/ReactToastify.css';
import './App.css';
import { urlBase } from '../config';
import { logInAgain } from '../lib/appLogin';
import { applyUpdate, watchForUpdate } from '../lib/clientUpdate';
import { convertsFiles } from '../lib/conversion';
import {
  inDesktopApp,
  offers,
  openSettings,
  takesFilesToConvert,
} from '../lib/desktopApp';
import {
  createApplicationHubConnection,
  createMetricsHubConnection,
} from '../lib/hubFactory';
import { HubStatus, superviseHub } from '../lib/hubSupervisor';
import { isWide } from '../lib/layout';
import { isStandaloneIos } from '../lib/navigation';
import { installPullToRefresh, isStandalone } from '../lib/pullToRefresh';
import * as relayAPI from '../lib/relay';
import { connect, disconnect } from '../lib/server';
import * as session from '../lib/session';
import { toast } from '../lib/toast';
import { isPassthroughEnabled } from '../lib/token';
import { setLocale } from '../lib/util';
import AppContext from './AppContext';
import AppFooter from './AppFooter';
import AppLogin from './AppLogin';
import Browse from './Browse/Browse';
import Chat from './Chat/Chat';
import UnreadBadge from './Chat/UnreadBadge';
import ConnectionNotice from './ConnectionNotice';
import ConvertFiles from './Conversion/ConvertFiles';
import ConvertPage from './Conversion/ConvertPage';
import Dashboard from './Dashboard/Dashboard';
import { LogOutMenuItem, WideMenuItem } from './LayoutMenuItems';
import LoginForm from './LoginForm';
import MacAppBridge from './MacAppBridge';
import MobileNav from './MobileNav';
import NavFit from './NavFit';
import { OneTaggerMenuItem } from './OneTagger/OneTagger';
import PlayerBar from './Player/PlayerBar';
import { PlayerProvider } from './Player/PlayerContext';
import Rooms from './Rooms/Rooms';
import RoomsUnreadBadge from './Rooms/RoomsUnreadBadge';
import Searches from './Search/Searches';
import ErrorSegment from './Shared/ErrorSegment';
import UnreadProviders from './Shared/UnreadProviders';
import ShareLinks from './ShareLinks/ShareLinks';
import System from './System/System';
import TopBar from './TopBar';
import Transfers from './Transfers/Transfers';
import Users from './Users/Users';
import React, { Component } from 'react';
import { Link, NavLink, Redirect, Route, Switch } from 'react-router-dom';
import { ToastContainer } from 'react-toastify';
import {
  Button,
  Icon,
  Loader,
  Menu,
  Modal,
  Segment,
  Sidebar,
} from 'semantic-ui-react';

/*
 * The two preferences this browser holds about how the app is drawn.
 *
 * Module functions rather than methods so the constructor can seed state from
 * them without depending on when class fields are initialised. That seeding is
 * the point: these used to be read at render only, as defaults for a
 * destructuring of `this.state`, which left `this.state.wide` undefined until
 * something wrote to it -- and the toggler reads `this.state`.
 *
 * Guarded, because localStorage throws outright where site data is blocked and
 * this runs before the first render.
 */
const savedWide = () => {
  try {
    return localStorage.getItem('slskd-wide') === 'true';
  } catch {
    return false;
  }
};

const savedTheme = () => {
  // in a desktop app the theme is the app's appearance (its Settings): the
  // page follows it as the system's, whatever was saved here before
  if (inDesktopApp()) {
    return null;
  }

  try {
    return localStorage.getItem('slskd-theme');
  } catch {
    return null;
  }
};

/**
 * The theme to start in: the saved one, or whatever the system asks for.
 * @returns {string} 'dark' or 'light'.
 */
const preferredTheme = () =>
  savedTheme() ??
  (window.matchMedia('(prefers-color-scheme: dark)').matches
    ? 'dark'
    : 'light');

/**
 * The colour of the dot on the phone layout's More, or null for none.
 *
 * Red while the server is unreachable, since the footer that says so is hidden
 * on a phone; yellow while something under More is asking to be looked at.
 * @param {object} params - The parts of the application's state that can ask.
 * @param {boolean} params.clientUpdate - Whether a newer build of this page is being served.
 * @param {boolean} params.isAgent - Whether this is a relay agent, which has no server of its own.
 * @param {boolean} params.isUpdateAvailable - Whether a newer release is out.
 * @param {boolean} params.pendingReconnect - Whether a reconnect is waiting to happen.
 * @param {boolean} params.pendingRestart - Whether a restart is waiting to happen.
 * @param {boolean} params.pendingShareRescan - Whether the shares want rescanning.
 * @param {object} params.server - The server's state.
 * @returns {string|null} 'red', 'yellow' or null.
 */
const navAlertOf = ({
  clientUpdate,
  isAgent,
  isUpdateAvailable,
  pendingReconnect,
  pendingRestart,
  pendingShareRescan,
  server,
}) => {
  if (!isAgent && !server?.isConnected) {
    return 'red';
  }

  return pendingReconnect ||
    pendingRestart ||
    pendingShareRescan ||
    isUpdateAvailable ||
    clientUpdate
    ? 'yellow'
    : null;
};

// how long the loader waits for the hub's first state and options before
// drawing the page without them: long enough for a slow link, short enough
// that a server that never sends them does not hold the page hostage
const FIRST_PUSH_TIMEOUT = 3_000;

/*
 * The offer to load a new build, as a toast that stays until answered. Later
 * only closes it: the menu keeps an Update item, and More its dot, for as long
 * as this page is the old build.
 */
const UpdatePrompt = ({ closeToast }) => (
  <div className="client-update-prompt">
    <div>A new version of cratedig has been deployed.</div>
    <div className="client-update-prompt-actions">
      <Button
        compact
        onClick={closeToast}
        size="small"
      >
        Later
      </Button>
      <Button
        compact
        onClick={applyUpdate}
        primary
        size="small"
      >
        Update
      </Button>
    </div>
  </div>
);

const initialState = {
  applicationOptions: {},
  applicationState: {},
  error: false,
  hubStatus: HubStatus.stopped,
  initialized: false,
  login: {
    error: undefined,
    pending: false,
  },
  transferMetrics: {},
};

const ModeSpecificConnectButton = ({
  connectionWatchdog,
  controller = {},
  mode,
  pendingReconnect,
  server,
  user,
}) => {
  if (mode === 'Agent') {
    const isConnected = controller?.state === 'Connected';
    const isTransitioning = ['Connecting', 'Reconnecting'].includes(
      controller?.state,
    );

    return (
      <Menu.Item
        onClick={() =>
          isConnected ? relayAPI.disconnect() : relayAPI.connect()
        }
      >
        <Icon.Group className="menu-icon-group">
          <Icon
            color={
              controller?.state === 'Connected'
                ? 'green'
                : isTransitioning
                  ? 'yellow'
                  : 'grey'
            }
            name="plug"
          />
          {!isConnected && (
            <Icon
              className="menu-icon-no-shadow"
              color="red"
              corner="bottom right"
              name="close"
            />
          )}
        </Icon.Group>
        Controller {controller?.state}
      </Menu.Item>
    );
  } else {
    if (server?.isConnected) {
      return (
        <Menu.Item onClick={() => disconnect()}>
          <Icon.Group className="menu-icon-group">
            <Icon
              color={pendingReconnect ? 'yellow' : 'green'}
              name="plug"
            />
            {user?.privileges?.isPrivileged && (
              <Icon
                className="menu-icon-no-shadow"
                color="yellow"
                corner
                name="star"
              />
            )}
          </Icon.Group>
          Connected
        </Menu.Item>
      );
    }

    // the server is disconnected, and we need to give the user some information about what the client is doing
    // options are:
    // - nothing. the client was manually disconnected, kicked off by another login, etc., and we're not trying to connect
    // - actively trying to make a connection to the server
    // - still trying to connect, but waiting for the next connection attempt
    let icon = 'close';
    let color = 'red';

    if (connectionWatchdog?.isAttemptingConnection) {
      icon = 'clock';
      color = 'yellow';
    }

    if (server?.isConnecting || server?.isLoggingIn) {
      icon = 'sync alternate loading';
      color = 'green';
    }

    return (
      <Menu.Item onClick={() => connect()}>
        <Icon.Group className="menu-icon-group">
          <Icon
            color="grey"
            name="plug"
          />
          <Icon
            className="menu-icon-no-shadow"
            color={color}
            corner="bottom right"
            name={icon}
          />
        </Icon.Group>
        Disconnected
      </Menu.Item>
    );
  }
};

class App extends Component {
  constructor(props) {
    super(props);

    /*
       Seeded with the preferences rather than leaving them undefined until
       something writes to them: `toggleWide` derives the next value from the
       current one, and `!undefined` is `true` whatever the current one is.
       Reloading while wide therefore took two clicks to narrow -- the first
       set wide to what it already was.
    */
    this.state = {
      ...initialState,
      clientUpdate: false,
      navOpen: false,
      theme: preferredTheme(),
      wide: savedWide(),
    };
    this.hubConnections = {};
  }

  componentDidMount() {
    /*
      Hand the toast API to whatever else is on this page.

      A deployment may inject scripts into this page through a reverse proxy,
      and they live outside this repo. They cannot import from the bundle, so
      until now they built their
      own nodes wearing `Toastify__toast` classes and appended them to the
      container. That imitation works and is wrong in every detail that is not
      visible in a screenshot: no progress bar, no pause on hover, its own
      timer, and a guessed container position that put it bottom-right while
      this app puts its own bottom-centre.

      One property rather than the module: a script reaching into React's
      internals to find this would break on any upgrade, and the alternative
      -- leaving it to keep guessing -- has already produced two toasts that
      behave differently in the same corner.
    */
    window.slskdToast = toast;

    if (savedTheme() == null) {
      window
        .matchMedia('(prefers-color-scheme: dark)')
        .addEventListener(
          'change',
          (event) => event.matches && this.setState({ theme: 'dark' }),
        );
      window
        .matchMedia('(prefers-color-scheme: light)')
        .addEventListener(
          'change',
          (event) => event.matches && this.setState({ theme: 'light' }),
        );
    }

    this.updateWatch = watchForUpdate(this.handleClientUpdate);

    // the installed app only: a browser tab has a pull-to-refresh of its own
    if (isStandalone()) {
      this.removePullToRefresh = installPullToRefresh();
    }

    this.init();
  }

  componentWillUnmount() {
    this.updateWatch?.stop();
    this.removePullToRefresh?.();
  }

  /*
   * A deploy is noticed by this page rather than pushed to it: the server's
   * index.html names a different bundle from the one running here (see
   * lib/clientUpdate). Asked once; the answer is not remembered, because the
   * next load is the new build and the question no longer arises.
   */
  handleClientUpdate = () => {
    this.setState({ clientUpdate: true });
    toast(<UpdatePrompt />, {
      autoClose: false,
      closeOnClick: false,
      toastId: 'client-update',
    });
  };

  init = async () => {
    this.setState({ initialized: false }, async () => {
      try {
        const securityEnabled = await session.getSecurityEnabled();

        if (!securityEnabled) {
          console.debug('application security is not enabled, per api call');
          session.enablePassthrough();
        }

        if (await session.check()) {
          const appHub = createApplicationHubConnection();

          // The menu is drawn from these, and they come over the hub, pushed
          // once it is connected -- so a page drawn as soon as it connects is
          // drawn without them, and redrawn a moment later with whatever they
          // add: Shared appeared after the rest, pushing everything beside it
          // along. The loader stays up until both have arrived, which is a
          // matter of milliseconds, or for FIRST_PUSH_TIMEOUT if they do not.
          let stateArrived;
          let optionsArrived;
          const firstPush = Promise.all([
            new Promise((resolve) => {
              stateArrived = resolve;
            }),
            new Promise((resolve) => {
              optionsArrived = resolve;
            }),
          ]);

          appHub.on('state', (state) => {
            this.setState({ applicationState: state });
            stateArrived();
          });

          appHub.on('options', (options) => {
            // before the setState, so the render it triggers already formats
            // in the configured locale rather than one render behind it
            setLocale(options?.web?.locale);
            this.setState({ applicationOptions: options });
            optionsArrived();
          });

          /*
            A dropped connection is reconnected by the supervisor, for as long
            as it takes, with the page left as it is: the server sends state
            and options again to the new connection, which brings the page up
            to date. Only the notice says anything, and only once it has been
            down a while (ConnectionNotice). A failed try asks the server
            whether the page's login still holds -- which, in an app that logs
            the page in, gets a new one from the app (lib/api) -- and a server
            that says no ends it here, at sign-in.
          */
          const appSupervisor = superviseHub(appHub, {
            checkSession: session.check,
            onReconnected: () => {
              // a deploy restarts slskd, so coming back is when to look
              this.updateWatch?.check();
            },
            onStatus: (hubStatus) => {
              // not for a hub this page has replaced with another
              if (this.hubConnections.appHub === appSupervisor) {
                this.setState({ hubStatus });
              }
            },
            onUnauthorized: () => {
              if (this.hubConnections.appHub === appSupervisor) {
                this.stopHubs();
                this.setState({ hubStatus: HubStatus.stopped });
              }
            },
          });

          const previous = this.hubConnections.appHub;
          this.hubConnections.appHub = appSupervisor;
          await previous?.stop();
          await appSupervisor.start();

          await Promise.race([
            firstPush,
            new Promise((resolve) => {
              setTimeout(resolve, FIRST_PUSH_TIMEOUT);
            }),
          ]);

          const metricsHub = createMetricsHubConnection();

          metricsHub.on('Update', (metrics) => {
            this.setState({ transferMetrics: metrics });
          });

          // reconnected the same way, silently: the application hub's notice
          // speaks for the connection, and its login check for the login
          const metricsSupervisor = superviseHub(metricsHub);

          await this.hubConnections.metricsHub?.stop();
          this.hubConnections.metricsHub = metricsSupervisor;
          await metricsSupervisor.start();
        }

        const stored = savedTheme();

        if (stored != null) {
          this.setState({ theme: stored });
        }

        this.setState({
          error: false,
        });
      } catch (error) {
        console.error(error);
        this.setState({ error: true });
      } finally {
        this.setState({ initialized: true });
      }
    });
  };

  toggleWide = () => {
    this.setState((state) => {
      const wide = !state.wide;

      try {
        localStorage.setItem('slskd-wide', String(wide));
      } catch {
        // a preference that cannot be saved is still a preference for this tab
      }

      return { wide };
    });
  };

  // the phone layout's full menu; see MobileNav. Never remembered: a menu
  // that reopens itself on a reload is in the way of the page it covers
  handleNavToggle = () =>
    this.setState((state) => ({ navOpen: !state.navOpen }));

  handleNavClose = () =>
    this.state.navOpen && this.setState({ navOpen: false });

  toggleTheme = () => {
    this.setState((state) => {
      const newTheme = state.theme === 'dark' ? 'light' : 'dark';
      localStorage.setItem('slskd-theme', newTheme);
      return { theme: newTheme };
    });
  };

  handleLogin = (username, password, rememberMe) => {
    this.setState(
      (previousState) => ({
        login: { ...previousState.login, error: undefined, pending: true },
      }),
      async () => {
        try {
          await session.login({ password, rememberMe, username });
          this.setState(
            (previousState) => ({
              login: { ...previousState.login, error: false, pending: false },
            }),
            () => this.init(),
          );
        } catch (error) {
          this.setState((previousState) => ({
            login: { ...previousState.login, error, pending: false },
          }));
        }
      },
    );
  };

  // stops the hubs' connections, and their reconnecting
  stopHubs = () => {
    const { appHub, metricsHub } = this.hubConnections ?? {};
    this.hubConnections = {};
    appHub?.stop();
    metricsHub?.stop();
  };

  // the notice's Retry now: both hubs, as both went down together
  handleRetryConnection = () => {
    const { appHub, metricsHub } = this.hubConnections ?? {};
    appHub?.retryNow();
    metricsHub?.retryNow();
  };

  logout = () => {
    session.logout();
    this.stopHubs();

    this.setState({
      hubStatus: HubStatus.stopped,
      login: { ...initialState.login },
    });
  };

  handleLoggedIn = () => this.init();

  // in an app that logs the page in, the login is the app's to give: never
  // the form, whose username and password the user was never told
  renderLogin = (login) =>
    offers('login') ? (
      <AppLogin
        logIn={logInAgain}
        onLoggedIn={this.handleLoggedIn}
      />
    ) : (
      <LoginForm
        error={login.error}
        initialized={login.initialized}
        loading={login.pending}
        onLoginAttempt={this.handleLogin}
      />
    );

  withTokenCheck = (component) => {
    session.check(); // async, runs in the background
    return { ...component };
  };

  render() {
    const {
      applicationOptions = {},
      applicationState = {},
      clientUpdate,
      error,
      hubStatus,
      initialized,
      login,
      navOpen,
      theme,
      transferMetrics = {},
      wide,
    } = this.state;
    const {
      connectionWatchdog = {},
      pendingReconnect,
      pendingRestart,
      relay = {},
      server,
      shares = {},
      user,
      version = {},
    } = applicationState;
    const { current, isUpdateAvailable, latest } = version;
    const { scanPending: pendingShareRescan } = shares;

    const { controller, mode } = relay;

    if (!initialized) {
      return (
        <Loader
          active
          size="big"
        />
      );
    }

    // the page could not start: a connection that drops once started is
    // reconnected under the page instead (ConnectionNotice)
    if (error) {
      return (
        <ErrorSegment
          caption={
            <>
              <span>Lost connection to cratedig</span>
              <br />
              <span>Refresh to reconnect</span>
            </>
          }
          icon="attention"
          suppressPrefix
        />
      );
    }

    if (!session.isLoggedIn() && !isPassthroughEnabled()) {
      return this.renderLogin(login);
    }

    const isAgent = mode === 'Agent';

    if (theme === 'dark') {
      document.documentElement.classList.add(theme);
    } else {
      document.documentElement.classList.remove('dark');
    }

    // on the root rather than on each container, because the width is capped
    // in three places -- the view, the search container and the show-more
    // button -- and they have to widen together or the page goes ragged
    document.documentElement.classList.toggle(
      'wide',
      isWide(applicationOptions, wide),
    );

    // the same, for the phone layout's menu: the menu and the bar that opens
    // it are in different parts of the tree, and the menu is restyled by
    // App.css rather than re-rendered, so a class on the root is the one
    // thing both can see
    document.documentElement.classList.toggle('nav-open', navOpen);

    return (
      // the player wraps the app rather than one page, so a track keeps playing
      // across a navigation: the answer to "what was that" is often elsewhere
      <PlayerProvider
        enabled={!isAgent}
        originals={applicationOptions?.player?.originals}
      >
        {/* what is unread in chat and in rooms, from the server's pushed
            state, for the menu's badges and the pages alike */}
        <UnreadProviders
          chat={applicationState.conversations}
          rooms={applicationState.roomsUnread}
        >
          <Sidebar.Pushable
            as={Segment}
            className="app"
          >
            <Sidebar
              animation="overlay"
              as={Menu}
              className="navigation"
              direction="top"
              horizontal="true"
              icon="labeled"
              inverted
              // on a phone this is the panel More opens, and a choice made in it
              // is the end of wanting it open; elsewhere the menu is never open
              // and this does nothing
              onClick={this.handleNavClose}
              visible
              width="thin"
            >
              {isAgent ? (
                <Menu.Item>
                  <Icon name="detective" />
                  Agent Mode
                </Menu.Item>
              ) : (
                <>
                  <NavLink to={`${urlBase}/dashboard`}>
                    <Menu.Item>
                      <Icon name="chart bar" />
                      Dashboard
                    </Menu.Item>
                  </NavLink>
                  <NavLink to={`${urlBase}/searches`}>
                    <Menu.Item>
                      <Icon name="search" />
                      Search
                    </Menu.Item>
                  </NavLink>
                  <NavLink to={`${urlBase}/downloads`}>
                    <Menu.Item>
                      <Icon name="download" />
                      Downloads
                    </Menu.Item>
                  </NavLink>
                  <NavLink to={`${urlBase}/uploads`}>
                    <Menu.Item>
                      <Icon name="upload" />
                      Uploads
                    </Menu.Item>
                  </NavLink>
                  {/* the app's files that are not downloads */}
                  {takesFilesToConvert() &&
                    convertsFiles(applicationOptions) && (
                      <NavLink to={`${urlBase}/convert`}>
                        <Menu.Item>
                          <Icon name="exchange" />
                          Convert
                        </Menu.Item>
                      </NavLink>
                    )}
                  {applicationOptions?.transfers?.shareLinks?.enabled && (
                    <NavLink to={`${urlBase}/shared`}>
                      <Menu.Item>
                        <Icon name="share alternate" />
                        Shared
                      </Menu.Item>
                    </NavLink>
                  )}
                  <NavLink to={`${urlBase}/rooms`}>
                    <Menu.Item>
                      <Icon name="comments" />
                      Rooms
                      <RoomsUnreadBadge />
                    </Menu.Item>
                  </NavLink>
                  <NavLink to={`${urlBase}/chat`}>
                    <Menu.Item>
                      <Icon name="comment" />
                      Chat
                      <UnreadBadge />
                    </Menu.Item>
                  </NavLink>
                  <NavLink to={`${urlBase}/users`}>
                    <Menu.Item>
                      <Icon name="users" />
                      Users
                    </Menu.Item>
                  </NavLink>
                  <NavLink to={`${urlBase}/browse`}>
                    <Menu.Item>
                      <Icon name="folder open" />
                      Browse
                    </Menu.Item>
                  </NavLink>
                </>
              )}
              <Menu
                className="right"
                inverted
              >
                {!inDesktopApp() && (
                  <Menu.Item onClick={() => this.toggleTheme()}>
                    <Icon name="theme" />
                    Theme
                  </Menu.Item>
                )}
                <WideMenuItem
                  onToggle={() => this.toggleWide()}
                  options={applicationOptions}
                  wide={wide}
                />
                <ModeSpecificConnectButton
                  connectionWatchdog={connectionWatchdog}
                  controller={controller}
                  mode={mode}
                  pendingReconnect={pendingReconnect}
                  server={server}
                  user={user}
                />
                {(pendingReconnect || pendingRestart || pendingShareRescan) && (
                  <Menu.Item position="right">
                    <Icon.Group className="menu-icon-group">
                      <Link to={`${urlBase}/system/info`}>
                        <Icon
                          color="yellow"
                          name="exclamation circle"
                        />
                      </Link>
                    </Icon.Group>
                    Pending Action
                  </Menu.Item>
                )}
                {isUpdateAvailable && (
                  <Modal
                    centered
                    closeIcon
                    size="mini"
                    trigger={
                      <Menu.Item position="right">
                        <Icon.Group className="menu-icon-group">
                          <Icon
                            color="yellow"
                            name="bullhorn"
                          />
                        </Icon.Group>
                        New Version!
                      </Menu.Item>
                    }
                  >
                    <Modal.Header>New Version!</Modal.Header>
                    <Modal.Content>
                      <p>
                        You are currently running version{' '}
                        <strong>{current}</strong> while version{' '}
                        <strong>{latest}</strong> is available.
                      </p>
                    </Modal.Content>
                    <Modal.Actions>
                      <Button
                        fluid
                        href="https://github.com/deviationist/cratedig/releases"
                        primary
                        style={{ marginLeft: 0 }}
                      >
                        See Release Notes
                      </Button>
                    </Modal.Actions>
                  </Modal>
                )}
                {clientUpdate && (
                  <Menu.Item
                    onClick={applyUpdate}
                    title="A new version has been deployed; load it"
                  >
                    <Icon
                      color="green"
                      name="arrow alternate circle up"
                    />
                    Update
                  </Menu.Item>
                )}
                <OneTaggerMenuItem options={applicationOptions} />
                {offers('openSettings') ? (
                  // the app's own Settings, which leads on to this System page
                  // as Advanced
                  <Menu.Item onClick={openSettings}>
                    <Icon name="cogs" />
                    Settings
                  </Menu.Item>
                ) : (
                  <NavLink to={`${urlBase}/system`}>
                    <Menu.Item>
                      <Icon name="cogs" />
                      System
                    </Menu.Item>
                  </NavLink>
                )}
                <LogOutMenuItem
                  onLogOut={() => this.logout()}
                  options={applicationOptions}
                />
              </Menu>
            </Sidebar>
            {/* the desktop menu, closer together or icons alone when its
                items do not fit the window: see lib/navFit */}
            <NavFit />
            {/* the desktop app's Go menu: the sections, and opening one */}
            <MacAppBridge options={applicationOptions} />
            {/* the desktop app's files that are not downloads, to convert */}
            <ConvertFiles options={applicationOptions} />
            <Sidebar.Pusher className="app-content">
              <div className="app-content-body">
                <AppContext.Provider
                  // eslint-disable-next-line no-warning-comments
                  // TODO: needs useMemo, but class component. yolo for now.
                  // eslint-disable-next-line react/jsx-no-constructed-context-values
                  value={{
                    options: applicationOptions,
                    state: applicationState,
                  }}
                >
                  {isAgent ? (
                    <Switch>
                      <Route
                        path={`${urlBase}/system/:tab?`}
                        render={(props) =>
                          this.withTokenCheck(
                            <System
                              {...props}
                              options={applicationOptions}
                              state={applicationState}
                            />,
                          )
                        }
                      />
                      <Redirect
                        from="*"
                        to={`${urlBase}/system`}
                      />
                    </Switch>
                  ) : (
                    <Switch>
                      <Route
                        path={`${urlBase}/dashboard`}
                        render={(props) =>
                          this.withTokenCheck(
                            <div className="view">
                              <Dashboard
                                server={applicationState.server}
                                {...props}
                              />
                            </div>,
                          )
                        }
                      />
                      <Route
                        path={`${urlBase}/searches/:id?`}
                        render={(props) =>
                          this.withTokenCheck(
                            <div className="view">
                              <Searches
                                server={applicationState.server}
                                {...props}
                              />
                            </div>,
                          )
                        }
                      />
                      <Route
                        // the username is in the route, so a user's files can be
                        // linked to -- from a search result, or from anywhere
                        // else holding a name. optional, because the page is
                        // also reached from the menu with nobody in mind yet
                        path={`${urlBase}/browse/:username?`}
                        render={(props) =>
                          this.withTokenCheck(<Browse {...props} />)
                        }
                      />
                      <Route
                        // the username is in the route, so a user can be linked
                        // to -- from the User column of either table, or from
                        // anywhere else. optional, because the page is also
                        // reached from the menu with nobody in mind yet
                        path={`${urlBase}/users/:username?`}
                        render={(props) =>
                          this.withTokenCheck(<Users {...props} />)
                        }
                      />
                      <Route
                        path={`${urlBase}/chat`}
                        render={(props) =>
                          this.withTokenCheck(
                            <Chat
                              {...props}
                              state={applicationState}
                            />,
                          )
                        }
                      />
                      <Route
                        path={`${urlBase}/rooms`}
                        render={(props) =>
                          this.withTokenCheck(<Rooms {...props} />)
                        }
                      />
                      <Route
                        path={`${urlBase}/uploads`}
                        render={(props) =>
                          this.withTokenCheck(
                            <div className="view">
                              <Transfers
                                {...props}
                                direction="upload"
                              />
                            </div>,
                          )
                        }
                      />
                      <Route
                        path={`${urlBase}/shared`}
                        render={(props) =>
                          this.withTokenCheck(
                            <div className="view">
                              <ShareLinks {...props} />
                            </div>,
                          )
                        }
                      />
                      <Route
                        path={`${urlBase}/convert/:tab?`}
                        render={(props) =>
                          this.withTokenCheck(
                            <div className="view">
                              <ConvertPage
                                {...props}
                                options={applicationOptions}
                              />
                            </div>,
                          )
                        }
                      />
                      <Route
                        path={`${urlBase}/downloads`}
                        render={(props) =>
                          this.withTokenCheck(
                            <div className="view">
                              <Transfers
                                {...props}
                                direction="download"
                                server={applicationState.server}
                              />
                            </div>,
                          )
                        }
                      />
                      <Route
                        path={`${urlBase}/system/:tab?`}
                        render={(props) =>
                          this.withTokenCheck(
                            <System
                              {...props}
                              options={applicationOptions}
                              state={applicationState}
                              theme={theme}
                            />,
                          )
                        }
                      />
                      <Redirect
                        from="*"
                        to={`${urlBase}/dashboard`}
                      />
                    </Switch>
                  )}
                </AppContext.Provider>
              </div>
            </Sidebar.Pusher>
          </Sidebar.Pushable>
          {isStandaloneIos() && <TopBar onNavigate={this.handleNavClose} />}
          <MobileNav
            agent={isAgent}
            alert={navAlertOf({
              clientUpdate,
              isAgent,
              isUpdateAvailable,
              pendingReconnect,
              pendingRestart,
              pendingShareRescan,
              server,
            })}
            onClose={this.handleNavClose}
            onToggle={this.handleNavToggle}
            open={navOpen}
          />
          <PlayerBar />
          <AppFooter
            server={server}
            transferMetrics={transferMetrics}
            user={user}
            version={version}
          />
          <ConnectionNotice
            onRetry={this.handleRetryConnection}
            status={hubStatus}
          />
          <ToastContainer
            autoClose={5_000}
            closeOnClick
            draggable={false}
            hideProgressBar={false}
            newestOnTop
            pauseOnFocusLoss
            pauseOnHover
            position="bottom-center"
            rtl={false}
          />
        </UnreadProviders>
      </PlayerProvider>
    );
  }
}

export default App;

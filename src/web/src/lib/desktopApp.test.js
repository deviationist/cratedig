import {
  canShowInFinder,
  hasFileToShow,
  listenForSections,
  logOut,
  offerSections,
  openSettings,
  restartServer,
  sections,
  showInFinder,
} from './desktopApp';

const finished = {
  direction: 'Download',
  localFilename: '/Users/me/Downloads/cratedig/Album/01 Track.flac',
  state: 'Completed, Succeeded',
};

const paths = (options) => sections(options).map(({ path }) => path);

describe('desktopApp', () => {
  afterEach(() => {
    delete window.webkit;
  });

  it('offers Show in Finder only inside the Mac app', () => {
    expect(canShowInFinder()).toBe(false);

    window.webkit = {
      messageHandlers: { cratedig: { postMessage: jest.fn() } },
    };
    expect(canShowInFinder()).toBe(true);
  });

  it('asks the app to show the file', () => {
    const postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };

    showInFinder(finished.localFilename);

    expect(postMessage).toHaveBeenCalledWith({
      action: 'showInFinder',
      path: finished.localFilename,
    });
  });

  it('does nothing in a browser', () => {
    expect(() => showInFinder('/x')).not.toThrow();
  });

  it('has a file to show for a finished download whose file was recorded', () => {
    expect(hasFileToShow(finished)).toBe(true);
    expect(hasFileToShow({ ...finished, localFilename: null })).toBe(false);
    expect(hasFileToShow({ ...finished, state: 'InProgress' })).toBe(false);
    expect(hasFileToShow({ ...finished, direction: 'Upload' })).toBe(false);
  });

  it('lists the sections of the menu in its order, Shared only with share links', () => {
    expect(paths({})).toEqual([
      '/dashboard',
      '/searches',
      '/downloads',
      '/uploads',
      '/rooms',
      '/chat',
      '/users',
      '/browse',
      '/system',
    ]);
    expect(paths({ transfers: { shareLinks: { enabled: true } } })).toContain(
      '/shared',
    );
  });

  it('tells the app the sections', () => {
    const postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };

    offerSections([{ path: '/downloads', title: 'Downloads' }]);

    expect(postMessage).toHaveBeenCalledWith({
      action: 'sections',
      items: [{ path: '/downloads', title: 'Downloads' }],
    });
  });

  it('opens a section the app asks for, and only a path of its own', () => {
    const go = jest.fn();
    const stop = listenForSections(go);

    window.cratedigGo('/downloads');
    window.cratedigGo('https://example.com/');
    window.cratedigGo('/../etc');
    window.cratedigGo(42);

    expect(go.mock.calls).toEqual([['/downloads']]);

    stop();
    expect(window.cratedigGo).toBeUndefined();
  });

  it('asks the app for its Settings, to log out, and to restart its server', () => {
    const postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };

    openSettings();
    logOut();
    restartServer();

    expect(postMessage.mock.calls).toEqual([
      [{ action: 'openSettings' }],
      [{ action: 'logOut' }],
      [{ action: 'restartServer' }],
    ]);
  });

  it('calls the System page Advanced in the Go menu', () => {
    expect(sections({}).at(-1)).toEqual({ path: '/system', title: 'Advanced' });
  });
});

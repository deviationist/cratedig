import { canShowInFinder, hasFileToShow, showInFinder } from './desktopApp';

const finished = {
  direction: 'Download',
  localFilename: '/Users/me/Downloads/cratedig/Album/01 Track.flac',
  state: 'Completed, Succeeded',
};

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
});

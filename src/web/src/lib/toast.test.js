import { conversionsEndedNote, listenForNotifications } from './desktopApp';
import { toast } from './toast';
import { toast as shown } from 'react-toastify';

jest.mock('react-toastify', () => {
  const raise = jest.fn(() => 'shown');
  return {
    toast: Object.assign(raise, {
      dismiss: jest.fn(),
      error: jest.fn(() => 'shown'),
      info: jest.fn(() => 'shown'),
      success: jest.fn(() => 'shown'),
      warning: jest.fn(() => 'shown'),
    }),
  };
});

describe('toast', () => {
  let postMessage;
  let stopListening;
  let focused;

  // the page in the Mac app, told by the app whether notifications are allowed
  const inApp = ({ allowed }) => {
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    stopListening = listenForNotifications();
    window.cratedigNotifications(allowed);
  };

  const notes = () =>
    postMessage.mock.calls
      .map(([message]) => message)
      .filter((message) => message.action !== 'notifications');

  beforeEach(() => {
    jest.useFakeTimers();
    postMessage = jest.fn();
    focused = true;
    jest.spyOn(document, 'hasFocus').mockImplementation(() => focused);
    for (const raise of [
      shown,
      shown.error,
      shown.info,
      shown.success,
      shown.warning,
      shown.dismiss,
    ]) {
      raise.mockClear();
    }
  });

  afterEach(() => {
    stopListening?.();
    stopListening = undefined;
    delete window.webkit;
    jest.restoreAllMocks();
    jest.useRealTimers();
  });

  it('is a toast in a browser, focused or not', () => {
    focused = false;

    toast.error('The disk is full');

    expect(shown.error).toHaveBeenCalledWith('The disk is full');
    expect(postMessage).not.toHaveBeenCalled();
  });

  it('asks the app whether notifications are allowed', () => {
    inApp({ allowed: false });

    expect(postMessage).toHaveBeenCalledWith({ action: 'notifications' });
  });

  it('is a toast in the app while the window is in focus', () => {
    inApp({ allowed: true });

    toast.success('Link copied');

    expect(shown.success).toHaveBeenCalledWith('Link copied');
    expect(notes()).toEqual([]);
  });

  it('is a notification, and no toast, while the window is not in focus and notifications are allowed', () => {
    inApp({ allowed: true });
    focused = false;

    const id = toast.error('The disk is full');

    expect(notes()).toEqual([
      { action: 'notify', id, kind: 'error', text: 'The disk is full' },
    ]);

    window.cratedigNotified(id, true);
    jest.runAllTimers();

    expect(shown.error).not.toHaveBeenCalled();
  });

  it('is a toast after all when the app did not send it', () => {
    inApp({ allowed: true });
    focused = false;

    const id = toast.warning('Two files were refused', { autoClose: 9_000 });
    window.cratedigNotified(id, false);

    expect(shown.warning).toHaveBeenCalledWith('Two files were refused', {
      autoClose: 9_000,
      toastId: id,
    });
  });

  it('is a toast after all when the app does not answer', () => {
    inApp({ allowed: true });
    focused = false;

    toast.error('The disk is full');

    expect(shown.error).not.toHaveBeenCalled();

    jest.advanceTimersByTime(5_000);

    expect(shown.error).toHaveBeenCalledTimes(1);
  });

  it('is a toast while the window is not in focus and notifications are not allowed', () => {
    inApp({ allowed: false });
    focused = false;

    toast.error('The disk is full');

    expect(shown.error).toHaveBeenCalledWith('The disk is full');
    expect(notes()).toEqual([]);
  });

  it('is a toast when the app has not said whether they are allowed', () => {
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    focused = false;

    toast.error('The disk is full');

    expect(shown.error).toHaveBeenCalledWith('The disk is full');
    expect(postMessage).not.toHaveBeenCalled();
  });

  it('stays a toast when it is more than words, or asked to', () => {
    inApp({ allowed: true });
    focused = false;

    toast.info({ type: 'span' });
    toast.error('Failed to connect', { notify: false });

    expect(shown.info).toHaveBeenCalledTimes(1);
    expect(shown.error).toHaveBeenCalledWith('Failed to connect');
    expect(notes()).toEqual([]);
  });

  it('sends a notification of its own in place of the toast', () => {
    inApp({ allowed: true });
    focused = false;
    const notification = conversionsEndedNote({ converted: 4, failed: 0 });

    const id = toast.success('Converted 4 files', { notification });

    expect(notes()).toEqual([
      { action: 'conversionsEnded', converted: 4, failed: 0, id },
    ]);
    expect(shown.success).not.toHaveBeenCalled();
  });

  it('tells the app of a notification of its own as the toast shows', () => {
    inApp({ allowed: false });
    focused = false;
    const notification = conversionsEndedNote({ converted: 3, failed: 1 });

    toast.warning('Converted 3 of 4, 1 failed', { notification });

    expect(shown.warning).toHaveBeenCalledWith('Converted 3 of 4, 1 failed');
    expect(notes()).toEqual([
      { action: 'conversionsEnded', converted: 3, failed: 1 },
    ]);
  });

  it('shows nothing for a toast dismissed while the app was asked', () => {
    inApp({ allowed: true });
    focused = false;

    const id = toast.error('The disk is full');
    toast.dismiss(id);
    window.cratedigNotified(id, false);
    jest.runAllTimers();

    expect(shown.error).not.toHaveBeenCalled();
    expect(shown.dismiss).toHaveBeenCalledWith(id);
  });
});

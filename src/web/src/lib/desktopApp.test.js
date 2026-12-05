import {
  canShowInFinder,
  fileDragProps,
  focusWhenThere,
  hasFileToShow,
  isHeaderItem,
  isHeaderSpace,
  listenForFileDrags,
  listenForFind,
  listenForSections,
  listenForWindowHeader,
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

const mouse = (type, target, init = {}) => {
  const event = new MouseEvent(type, {
    bubbles: true,
    button: 0,
    buttons: type === 'mouseup' || type === 'click' ? 0 : 1,
    cancelable: true,
    detail: 1,
    ...init,
  });
  target.dispatchEvent(event);
  return event;
};

const press = (target, detail = 1) =>
  target.dispatchEvent(
    new MouseEvent('mousedown', {
      bubbles: true,
      button: 0,
      cancelable: true,
      detail,
    }),
  );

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

describe("the menu as the Mac app's title bar", () => {
  let header;
  let item;
  let space;
  let postMessage;
  let stop;

  beforeEach(() => {
    document.body.innerHTML = `
      <div class="ui sidebar navigation">
        <a href="/searches"><div class="item"><i class="icon"></i>Search</div></a>
        <div class="right menu"><span class="gap"></span></div>
      </div>`;
    header = document.querySelector('.navigation');
    item = header.querySelector('.item .icon');
    space = header.querySelector('.gap');
    postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    document.documentElement.classList.add('cratedig-header');
  });

  afterEach(() => {
    stop?.();
    stop = undefined;
    document.documentElement.classList.remove('cratedig-header');
    document.body.innerHTML = '';
    delete window.webkit;
  });

  const windowMessages = () =>
    postMessage.mock.calls
      .map(([message]) => message)
      .filter((message) => message.op !== 'header');

  it("tells empty space from the menu's own controls", () => {
    expect(isHeaderSpace(space, header)).toBe(true);
    expect(isHeaderSpace(header, header)).toBe(true);
    expect(isHeaderSpace(item, header)).toBe(false);
    expect(isHeaderSpace(document.body, header)).toBe(false);
  });

  it("reports the menu's height at once", () => {
    stop = listenForWindowHeader(header);

    expect(postMessage).toHaveBeenCalledWith({
      action: 'window',
      height: 0,
      op: 'header',
    });
  });

  it('hands a press on empty space to the window, and keeps it from the page', () => {
    stop = listenForWindowHeader(header);
    const event = new MouseEvent('mousedown', {
      bubbles: true,
      button: 0,
      cancelable: true,
      detail: 1,
    });
    space.dispatchEvent(event);

    expect(windowMessages()).toEqual([{ action: 'window', op: 'drag' }]);
    expect(event.defaultPrevented).toBe(true);
  });

  it('leaves a press on an item to the page', () => {
    stop = listenForWindowHeader(header);
    press(item);

    expect(windowMessages()).toEqual([]);
  });

  describe('a press on an item', () => {
    let link;
    let navigate;

    beforeEach(() => {
      link = header.querySelector('a');
      // the page's own handling of the click, as React's at the document
      navigate = jest.fn();
      document.addEventListener('click', navigate);
    });

    afterEach(() => {
      document.removeEventListener('click', navigate);
    });

    it('is an item, not empty space, and a field is neither', () => {
      header.insertAdjacentHTML(
        'beforeend',
        '<input class="field" /><div class="ui dropdown item"><span class="text">x</span></div>',
      );

      expect(isHeaderItem(item, header)).toBe(true);
      expect(isHeaderItem(link, header)).toBe(true);
      expect(isHeaderItem(space, header)).toBe(false);
      expect(isHeaderItem(header.querySelector('.field'), header)).toBe(false);
      expect(
        isHeaderItem(header.querySelector('.dropdown .text'), header),
      ).toBe(false);
      expect(isHeaderItem(document.body, header)).toBe(false);
    });

    it('that moves while held moves the window, and is not a click', () => {
      stop = listenForWindowHeader(header);
      const down = mouse('mousedown', item, { clientX: 10, clientY: 10 });

      // no drag of the link's own, no selection
      expect(down.defaultPrevented).toBe(true);

      mouse('mousemove', item, { clientX: 12, clientY: 11 });

      expect(windowMessages()).toEqual([]);

      mouse('mousemove', item, { clientX: 16, clientY: 10 });
      mouse('mousemove', item, { clientX: 30, clientY: 10 });

      expect(windowMessages()).toEqual([{ action: 'window', op: 'drag' }]);

      mouse('mouseup', item, { clientX: 30, clientY: 10 });
      const click = mouse('click', item, { clientX: 30, clientY: 10 });

      expect(click.defaultPrevented).toBe(true);
      expect(navigate).not.toHaveBeenCalled();
    });

    it('let go of without moving is a click', () => {
      stop = listenForWindowHeader(header);
      mouse('mousedown', item, { clientX: 10, clientY: 10 });
      mouse('mousemove', item, { clientX: 11, clientY: 11 });
      mouse('mouseup', item, { clientX: 11, clientY: 11 });
      const click = mouse('click', item, { clientX: 11, clientY: 11 });

      expect(windowMessages()).toEqual([]);
      expect(click.defaultPrevented).toBe(false);
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('moves nothing after it is let go of', () => {
      stop = listenForWindowHeader(header);
      mouse('mousedown', item, { clientX: 10, clientY: 10 });
      mouse('mouseup', item, { clientX: 10, clientY: 10 });
      mouse('click', item, { clientX: 10, clientY: 10 });
      mouse('mousemove', item, { buttons: 0, clientX: 40, clientY: 10 });
      // a release the page did not see: the button is up in the next move
      mouse('mousedown', item, { clientX: 10, clientY: 10 });
      mouse('mousemove', item, { buttons: 0, clientX: 40, clientY: 10 });
      mouse('mousemove', item, { clientX: 60, clientY: 10 });

      expect(windowMessages()).toEqual([]);
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('after one that moved the window is a click again', () => {
      stop = listenForWindowHeader(header);
      mouse('mousedown', item, { clientX: 10, clientY: 10 });
      mouse('mousemove', item, { clientX: 30, clientY: 10 });
      // the window's drag took the release: no mouseup, no click
      mouse('mousedown', item, { clientX: 10, clientY: 10 });
      mouse('mouseup', item, { clientX: 10, clientY: 10 });
      mouse('click', item, { clientX: 10, clientY: 10 });

      expect(windowMessages()).toEqual([{ action: 'window', op: 'drag' }]);
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it("never starts WebKit's drag of a link in the header", () => {
      stop = listenForWindowHeader(header);
      const drag = new Event('dragstart', { bubbles: true, cancelable: true });
      link.dispatchEvent(drag);

      expect(drag.defaultPrevented).toBe(true);
    });

    it('changes nothing while the app has its own title bar', () => {
      document.documentElement.classList.remove('cratedig-header');
      stop = listenForWindowHeader(header);
      const down = mouse('mousedown', item, { clientX: 10, clientY: 10 });
      mouse('mousemove', item, { clientX: 40, clientY: 10 });
      mouse('mouseup', item, { clientX: 40, clientY: 10 });
      const click = mouse('click', item, { clientX: 40, clientY: 10 });
      const drag = new Event('dragstart', { bubbles: true, cancelable: true });
      link.dispatchEvent(drag);

      expect(down.defaultPrevented).toBe(false);
      expect(windowMessages()).toEqual([]);
      expect(click.defaultPrevented).toBe(false);
      expect(navigate).toHaveBeenCalledTimes(1);
      expect(drag.defaultPrevented).toBe(false);
    });

    it('stops following the mouse when asked', () => {
      stop = listenForWindowHeader(header);
      mouse('mousedown', item, { clientX: 10, clientY: 10 });
      stop();
      mouse('mousemove', item, { clientX: 40, clientY: 10 });

      expect(windowMessages()).toEqual([]);
    });
  });

  it('passes a double click on empty space, and no drag for its second press', () => {
    stop = listenForWindowHeader(header);
    press(space);
    press(space, 2);
    space.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));

    expect(windowMessages()).toEqual([
      { action: 'window', op: 'drag' },
      { action: 'window', op: 'doubleClick' },
    ]);
  });

  it('hands nothing on while the app has its own title bar', () => {
    document.documentElement.classList.remove('cratedig-header');
    stop = listenForWindowHeader(header);
    press(space);
    space.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));

    expect(windowMessages()).toEqual([]);
  });

  it('stops when asked', () => {
    stop = listenForWindowHeader(header);
    stop();
    press(space);

    expect(windowMessages()).toEqual([]);
  });
});

describe('Find, from the Mac app', () => {
  afterEach(() => {
    document.body.innerHTML = '';
    delete window.cratedigFind;
  });

  it("takes the app's Find, and lets it go", () => {
    const find = jest.fn();
    const stop = listenForFind(find);
    window.cratedigFind();

    expect(find).toHaveBeenCalledTimes(1);

    stop();

    expect(window.cratedigFind).toBeUndefined();
  });

  it('puts the caret in a field that is there, with its text selected', () => {
    document.body.innerHTML =
      '<div class="search-input"><input value="older search" /></div>';
    const field = document.querySelector('input');
    focusWhenThere('.search-input input');

    expect(document.activeElement).toBe(field);
    expect(field.selectionStart).toBe(0);
    expect(field.selectionEnd).toBe('older search'.length);
  });

  it('waits for a field that is not there yet', () => {
    jest.useFakeTimers();
    focusWhenThere('.search-input input');
    document.body.innerHTML = '<div class="search-input"><input /></div>';
    jest.advanceTimersByTime(100);

    expect(document.activeElement).toBe(document.querySelector('input'));

    jest.useRealTimers();
  });
});

describe('dragging a download out of the Mac app', () => {
  let postMessage;

  beforeEach(() => {
    postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
  });

  afterEach(() => {
    document.body.innerHTML = '';
    delete window.webkit;
  });

  it("marks a finished download's name with its file, in the app only", () => {
    expect(fileDragProps(finished)).toEqual({
      'data-drag-file': finished.localFilename,
    });
    expect(fileDragProps({ ...finished, state: 'InProgress' })).toEqual({});
    expect(fileDragProps({ ...finished, localFileExists: false })).toEqual({});

    delete window.webkit;

    expect(fileDragProps(finished)).toEqual({});
  });

  it('tells the app the file a press is on, and keeps the press from the page', () => {
    document.body.innerHTML = `<span data-drag-file="${finished.localFilename}"><b>01 Track.flac</b></span><span class="other">x</span>`;
    const stop = listenForFileDrags();
    const onName = new MouseEvent('mousedown', {
      bubbles: true,
      button: 0,
      cancelable: true,
    });
    document.querySelector('b').dispatchEvent(onName);
    document
      .querySelector('.other')
      .dispatchEvent(new MouseEvent('mousedown', { bubbles: true, button: 0 }));

    expect(postMessage.mock.calls).toEqual([
      [{ action: 'dragFile', path: finished.localFilename }],
    ]);
    expect(onName.defaultPrevented).toBe(true);

    stop();
    document
      .querySelector('b')
      .dispatchEvent(new MouseEvent('mousedown', { bubbles: true, button: 0 }));

    expect(postMessage).toHaveBeenCalledTimes(1);
  });

  it("takes a press on the name's text only, not the rest of its box", () => {
    document.body.innerHTML = `<span data-drag-file="${finished.localFilename}">01 Track.flac</span>`;
    const createRange = document.createRange.bind(document);
    const spy = jest.spyOn(document, 'createRange').mockImplementation(() => {
      const range = createRange();
      range.getClientRects = () => [
        { bottom: 20, left: 0, right: 100, top: 0 },
      ];
      return range;
    });
    const stop = listenForFileDrags();
    const pressAt = (clientX) => {
      const event = new MouseEvent('mousedown', {
        bubbles: true,
        button: 0,
        cancelable: true,
        clientX,
        clientY: 10,
      });
      document.querySelector('span').dispatchEvent(event);
      return event;
    };

    expect(pressAt(300).defaultPrevented).toBe(false);
    expect(postMessage).not.toHaveBeenCalled();

    expect(pressAt(50).defaultPrevented).toBe(true);
    expect(postMessage.mock.calls).toEqual([
      [{ action: 'dragFile', path: finished.localFilename }],
    ]);

    stop();
    spy.mockRestore();
  });

  it('leaves a double click and an Option press to the page, so the name can be selected', () => {
    document.body.innerHTML = `<span data-drag-file="${finished.localFilename}"><b>01 Track.flac</b></span>`;
    const stop = listenForFileDrags();
    const pressName = (init) => {
      const event = new MouseEvent('mousedown', {
        bubbles: true,
        button: 0,
        cancelable: true,
        ...init,
      });
      document.querySelector('b').dispatchEvent(event);
      return event;
    };

    expect(pressName({ detail: 2 }).defaultPrevented).toBe(false);
    expect(pressName({ detail: 3 }).defaultPrevented).toBe(false);
    expect(pressName({ altKey: true }).defaultPrevented).toBe(false);
    expect(postMessage).not.toHaveBeenCalled();

    expect(pressName({ detail: 1 }).defaultPrevented).toBe(true);
    expect(postMessage).toHaveBeenCalledTimes(1);

    stop();
  });
});

import api from '../../lib/api';
import AppContext from '../AppContext';
import Transfers from './Transfers';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

jest.mock('../../lib/api', () => ({
  delete: jest.fn(),
  get: jest.fn(),
  post: jest.fn(),
  put: jest.fn(),
}));

jest.mock('react-toastify', () => ({
  toast: { error: jest.fn(), info: jest.fn(), success: jest.fn() },
}));

// the shared barrel pulls in the code editor, which jest cannot parse and this
// page does not use; everything else in it is the real thing
jest.mock('../Shared', () => ({
  ColumnPicker: jest.requireActual('../Shared/ColumnPicker').default,
  Div: jest.requireActual('../Shared/Div').default,
  EmptyTableRow: jest.requireActual('../Shared/EmptyTableRow').default,
  GroupControl: jest.requireActual('../Shared/Grouping').GroupControl,
  GroupRow: jest.requireActual('../Shared/Grouping').GroupRow,
  LoaderSegment: jest.requireActual('../Shared/LoaderSegment').default,
  MeasuredRow: jest.requireActual('../Shared/MeasuredRow').default,
  PlaceholderSegment: jest.requireActual('../Shared/PlaceholderSegment')
    .default,
  SortHint: jest.requireActual('../Shared/SortHint').default,
  SortRank: jest.requireActual('../Shared/SortRank').default,
  Timestamp: () => null,
  memberClass: jest.requireActual('../Shared/Grouping').memberClass,
  useGrouping: jest.requireActual('../Shared/Grouping').useGrouping,
}));

/*
 * Compare on the Downloads page in the desktop apps: the options are what the
 * server sends under `--profile desktop` with nothing configured
 * (ProfilesTests, The_desktop_options_the_page_is_sent_offer_Compare_by_the_builtin_comparer),
 * the page runs inside the Mac app's or the Windows app's web view, and two
 * finished downloads from two peers are ticked. The button must be there, on,
 * in the table the desktop shows by default and in the cards, and a press must
 * ask the server.
 */

const DESKTOP_OPTIONS = {
  player: { analysis: { source: 'builtin', usesBuiltin: true } },
  remoteFileRetrieval: false,
  shares: { musicOnly: true },
  transfers: {
    compare: {
      effectiveSource: 'builtin',
      enabled: false,
      provider: { roots: {}, timeout: 300 },
      source: 'builtin',
      usesBuiltin: true,
      usesProvider: false,
    },
    conversion: { enabled: true, files: true },
    send: { destinations: [], enabled: true },
    shareLinks: { enabled: false },
  },
  web: { alwaysWide: true, defaultTableView: true, hideLogOut: true },
};

const download = (username, id, name) => ({
  direction: 'Download',
  filename: `@@${username}\\Album\\${name}`,
  id,
  localFilename: `/downloads/Album/${name}`,
  size: 1_000_000,
  state: 'Completed, Succeeded',
  username,
});

const DOWNLOADS = [
  {
    directories: [
      {
        directory: '@@peer-one\\Album',
        files: [download('peer-one', 'a', '01 Track.flac')],
      },
    ],
    username: 'peer-one',
  },
  {
    directories: [
      {
        directory: '@@peer-two\\Album',
        files: [download('peer-two', 'b', '01 Track.mp3')],
      },
    ],
    username: 'peer-two',
  },
];

// what each app's web view gives the page (lib/desktopShell.js)
const SHELLS = {
  mac: () => {
    window.webkit = { messageHandlers: { cratedig: { postMessage() {} } } };
    window.cratedigShell = {
      offers: ['showInFinder', 'sections'],
      platform: 'mac',
    };
  },
  windows: () => {
    window.chrome = { webview: { postMessage() {} } };
    window.cratedigShell = {
      offers: ['showInFinder', 'sections'],
      platform: 'windows',
    };
  },
};

let container = null;

const compareButtons = () =>
  [...document.body.querySelectorAll('button.compare-button')].filter(
    (button) => button.textContent.trim() === 'Compare',
  );

const mount = async (options) => {
  await act(async () => {
    ReactDOM.render(
      <MemoryRouter initialEntries={['/downloads']}>
        <AppContext.Provider value={{ options }}>
          <Transfers direction="download" />
        </AppContext.Provider>
      </MemoryRouter>,
      container,
    );
  });
};

// the header box of every list on the page: the table's one, or each card's
const tickAll = async () => {
  const boxes = [
    ...container.querySelectorAll(
      'th.flatlist-selector .ui.checkbox input, th.transferlist-selector .ui.checkbox input',
    ),
  ];

  expect(boxes.length).toBeGreaterThan(0);

  for (const box of boxes) {
    // one at a time: each card reports what it has ticked to the page
    // eslint-disable-next-line no-await-in-loop
    await act(async () => {
      box.click();
    });
  }
};

describe.each(Object.keys(SHELLS))('Compare in the %s app', (shell) => {
  beforeEach(() => {
    SHELLS[shell]();
    window.localStorage.clear();
    api.get.mockReset();
    api.post.mockReset();
    api.get.mockImplementation(async (url) =>
      url === '/transfers/downloads' ? { data: DOWNLOADS } : { data: [] },
    );
    api.post.mockResolvedValue({
      data: { ids: ['a', 'b'], retryAfter: 3, state: 'pending' },
    });

    container = document.createElement('div');
    document.body.append(container);

    // the app footer's slot, where the table puts what it does for a selection
    const slot = document.createElement('div');
    slot.id = 'footer-action-slot';
    document.body.append(slot);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    document.body.innerHTML = '';
    delete window.webkit;
    delete window.chrome;
    delete window.cratedigShell;
  });

  it.each([
    // nothing chosen in this window: the server's web.defaultTableView
    ['the table, the desktop default', () => {}, true],
    [
      'the cards',
      () =>
        window.localStorage.setItem('slskd-transfers-flat-download', 'false'),
      false,
    ],
  ])(
    'is offered for two finished downloads from two peers in %s, and asks the server',
    async (_view, choose, table) => {
      expect.hasAssertions();

      choose();
      await mount(DESKTOP_OPTIONS);

      expect(container.querySelector('table.flatlist') !== null).toBe(table);

      await tickAll();

      const buttons = compareButtons();

      expect(buttons.length).toBeGreaterThan(0);
      expect(
        buttons.every(
          (button) => button.getAttribute('aria-disabled') === 'false',
        ),
      ).toBe(true);

      await act(async () => {
        buttons[0].click();
      });

      expect(api.post).toHaveBeenCalledWith('/compare?wait=false', {
        ids: ['a', 'b'],
      });
    },
  );

  it('is not offered where the server says Compare is off', async () => {
    expect.hasAssertions();

    await mount({
      ...DESKTOP_OPTIONS,
      transfers: {
        ...DESKTOP_OPTIONS.transfers,
        compare: {
          ...DESKTOP_OPTIONS.transfers.compare,
          effectiveSource: 'off',
          source: 'off',
          usesBuiltin: false,
        },
      },
    });
    await tickAll();

    expect(compareButtons()).toHaveLength(0);
  });
});

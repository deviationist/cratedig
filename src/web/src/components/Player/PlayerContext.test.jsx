import * as api from '../../lib/player/api';
import { AUTOPLAY_KEY } from '../../lib/player/remember';
import { trackOf } from '../../lib/player/rows';
import { PlayerProvider, usePlayer } from './PlayerContext';
import { PlayList, resetPlayLists, usePlayList } from './PlayList';
import { changeSetting } from './settings';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

jest.mock('../../lib/player/api', () => ({
  ...jest.requireActual('../../lib/player/api'),
  getTags: jest.fn(),
  getTicket: jest.fn(),
}));

// what the end of a track does: stop there, or play the next in the list,
// as the player's settings say

const row = (id) => ({
  direction: 'Download',
  filename: `@@share\\Artist\\${id}.flac`,
  id,
  state: 'Completed, Succeeded',
  username: 'peer',
});

const rows = [row('one'), row('two'), row('three')];

describe('the end of a track', () => {
  let container;
  let player;
  let list;

  const Probe = () => {
    player = usePlayer();
    list = usePlayList();
    return null;
  };

  const audio = () => container.querySelector('audio');

  const ends = () =>
    act(async () => {
      audio().dispatchEvent(new Event('ended'));
    });

  beforeEach(async () => {
    localStorage.clear();
    resetPlayLists();
    // here rather than in the mock: the runner resets mocks before each test
    api.getTags.mockResolvedValue({});
    api.getTicket.mockResolvedValue({ analysis: false, ticket: 't' });
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'load')
      .mockImplementation(() => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'play')
      .mockImplementation(async () => {});
    jest
      .spyOn(window.HTMLMediaElement.prototype, 'pause')
      .mockImplementation(() => {});

    container = document.createElement('div');
    document.body.append(container);

    await act(async () => {
      ReactDOM.render(
        <PlayerProvider>
          <PlayList rows={rows}>
            <Probe />
          </PlayList>
        </PlayerProvider>,
        container,
      );
    });

    // the second row, played from its list
    await act(async () => {
      player.toggle(trackOf(rows[1]), { list });
    });
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    jest.restoreAllMocks();
  });

  it('stops there by default', async () => {
    expect.hasAssertions();
    expect(audio().getAttribute('src')).toContain('/player/two/');

    await ends();

    expect(player.current.id).toBe('two');
    expect(player.ended).toBe(true);
  });

  it('plays the next track in the list where the setting is on', async () => {
    expect.hasAssertions();

    act(() => changeSetting(AUTOPLAY_KEY, true));
    await ends();

    expect(player.current.id).toBe('three');
    expect(player.ended).toBe(false);
    expect(audio().getAttribute('src')).toContain('/player/three/');
  });

  it('goes back to the top after the last', async () => {
    expect.hasAssertions();

    act(() => changeSetting(AUTOPLAY_KEY, true));
    await ends();
    await ends();

    expect(player.current.id).toBe('one');
  });
});

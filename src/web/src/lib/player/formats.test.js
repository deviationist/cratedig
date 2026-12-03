import { DEFAULT_ORIGINALS, playsOriginal } from './formats';

// a browser that plays what it is told it plays
const browser = (plays) => ({
  canPlayType: (type) => (plays.includes(type) ? 'maybe' : ''),
});

describe('playsOriginal', () => {
  it('sends a FLAC as it is to a browser that plays FLAC', () => {
    expect(playsOriginal(browser(['audio/flac']), 'flac')).toBe(true);
    expect(playsOriginal(browser(['audio/flac']), 'FLAC')).toBe(true);
  });

  it('transcodes for a browser that does not', () => {
    expect(playsOriginal(browser([]), 'flac')).toBe(false);
  });

  it('by default never offers AIFF or M4A as they are, whatever the browser says', () => {
    const anything = { canPlayType: () => 'probably' };

    expect(playsOriginal(anything, 'aiff')).toBe(false);
    expect(playsOriginal(anything, 'aif')).toBe(false);
    expect(playsOriginal(anything, 'm4a')).toBe(false);
    expect(playsOriginal(anything, 'aiff', DEFAULT_ORIGINALS)).toBe(false);
  });

  it('offers AIFF and M4A where the server offers them and the browser plays them', () => {
    const webkit = browser(['audio/aiff', 'audio/mp4']);
    const offered = 'flac,wav,mp3,ogg,opus,aiff,aif,m4a';

    expect(playsOriginal(webkit, 'aiff', offered)).toBe(true);
    expect(playsOriginal(webkit, 'AIF', offered)).toBe(true);
    expect(playsOriginal(webkit, 'm4a', offered)).toBe(true);
    expect(playsOriginal(browser([]), 'aiff', offered)).toBe(false);
  });

  it('never offers what the server does not, even to a browser that plays it', () => {
    const plays = browser(['audio/flac', 'audio/mpeg']);

    expect(playsOriginal(plays, 'flac', 'mp3')).toBe(false);
    expect(playsOriginal(plays, 'mp3', 'mp3')).toBe(true);
    expect(playsOriginal(plays, 'mp3', ' .MP3 , flac ')).toBe(true);
    expect(playsOriginal(plays, 'flac', '')).toBe(false);
  });

  it('transcodes when there is nothing to ask, or no format', () => {
    expect(playsOriginal(null, 'flac')).toBe(false);
    expect(playsOriginal({}, 'flac')).toBe(false);
    expect(playsOriginal(browser(['audio/flac']), '')).toBe(false);
    expect(playsOriginal(browser(['audio/flac']), undefined)).toBe(false);
  });
});

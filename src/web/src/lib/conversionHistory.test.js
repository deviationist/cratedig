import * as conversion from './conversion';
import * as history from './conversionHistory';
import { trackOf } from './player/rows';
import * as tables from './tables';
import * as transfers from './transfers';

// what ffprobe read of a file, as the server records it
const flac = {
  bitDepth: 24,
  bitrate: 2_950,
  channels: 2,
  codec: 'flac',
  container: 'flac',
  duration: 312.5,
  floatingPoint: false,
  format: 'flac',
  lossless: true,
  name: 'Track.flac',
  sampleRate: 96_000,
  size: 115_000_000,
};

const alac = {
  ...flac,
  bitrate: 2_600,
  codec: 'alac',
  container: 'mov,mp4,m4a,3gp,3g2,mj2',
  format: 'alac',
  name: 'Track.m4a',
  size: 101_000_000,
};

const aiff = {
  ...flac,
  bitrate: 2_304,
  codec: 'pcm_s24be',
  container: 'aiff',
  format: 'aiff',
  name: 'Track.aiff',
  sampleRate: 48_000,
  size: 90_000_000,
};

const steps = [
  {
    at: '2026-12-01T10:00:00Z',
    from: flac,
    target: {
      artwork: true,
      chosen: 'rule',
      format: 'alac',
      name: 'FLAC to ALAC',
      tags: true,
    },
    to: alac,
  },
  {
    at: '2026-12-02T10:00:00Z',
    from: alac,
    target: {
      artwork: true,
      chosen: 'format',
      format: 'aiff',
      sampleRate: 48_000,
      tags: true,
    },
    to: aiff,
  },
];

const converted = {
  conversionHistory: steps,
  direction: 'Download',
  filename: '@@peer\\Album [FLAC]\\Track.flac',
  id: 'a',
  localFilename: '/downloads/Album [FLAC]/Track.aiff',
  state: 'Completed, Succeeded',
  username: 'alice',
};

const plain = {
  conversionHistory: [],
  direction: 'Download',
  filename: '@@peer\\Other\\Other.mp3',
  id: 'b',
  localFilename: '/downloads/Other/Other.mp3',
  state: 'Completed, Succeeded',
  username: 'alice',
};

describe('the file a row is now', () => {
  it('is the converted file where a conversion replaced the download', () => {
    expect(history.currentNameOf(converted)).toBe('Track.aiff');
    expect(history.currentExtensionOf(converted)).toBe('aiff');
    expect(history.shownPathOf(converted)).toBe(
      '@@peer\\Album [FLAC]\\Track.aiff',
    );
    expect(history.describeReplaced(converted)).toBe(
      'Converted from FLAC (downloaded as Track.flac)',
    );
  });

  it('is the download as it was where nothing replaced it', () => {
    for (const row of [plain, { ...plain, conversionHistory: undefined }]) {
      expect(history.currentNameOf(row)).toBe('Other.mp3');
      expect(history.currentExtensionOf(row)).toBe('mp3');
      expect(history.shownPathOf(row)).toBe(row.filename);
      expect(history.describeReplaced(row)).toBeNull();
    }
  });

  it('takes the last step’s name where the record names no file', () => {
    expect(history.currentNameOf({ ...converted, localFilename: null })).toBe(
      'Track.aiff',
    );
  });

  it('is what the player plays and the Convert dialog groups by', () => {
    expect(trackOf(converted)).toMatchObject({
      format: 'aiff',
      title: 'Track.aiff',
    });
    expect(trackOf(plain)).toMatchObject({ format: 'mp3', title: 'Other.mp3' });
    expect(
      conversion.groupByExtension([converted, plain]).map((g) => g.extension),
    ).toEqual(['aiff', 'mp3']);
  });
});

const flacRow = {
  ...plain,
  filename: '@@peer\\Other\\Bravo.flac',
  id: 'c',
  localFilename: '/downloads/Other/Bravo.flac',
};

const sorted = (column) =>
  tables
    .sortRows({
      column,
      columns: transfers.TRANSFER_SORT_COLUMNS,
      rows: [flacRow, plain, converted],
    })
    .map((row) => row.id);

describe('sorting and filtering by type', () => {
  it('sorts a converted row by the type and name it has now', () => {
    // aiff, flac, mp3: the converted FLAC is an AIFF now
    expect(sorted('ext')).toEqual(['a', 'c', 'b']);
    // Bravo, Other, Track
    expect(sorted('name')).toEqual(['c', 'b', 'a']);
  });

  it('finds a converted row by its type now, and not by the one downloaded', () => {
    const users = [
      {
        directories: [{ directory: 'x', files: [converted, plain, flacRow] }],
        username: 'alice',
      },
    ];
    const ids = (query) =>
      transfers
        .filterTransfers({ query, users })
        .flatMap((user) => user.directories)
        .flatMap((directory) => directory.files)
        .map((file) => file.id);

    expect(ids('.aiff')).toEqual(['a']);
    expect(ids('.flac')).toEqual(['c']);
    // the peer's folder is still the peer's
    expect(ids('[flac]')).toEqual(['a']);
    expect(ids('.mp3')).toEqual(['b']);
  });
});

describe('historyBlocks', () => {
  it('starts from the download and lists each conversion in order, ending with the file now', () => {
    const blocks = history.historyBlocks(converted);

    expect(blocks.map((block) => block.title)).toEqual([
      'Downloaded',
      'Converted',
      'Converted',
    ]);
    expect(blocks.map((block) => block.now)).toEqual([false, false, true]);
    expect(blocks.map((block) => block.at)).toEqual([
      null,
      '2026-12-01T10:00:00Z',
      '2026-12-02T10:00:00Z',
    ]);

    expect(Object.fromEntries(blocks[0].rows)).toEqual({
      Audio: 'FLAC, lossless, 24-bit, 96 kHz',
      Bitrate: '2950 kbps',
      Channels: 'stereo',
      Codec: 'flac',
      File: 'Track.flac',
      Length: expect.stringMatching(/05:12$/u),
      'Peer’s name': 'Track.flac',
      Size: expect.stringMatching(/MB$/u),
    });
  });

  it('gives each conversion its choice, its settings, its file, and only the readings that changed', () => {
    const [, first, second] = history.historyBlocks(converted);

    expect(Object.fromEntries(first.rows)).toEqual({
      Audio: 'ALAC, lossless, 24-bit, 96 kHz',
      Bitrate: '2600 kbps',
      Codec: 'alac in mov,mp4,m4a,3gp,3g2,mj2',
      File: 'Track.m4a',
      'Made for': 'Your rule: FLAC to ALAC',
      Settings: 'ALAC, tags and cover carried over',
      Size: expect.stringMatching(/MB$/u),
    });

    expect(Object.fromEntries(second.rows)).toEqual({
      Audio: 'AIFF, lossless, 24-bit, 48 kHz',
      Bitrate: '2304 kbps',
      Codec: 'pcm_s24be in aiff',
      File: 'Track.aiff',
      'Made for': 'AIFF, chosen for this conversion',
      Settings: 'AIFF, at most 48 kHz, tags and cover carried over',
      Size: expect.stringMatching(/MB$/u),
    });

    // channels and length did not change, so neither is said again
    expect(second.rows.map(([label]) => label)).not.toContain('Channels');
    expect(second.rows.map(([label]) => label)).not.toContain('Length');
  });

  it('names a device profile and a lossy copy’s bitrate', () => {
    const mp3 = {
      ...flac,
      bitDepth: null,
      bitrate: 320,
      codec: 'mp3',
      container: 'mp3',
      format: 'mp3',
      lossless: false,
      name: 'Track.mp3',
      sampleRate: 44_100,
    };
    const [, step] = history.historyBlocks({
      ...plain,
      conversionHistory: [
        {
          at: '2026-12-01T10:00:00Z',
          from: flac,
          target: {
            artwork: false,
            bitrate: 320,
            chosen: 'profile',
            format: 'mp3',
            name: 'Pioneer DJ CDJ-350',
            profile: 'pioneer-cdj-350',
            tags: true,
          },
          to: mp3,
        },
      ],
    });

    expect(Object.fromEntries(step.rows)).toMatchObject({
      Audio: 'MP3, lossy, 320 kbps, 44.1 kHz',
      'Made for': 'Pioneer DJ CDJ-350 (device profile)',
      Settings: 'MP3, at most 320 kbps, tags carried over, no cover',
    });
    expect(step.rows.map(([label]) => label)).not.toContain('Bitrate');
  });

  it('is empty for a download never replaced', () => {
    expect(history.historyBlocks(plain)).toEqual([]);
    expect(history.historyBlocks({})).toEqual([]);
  });
});

describe('copies kept beside a download', () => {
  const kept = {
    at: '2026-12-03T10:00:00Z',
    exists: true,
    from: aiff,
    id: 9,
    kind: 'copy',
    path: '/converted/Album/Track.mp3',
    target: { bitrate: 320, chosen: 'format', format: 'mp3', tags: true },
    to: {
      ...aiff,
      bitDepth: null,
      bitrate: 320,
      codec: 'mp3',
      format: 'mp3',
      lossless: false,
      name: 'Track.mp3',
    },
  };

  it('leaves the file a row is now as it was, and the replacements as they were', () => {
    const row = { ...converted, conversionHistory: [...steps, kept] };

    expect(history.currentNameOf(row)).toBe('Track.aiff');
    expect(history.historyOf(row)).toEqual(steps);
    expect(history.historyBlocks(row)).toHaveLength(3);
    expect(history.copiesOf(row)).toEqual([kept]);

    const alone = { ...plain, conversionHistory: [kept] };

    expect(history.currentNameOf(alone)).toBe('Other.mp3');
    expect(history.describeReplaced(alone)).toBeNull();
    expect(history.historyBlocks(alone)).toEqual([]);
  });

  it('says how many copies there are and their formats', () => {
    expect(
      history.describeCopies({ ...plain, conversionHistory: [kept] }),
    ).toBe('1 converted copy: MP3');
    expect(
      history.describeCopies({
        ...plain,
        conversionHistory: [
          kept,
          { ...kept, id: 10 },
          { ...kept, id: 11, to: aiff },
        ],
      }),
    ).toBe('3 converted copies: MP3, AIFF');
    expect(history.describeCopies(plain)).toBeNull();
  });

  it('gives each copy its id, path, whether it is there, and its readings', () => {
    const [block] = history.copyBlocks({
      ...plain,
      conversionHistory: [{ ...kept, exists: false }],
    });

    expect(block).toMatchObject({
      exists: false,
      id: 9,
      name: 'Track.mp3',
      path: '/converted/Album/Track.mp3',
    });
    expect(Object.fromEntries(block.rows)).toMatchObject({
      Audio: 'MP3, lossy, 320 kbps, 48 kHz',
      File: 'Track.mp3',
      'Made for': 'MP3, chosen for this conversion',
      Settings: 'MP3, at most 320 kbps, tags carried over, no cover',
    });
  });
});

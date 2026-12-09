import {
  describeGroup,
  displayItems,
  groupCheckState,
  groupRows,
  LENGTH_TOLERANCE,
  parseGrouping,
  presetOf,
  toggleGroup,
} from './grouping';
import {
  GROUP_PRESETS,
  GROUP_PROPERTIES,
  rankSources,
  SORT_COLUMNS,
} from './searches';
import { sortRows } from './tables';
import { TRANSFER_GROUP_PRESETS, TRANSFER_GROUP_PROPERTIES } from './transfers';

const SAME_FILE = GROUP_PRESETS[0].by;
const SAME_FORMAT = GROUP_PRESETS[1].by;

let serial = 0;

// a search row: the same FLAC unless told otherwise
const file = (overrides = {}) => {
  serial += 1;

  const row = {
    bitDepth: 16,
    bitRate: 900,
    filename: `@@share\\Album\\01 Track.flac`,
    hasFreeUploadSlot: true,
    length: 200,
    queueLength: 0,
    sampleRate: 44_100,
    size: 20_000_000,
    uploadSpeed: 1_000_000,
    username: `peer${serial}`,
    ...overrides,
  };

  return { ...row, key: `${row.username}\n${row.filename}` };
};

const group = (rows, by = SAME_FILE, extra = {}) =>
  groupRows({ by, properties: GROUP_PROPERTIES, rows, ...extra });

const sizes = (groups) => groups.map((each) => each.members.length);

describe('groupRows', () => {
  it('puts the same file from several peers in one group', () => {
    const groups = group([file(), file(), file()]);

    expect(sizes(groups)).toEqual([3]);
    expect(groups[0].peers).toBe(3);
  });

  it('keeps a file of a different size apart under "Same file"', () => {
    const groups = group([file(), file({ size: 20_000_001 }), file()]);

    expect(sizes(groups)).toEqual([2, 1]);
  });

  it('ignores size under "Same format"', () => {
    const groups = group(
      [file(), file({ size: 1 }), file({ bitDepth: 24 })],
      SAME_FORMAT,
    );

    expect(sizes(groups)).toEqual([2, 1]);
  });

  it('splits by the properties chosen one by one', () => {
    const rows = [
      file({ filename: 'a.mp3' }),
      file({ filename: 'b.flac' }),
      file({ filename: 'c.mp3' }),
    ];

    expect(sizes(group(rows, ['ext']))).toEqual([2, 1]);
    expect(sizes(group(rows, ['size']))).toEqual([3]);
  });

  it('tells VBR from CBR only when asked to', () => {
    const rows = [
      file({ isVariableBitRate: true }),
      file({ isVariableBitRate: false }),
    ];

    expect(sizes(group(rows, ['ext', 'bitRate']))).toEqual([2]);
    expect(sizes(group(rows, ['ext', 'bitRate', 'vbr']))).toEqual([1, 1]);
  });

  it('leaves every row on its own with nothing to group by', () => {
    expect(sizes(group([file(), file()], []))).toEqual([1, 1]);
  });

  describe('length', () => {
    it('does not split on a 1 s difference', () => {
      expect(sizes(group([file(), file({ length: 201 })]))).toEqual([2]);
    });

    it(`keeps a group within ${LENGTH_TOLERANCE} s of its shortest member`, () => {
      const groups = group([
        file({ length: 200 }),
        file({ length: 201 }),
        file({ length: 202 }),
        file({ length: 203 }),
      ]);

      expect(sizes(groups)).toEqual([3, 1]);
      expect(groups[0].length.min).toBe(200);
      expect(groups[0].length.max).toBe(202);
    });

    it('does not chain a run of lengths into one group', () => {
      const rows = Array.from({ length: 60 }, (_, at) =>
        file({ length: 150 + at }),
      );

      expect(group(rows, ['length']).length).toBeGreaterThanOrEqual(20);
    });

    it('splits clearly different lengths', () => {
      expect(sizes(group([file(), file({ length: 260 })]))).toEqual([1, 1]);
    });
  });

  describe('a property a file does not report', () => {
    it('joins the one group that agrees with it on the rest', () => {
      // a client that leaves the bitrate out is still offering the same bytes
      const groups = group([file(), file({ bitRate: undefined }), file()]);

      expect(sizes(groups)).toEqual([3]);
      expect(groups[0].values.bitRate).toBe(900);
    });

    it('treats a zero as not reported', () => {
      expect(sizes(group([file(), file({ bitRate: 0 })]))).toEqual([2]);
    });

    it('never merges files that disagree on what both report', () => {
      const groups = group(
        [file({ bitRate: 320 }), file({ bitRate: 128 })],
        ['ext', 'bitRate'],
      );

      expect(sizes(groups)).toEqual([1, 1]);
    });

    it('stays apart where two groups would fit it', () => {
      // with the size left out, a bitrate-less mp3 could be either of these
      const groups = group(
        [
          file({ bitRate: 320, filename: 'a.mp3' }),
          file({ bitRate: 320, filename: 'b.mp3' }),
          file({ bitRate: 128, filename: 'c.mp3' }),
          file({ bitRate: undefined, filename: 'd.mp3' }),
        ],
        ['ext', 'bitRate'],
      );

      expect(sizes(groups)).toEqual([2, 1, 1]);
      expect(groups[2].members[0].filename).toBe('d.mp3');
    });

    it('groups files that leave out the same property with each other', () => {
      const groups = group(
        [file({ bitRate: undefined }), file({ bitRate: undefined })],
        ['ext', 'bitRate'],
      );

      expect(sizes(groups)).toEqual([2]);
    });

    it('does not group files that report none of the chosen properties', () => {
      const groups = group(
        [
          file({ bitRate: undefined, length: undefined }),
          file({ bitRate: undefined, length: undefined }),
        ],
        ['bitRate', 'length'],
      );

      expect(sizes(groups)).toEqual([1, 1]);
    });

    it('joins the only length there is, and stays apart where there are two', () => {
      expect(sizes(group([file(), file({ length: undefined })]))).toEqual([2]);
      expect(
        sizes(
          group([file(), file({ length: 300 }), file({ length: undefined })]),
        ),
      ).toEqual([1, 1, 1]);
    });
  });

  describe('sorting', () => {
    const rows = [
      file({ size: 3, uploadSpeed: 10, username: 'slow-small' }),
      file({ size: 9, uploadSpeed: 50, username: 'fast-big' }),
      file({ size: 3, uploadSpeed: 90, username: 'fast-small' }),
      file({ size: 9, uploadSpeed: 20, username: 'slow-big' }),
    ];

    const sorted = (sort) =>
      group(sortRows({ columns: SORT_COLUMNS, rows, sort }), ['size']);

    it('orders groups by their best value for the sort', () => {
      const groups = sorted([{ column: 'speed', direction: 'desc' }]);

      // the size-3 group holds the fastest peer, so it comes first
      expect(groups.map((each) => each.values.size)).toEqual([3, 9]);

      const ascending = sorted([{ column: 'size', direction: 'desc' }]);

      expect(ascending.map((each) => each.values.size)).toEqual([9, 3]);
    });

    it('orders members by the same sort', () => {
      const [first] = sorted([{ column: 'speed', direction: 'asc' }]);

      expect(first.members.map((each) => each.username)).toEqual([
        'slow-small',
        'fast-small',
      ]);
    });

    it('keeps the order the rows arrived in where nothing is sorted', () => {
      const groups = group(rows, ['size']);

      expect(groups.map((each) => each.values.size)).toEqual([3, 9]);
    });

    it('picks the best source whatever the sort', () => {
      const groups = group(
        [
          file({ hasFreeUploadSlot: false, uploadSpeed: 99, username: 'busy' }),
          file({ queueLength: 4, uploadSpeed: 5, username: 'slow' }),
          file({ queueLength: 1, uploadSpeed: 5, username: 'short-queue' }),
        ],
        SAME_FILE,
        { rank: rankSources },
      );

      expect(groups[0].best.username).toBe('short-queue');
    });
  });

  it('draws a group of one as a plain row', () => {
    const groups = group([file(), file(), file({ size: 1 })]);
    const items = displayItems({ groups });

    expect(items.map((each) => each.kind)).toEqual(['group', 'row']);
    expect(items[1].member).toBe(false);
  });

  it('draws the members of an open group only', () => {
    const groups = group([file(), file()]);
    const closed = displayItems({ groups });
    const open = displayItems({ expanded: new Set([groups[0].key]), groups });

    expect(closed).toHaveLength(1);
    expect(open.map((each) => each.kind)).toEqual(['group', 'row', 'row']);
    expect(open[1].member).toBe(true);
  });

  it('groups ten thousand rows quickly', () => {
    const rows = Array.from({ length: 10_000 }, (_, at) =>
      file({
        // a third of the peers leave the bitrate out, which is the slow path
        bitRate: [undefined, 320, 320][at % 3],
        filename: `@@x\\Artist\\${at % 500} song.mp3`,
        length: 180 + (at % 90),
        size: 5_000_000 + (at % 500),
      }),
    );
    const started = performance.now();
    const groups = group(rows);
    const took = performance.now() - started;

    expect(groups.reduce((sum, each) => sum + each.members.length, 0)).toBe(
      10_000,
    );
    expect(took).toBeLessThan(500);
  });
});

describe('describeGroup', () => {
  it('says what the files share, and only what is reported', () => {
    const [only] = group([file(), file({ length: 201 })]);

    expect(
      describeGroup({
        by: SAME_FILE,
        group: only,
        properties: GROUP_PROPERTIES,
      }),
    ).toEqual([
      'FLAC',
      '19.07 MB',
      '900 Kbps',
      '16-bit',
      '44.1kHz',
      '03:20–03:21',
    ]);

    const [mp3] = group(
      [
        file({ bitDepth: undefined, filename: 'a.mp3', sampleRate: undefined }),
        file({ bitDepth: undefined, filename: 'b.mp3', sampleRate: undefined }),
      ],
      SAME_FORMAT,
    );

    expect(
      describeGroup({
        by: SAME_FORMAT,
        group: mp3,
        properties: GROUP_PROPERTIES,
      }),
    ).toEqual(['MP3', '900 Kbps']);
  });
});

describe('selecting a group', () => {
  const [only] = group(
    [
      file({ uploadSpeed: 1, username: 'a' }),
      file({ uploadSpeed: 9, username: 'b' }),
    ],
    SAME_FILE,
    { rank: rankSources },
  );

  it('ticks every member in "members" mode', () => {
    const selected = toggleGroup({
      checked: true,
      group: only,
      mode: 'members',
    });

    expect(selected.size).toBe(2);
    expect(groupCheckState({ group: only, mode: 'members', selected })).toEqual(
      { checked: true, count: 2, indeterminate: false },
    );
  });

  it('ticks only the best member in "best" mode', () => {
    const selected = toggleGroup({ checked: true, group: only, mode: 'best' });

    expect([...selected]).toEqual([only.best.key]);
    expect(only.best.username).toBe('b');
    expect(
      groupCheckState({ group: only, mode: 'best', selected }).checked,
    ).toBe(true);
    expect(
      groupCheckState({ group: only, mode: 'members', selected }).indeterminate,
    ).toBe(true);
  });

  it('unticks the whole group, and leaves the rest of the selection alone', () => {
    const selected = toggleGroup({
      checked: false,
      group: only,
      mode: 'best',
      selected: new Set([...only.members.map((each) => each.key), 'other']),
    });

    expect([...selected]).toEqual(['other']);
  });
});

const parse = (stored) =>
  parseGrouping({
    fallback: SAME_FILE,
    properties: GROUP_PROPERTIES,
    stored,
  });

describe('parseGrouping', () => {
  it('is off, grouping by the first preset, where nothing is stored', () => {
    expect(parse(null)).toEqual({ by: SAME_FILE, on: false });
    expect(parse('not json')).toEqual({ by: SAME_FILE, on: false });
  });

  it('reads a stored choice and drops what it does not know', () => {
    expect(parse('{"on":true,"by":["ext","nonsense","ext"]}')).toEqual({
      by: ['ext'],
      on: true,
    });
    expect(parse('{"on":true,"by":["nonsense"]}')).toEqual({
      by: SAME_FILE,
      on: true,
    });
  });
});

describe('presetOf', () => {
  it('names the preset a choice matches, in any order', () => {
    expect(presetOf(GROUP_PRESETS, [...SAME_FORMAT].reverse()).key).toBe(
      'format',
    );
    expect(presetOf(GROUP_PRESETS, ['ext'])).toBeUndefined();
  });
});

// a transfer row, as flattenTransfers draws one
const download = (overrides = {}) => {
  serial += 1;

  return {
    filename: '@@peer\\Album\\01 Track.flac',
    id: `id${serial}`,
    key: `id${serial}`,
    length: 200,
    size: 20_000_000,
    username: `peer${serial}`,
    ...overrides,
  };
};

const groupDownloads = (rows, by) =>
  groupRows({ by, properties: TRANSFER_GROUP_PROPERTIES, rows });

describe('the Downloads list', () => {
  it('groups the same file downloaded twice', () => {
    const groups = groupDownloads(
      [download(), download(), download({ size: 3 })],
      TRANSFER_GROUP_PRESETS[0].by,
    );

    expect(sizes(groups)).toEqual([2, 1]);
  });

  it('groups the same track in two formats under "Same track"', () => {
    const groups = groupDownloads(
      [
        download(),
        download({
          filename: '@@other\\x\\01 track.MP3',
          length: 201,
          size: 1,
        }),
        download({ filename: '@@other\\x\\02 Other.mp3', length: 200 }),
      ],
      TRANSFER_GROUP_PRESETS[1].by,
    );

    expect(sizes(groups)).toEqual([2, 1]);
  });

  it('groups downloads still arriving, with no length yet, by the rest', () => {
    const groups = groupDownloads(
      [download({ length: null }), download({ length: null })],
      TRANSFER_GROUP_PRESETS[0].by,
    );

    expect(sizes(groups)).toEqual([2]);
  });
});

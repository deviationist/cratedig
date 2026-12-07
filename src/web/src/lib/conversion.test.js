import api from './api';
import {
  allEnded,
  audioParts,
  audioWords,
  batchSummary,
  changesOf,
  convert,
  convertedIds,
  copyQualityOf,
  copySizeOf,
  describeBatch,
  describeDuration,
  describeRefusedPaths,
  describeRequest,
  describeRequests,
  describeStatus,
  describeTiming,
  groupByExtension,
  isBusy,
  isConvertible,
  isEnabled,
  preview,
  profiles,
  qualityOf,
  rowsOfFiles,
  sizeWords,
  sourceSizeWords,
  spokenPreview,
  typeLabel,
  typesOf,
  verdictOf,
} from './conversion';

jest.mock('./api', () => ({
  get: jest.fn(),
  post: jest.fn(),
}));

const done = (name, extra = {}) => ({
  direction: 'Download',
  filename: `@@peer\\Album\\${name}`,
  id: name,
  localFilename: `/downloads/Album/${name}`,
  state: 'Completed, Succeeded',
  ...extra,
});

const flac = {
  bitDepth: 24,
  bitrate: null,
  description: 'FLAC, lossless, 24-bit, 96 kHz',
  format: 'flac',
  lossless: true,
  sampleRate: 96_000,
};

const mp3 = {
  bitDepth: null,
  bitrate: 192,
  description: 'MP3, lossy, 192 kbps, 44.1 kHz',
  format: 'mp3',
  lossless: false,
  sampleRate: 44_100,
};

describe('isEnabled', () => {
  it('follows the server, and offers nothing before it has said', () => {
    expect.hasAssertions();

    expect(isEnabled({ transfers: { conversion: { enabled: true } } })).toBe(
      true,
    );
    expect(isEnabled({ transfers: { conversion: { enabled: false } } })).toBe(
      false,
    );
    expect(isEnabled(undefined)).toBe(false);
  });
});

describe('groupByExtension', () => {
  it('groups the rows by extension, whatever its case, in order', () => {
    expect.hasAssertions();

    const groups = groupByExtension([
      done('b.mp3'),
      done('a.flac'),
      done('c.FLAC'),
      done('d.aiff'),
    ]);

    expect(groups.map((group) => group.extension)).toEqual([
      'aiff',
      'flac',
      'mp3',
    ]);
    expect(groups[1].files.map((file) => file.id)).toEqual([
      'a.flac',
      'c.FLAC',
    ]);
    expect(groupByExtension(undefined)).toEqual([]);
  });

  it('splits an extension holding two types, so each group has one rule', () => {
    expect.hasAssertions();

    const rows = [done('a.m4a'), done('b.m4a'), done('c.m4a'), done('d.flac')];
    const types = typesOf([
      { id: 'a.m4a', source: { format: 'alac' } },
      { id: 'b.m4a', source: { format: 'aac' } },
      { id: 'c.m4a', source: { format: 'alac' } },
      { id: 'd.flac', source: { format: 'flac' } },
      { id: 'gone.flac', reason: 'its file is gone', source: null },
    ]);

    expect(types).toEqual({
      'a.m4a': 'alac',
      'b.m4a': 'aac',
      'c.m4a': 'alac',
      'd.flac': 'flac',
    });

    const groups = groupByExtension(rows, types);

    expect(
      groups.map((group) => [group.extension, group.type, group.files.length]),
    ).toEqual([
      ['flac', 'flac', 1],
      ['m4a', 'aac', 1],
      ['m4a', 'alac', 2],
    ]);
    expect(typeLabel('alac')).toBe('M4A (ALAC)');
    expect(typeLabel('aac')).toBe('M4A (AAC)');
    expect(typeLabel('midi')).toBeNull();
  });
});

describe('isConvertible', () => {
  it('takes a finished audio download that still has its file, and nothing else', () => {
    expect.hasAssertions();

    expect(isConvertible(done('01 Mix.flac'))).toBe(true);
    expect(isConvertible(done('cover.jpg'))).toBe(false);
    expect(isConvertible(done('01.flac', { state: 'InProgress' }))).toBe(false);
    expect(isConvertible(done('01.flac', { localFilename: null }))).toBe(false);
    expect(isConvertible(done('01.flac', { localFileExists: false }))).toBe(
      false,
    );
  });
});

describe('qualityOf and copyQualityOf', () => {
  it('reads lossless only where the server says so', () => {
    expect.hasAssertions();

    expect(qualityOf(flac)).toBe('lossless');
    expect(qualityOf(mp3)).toBe('lossy');
    expect(qualityOf({ format: 'aiff' })).toBe('lossy');
    expect(qualityOf(undefined)).toBe('lossy');
  });

  it('never calls a copy of a lossy file lossless, whatever it is told', () => {
    expect.hasAssertions();

    const aiff = { ...flac, format: 'aiff', sampleRate: 48_000 };

    expect(copyQualityOf({ copy: aiff, source: flac })).toBe('lossless');
    expect(copyQualityOf({ copy: aiff, source: mp3 })).toBe('lossy');
    expect(copyQualityOf({ copy: aiff, source: undefined })).toBe('lossy');
  });
});

describe('audioParts', () => {
  it('puts the label beside the format, with depth or bitrate and rate', () => {
    expect.hasAssertions();

    expect(audioParts(flac)).toEqual({
      detail: '24-bit, 96 kHz',
      format: 'FLAC',
      quality: 'lossless',
      rate: '96 kHz',
      size: '24-bit',
    });
    expect(audioParts(mp3)).toEqual({
      detail: '192 kbps, 44.1 kHz',
      format: 'MP3',
      quality: 'lossy',
      rate: '44.1 kHz',
      size: '192 kbps',
    });
    expect(audioParts({ ...flac, format: 'alac' }).format).toBe('ALAC');
    expect(audioParts(null)).toBeNull();
  });

  it('shows a label it is given rather than the one the summary claims', () => {
    expect.hasAssertions();

    expect(audioParts({ ...flac, format: 'aiff' }, 'lossy').quality).toBe(
      'lossy',
    );
  });
});

describe('audioWords, changesOf and spokenPreview', () => {
  const copy = {
    bitrate: 320,
    format: 'mp3',
    lossless: false,
    sampleRate: 96_000,
  };

  it('says some audio in words, its label among them', () => {
    expect.hasAssertions();

    expect(audioWords(flac)).toBe('FLAC, lossless, 24-bit, 96 kHz');
    expect(audioWords(mp3)).toBe('MP3, lossy, 192 kbps, 44.1 kHz');
    expect(audioWords(null)).toBe('');
  });

  it('marks what a copy changes, and nothing it keeps', () => {
    expect.hasAssertions();

    expect(changesOf({ copy, source: flac })).toEqual({
      format: true,
      quality: true,
      rate: false,
      size: true,
    });
    expect(changesOf({ copy: flac, source: flac })).toEqual({
      format: false,
      quality: false,
      rate: false,
      size: false,
    });
    expect(changesOf({ copy: null, source: flac }).format).toBe(false);
  });

  it('reads a preview as before, then after', () => {
    expect.hasAssertions();

    expect(
      spokenPreview({ copy, outcome: 'convert', reason: 'x', source: flac }),
    ).toBe(
      'FLAC, lossless, 24-bit, 96 kHz, becomes MP3, lossy, 320 kbps, 96 kHz',
    );
    expect(
      spokenPreview({
        copy: null,
        outcome: 'leave',
        reason: 'no rule converts FLAC',
        source: flac,
      }),
    ).toBe(
      'FLAC, lossless, 24-bit, 96 kHz, left as it is: no rule converts FLAC',
    );
    expect(spokenPreview({ outcome: null, reason: 'its file is gone' })).toBe(
      'Cannot be converted: its file is gone',
    );
  });
});

describe('sizes', () => {
  const source = {
    bitDepth: 16,
    channels: 2,
    duration: 300,
    format: 'flac',
    lossless: true,
    sampleRate: 44_100,
    size: 32_945_625,
  };
  const copy = {
    bitrate: 320,
    channels: 2,
    duration: 300,
    format: 'mp3',
    lossless: false,
    sampleRate: 44_100,
  };

  it('says a size as every other size on the page is said', () => {
    expect.hasAssertions();

    expect(sizeWords(32_945_625)).toBe('31.42 MB');
    expect(sizeWords(0)).toBeNull();
    expect(sizeWords(undefined)).toBeNull();
    expect(sourceSizeWords(source)).toBe('31.42 MB');
    // a summary with no size: the size the caller has for the file
    expect(sourceSizeWords({ format: 'flac' }, 1_048_576)).toBe('1 MB');
    expect(sourceSizeWords(undefined, undefined)).toBeNull();
  });

  it('marks a copy not made yet as an estimate, and one made as its real size', () => {
    expect.hasAssertions();

    // 300 s at 320 kbps, and a little for tags
    expect(copySizeOf({ copy, source })).toStrictEqual({
      bytes: 12_002_048,
      estimated: true,
      words: 'about 11.4 MB',
    });
    expect(
      copySizeOf({ copy: { ...copy, size: 12_345_678 }, source }),
    ).toStrictEqual({
      bytes: 12_345_678,
      estimated: false,
      words: '11.77 MB',
    });
    // no copy, or nothing to estimate from: nothing said
    expect(copySizeOf({ copy: null, source })).toBeNull();
    expect(
      copySizeOf({ copy: { ...copy, duration: null }, source: {} }),
    ).toBeNull();
  });

  it('says no size for a packed copy of a plain PCM source until it is made', () => {
    expect.hasAssertions();

    const aiff = { ...source, format: 'aiff', size: 52_920_054 };
    const packed = {
      bitDepth: 16,
      channels: 2,
      duration: 300,
      format: 'flac',
      lossless: true,
      sampleRate: 44_100,
    };

    // how well the music packs is not known: no estimate, no "about"
    expect(copySizeOf({ copy: packed, source: aiff })).toBeNull();
    expect(
      spokenPreview({ copy: packed, outcome: 'convert', source: aiff }),
    ).toBe(
      'AIFF, lossless, 16-bit, 44.1 kHz, 50.47 MB, becomes FLAC, lossless, 16-bit, 44.1 kHz',
    );
    // once made: its real size
    expect(
      copySizeOf({ copy: { ...packed, size: 30_000_000 }, source: aiff }),
    ).toStrictEqual({ bytes: 30_000_000, estimated: false, words: '28.61 MB' });
  });

  it('says both sizes to a screen reader, each after its audio', () => {
    expect.hasAssertions();

    expect(spokenPreview({ copy, outcome: 'convert', source })).toBe(
      'FLAC, lossless, 16-bit, 44.1 kHz, 31.42 MB, becomes MP3, lossy, 320 kbps, 44.1 kHz, about 11.4 MB',
    );
    expect(
      spokenPreview({
        copy: null,
        outcome: 'leave',
        reason: 'no rule converts FLAC',
        source,
      }),
    ).toBe(
      'FLAC, lossless, 16-bit, 44.1 kHz, 31.42 MB, left as it is: no rule converts FLAC',
    );
  });
});

describe('verdictOf and convertedIds', () => {
  it('says what will happen to each, in the server words', () => {
    expect.hasAssertions();

    const previews = [
      { id: 'a', outcome: 'convert', reason: 'it does not play FLAC' },
      { id: 'b', outcome: 'leave', reason: 'it plays it as it is' },
      {
        id: 'c',
        outcome: 'refuse',
        reason: 'MP3 is lossy, and a FLAC made from it would pass for lossless',
      },
      { id: 'd', outcome: null, reason: 'its file is gone' },
    ];

    expect(previews.map((p) => verdictOf(p).kind)).toEqual([
      'convert',
      'leave',
      'refuse',
      'unavailable',
    ]);
    expect(verdictOf(previews[2]).words).toBe(
      'Not converted: MP3 is lossy, and a FLAC made from it would pass for lossless',
    );
    expect(verdictOf(previews[3]).words).toBe(
      'Cannot be converted: its file is gone',
    );
    expect(convertedIds(previews)).toEqual(['a']);
    expect(convertedIds(undefined)).toEqual([]);
  });
});

describe('describeStatus', () => {
  it('draws each state as a distinct control', () => {
    expect.hasAssertions();

    const of = (state, message = 'x') =>
      describeStatus({ status: { message, state } });

    expect(describeStatus({})).toMatchObject({
      icon: 'exchange',
      tip: 'Convert: to an exact format, or compatible with a device',
    });
    expect(of('queued').icon).toBe('hourglass half');
    expect(of('converting').loading).toBe(true);
    expect(of('done').color).toBe('green');
    expect(of('refused', 'a copy is never raised').tip).toBe(
      'Not converted: a copy is never raised',
    );
    expect(of('failed').color).toBe('red');
    expect(isBusy({ state: 'queued' })).toBe(true);
    expect(isBusy({ state: 'done' })).toBe(false);
    expect(isBusy(undefined)).toBe(false);
  });
});

describe('describeRequest', () => {
  it('counts what was queued, and names the first refusal', () => {
    expect.hasAssertions();

    expect(describeRequest({ queued: ['a'], refused: [] })).toEqual({
      kind: 'success',
      message: 'Converting 1 file, one at a time',
    });
    expect(
      describeRequest({
        queued: ['a', 'b'],
        refused: [{ id: 'c', reason: 'its file is gone' }],
      }),
    ).toEqual({
      kind: 'warning',
      message: 'Converting 2 files; 1 file refused: its file is gone',
    });
  });
});

describe('preview and convert', () => {
  it('send the ids and hand back the answer', async () => {
    expect.assertions(4);

    api.post.mockResolvedValueOnce({ data: [{ id: 'a' }] });
    api.post.mockResolvedValueOnce({ data: { queued: ['a'], refused: [] } });

    await expect(preview(['a'])).resolves.toEqual([{ id: 'a' }]);
    expect(api.post).toHaveBeenCalledWith('/conversions/preview', {
      ids: ['a'],
    });
    await expect(convert(['a'])).resolves.toEqual({
      queued: ['a'],
      refused: [],
    });
    expect(api.post).toHaveBeenLastCalledWith('/conversions', { ids: ['a'] });
  });

  it('send the target chosen with the ids', async () => {
    expect.assertions(2);

    api.post.mockResolvedValue({ data: [] });

    await preview(['a'], { profile: 'pioneer-xdj-rx2' });
    expect(api.post).toHaveBeenLastCalledWith('/conversions/preview', {
      ids: ['a'],
      target: { profile: 'pioneer-xdj-rx2' },
    });

    await convert(['a'], { format: 'aiff', sampleRate: 44_100 });
    expect(api.post).toHaveBeenLastCalledWith('/conversions', {
      ids: ['a'],
      target: { format: 'aiff', sampleRate: 44_100 },
    });
  });

  it('fetch the profiles', async () => {
    expect.assertions(2);

    api.get.mockResolvedValueOnce({ data: [{ name: 'pioneer-xdj-rx2' }] });

    await expect(profiles()).resolves.toEqual([{ name: 'pioneer-xdj-rx2' }]);
    expect(api.get).toHaveBeenCalledWith('/conversions/profiles');
  });
});

describe('describeRequests', () => {
  it('adds up the answers of one request per group', () => {
    expect.hasAssertions();

    expect(
      describeRequests([
        { queued: ['a', 'b'], refused: [] },
        { queued: ['c'], refused: [] },
      ]),
    ).toEqual({
      kind: 'success',
      message: 'Converting 3 files, one at a time',
    });
  });
});

describe('files that are not downloads', () => {
  it('takes them as rows the dialog reads a name and extension from', () => {
    expect.hasAssertions();
    expect(
      rowsOfFiles([{ id: 'a', name: 'One.flac', path: '/Music/One.flac' }]),
    ).toStrictEqual([
      { filename: '/Music/One.flac', id: 'a', path: '/Music/One.flac' },
    ]);
  });

  it('says when every conversion has ended', () => {
    expect.hasAssertions();
    expect(
      allEnded([{ conversion: { state: 'done' } }, { conversion: null }]),
    ).toBe(true);
    expect(
      allEnded([
        { conversion: { state: 'done' } },
        { conversion: { state: 'converting' } },
      ]),
    ).toBe(false);
  });

  it('says what was refused: the one path and why, or how many', () => {
    expect.hasAssertions();
    expect(
      describeRefusedPaths([
        {
          path: '/Music/a.txt',
          reason: 'it is not an audio file conversion reads',
        },
      ]),
    ).toBe('Not converted, a.txt: it is not an audio file conversion reads');
    expect(
      describeRefusedPaths([
        { path: '/a', reason: 'there is no such file or folder' },
        { path: '/b', reason: 'it is not an absolute path' },
      ]),
    ).toBe('2 not converted; the first: there is no such file or folder');
  });
});

const batchFile = (state, progress) => ({ conversion: { progress, state } });

describe('a batch of conversions', () => {
  it('counts what has ended, and how far the whole has got', () => {
    expect.hasAssertions();
    expect(
      batchSummary([
        batchFile('done'),
        batchFile('failed'),
        batchFile('converting', 0.5),
        batchFile('queued'),
      ]),
    ).toStrictEqual({
      converted: 1,
      ended: 2,
      failed: 1,
      part: 0.625,
      total: 4,
    });
  });

  it('says where it stands in words', () => {
    expect.hasAssertions();
    expect(
      describeBatch({ converted: 2, ended: 2, failed: 0, total: 10 }),
    ).toBe('Converting 3 of 10');
    expect(
      describeBatch({ converted: 9, ended: 10, failed: 1, total: 10 }),
    ).toBe('Converted 9 of 10, 1 failed');
    expect(describeBatch({ converted: 1, ended: 1, failed: 0, total: 1 })).toBe(
      'Converted',
    );
  });
});

describe('describeDuration', () => {
  it('gives one decimal under 10 s, whole seconds to a minute, then minutes', () => {
    expect.hasAssertions();

    expect(describeDuration(3.24)).toBe('3.2 s');
    expect(describeDuration(9.96)).toBe('10 s');
    expect(describeDuration(42.4)).toBe('42 s');
    expect(describeDuration(72)).toBe('1 min 12 s');
    expect(describeDuration(120)).toBe('2 min');
    expect(describeDuration(59.8)).toBe('1 min');
  });

  it('gives nothing where there is no time', () => {
    expect.hasAssertions();

    expect(describeDuration(null)).toBe('');
    expect(describeDuration(-1)).toBe('');
  });
});

describe('describeTiming', () => {
  const ended = new Date(2_026, 11, 6, 15, 42, 5);
  const started = new Date(ended.getTime() - 3_200);
  const now = new Date(2_026, 11, 6, 18, 0, 0).getTime();

  it('says when it ended and how long it took, with the exact times in the title', () => {
    expect.hasAssertions();

    const timing = describeTiming(
      {
        endedAt: ended.toISOString(),
        startedAt: started.toISOString(),
        state: 'done',
      },
      now,
    );

    expect(timing.text).toMatch(/15.42 · took 3\.2 s$/u);
    expect(timing.title).toMatch(/^Started .*\nFinished /u);
    expect(timing.title).toMatch(/15.42.01/u);
  });

  it('says only when a failure happened, and nothing without an end', () => {
    expect.hasAssertions();

    const failed = describeTiming(
      {
        endedAt: ended.toISOString(),
        startedAt: started.toISOString(),
        state: 'failed',
      },
      now,
    );

    expect(failed.text).not.toContain('took');
    expect(failed.title).toContain('Failed ');
    expect(describeTiming({ state: 'converting' }, now)).toBeNull();
  });
});

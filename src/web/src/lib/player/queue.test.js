import { byFileName, cardRows, neighbours } from './queue';

const row = (name, extra) => ({
  direction: 'Download',
  filename: `@@share\\Artist\\${name}`,
  id: name,
  state: 'Completed, Succeeded',
  username: 'peer',
  ...extra,
});

describe('previous and next', () => {
  const list = [
    row('a.flac'),
    row('b.flac', { state: 'InProgress' }),
    row('c.jpg'),
    row('d.mp3'),
    row('e.aiff'),
  ];

  it('steps over what cannot be played', () => {
    expect.hasAssertions();

    const { next, previous } = neighbours(list, 'd.mp3');

    expect(previous).toMatchObject({ format: 'flac', id: 'a.flac' });
    expect(next).toMatchObject({ format: 'aiff', id: 'e.aiff' });
  });

  it('loops: after the last the first, before the first the last', () => {
    expect.hasAssertions();
    expect(neighbours(list, 'e.aiff').next).toMatchObject({ id: 'a.flac' });
    expect(neighbours(list, 'a.flac').previous).toMatchObject({
      id: 'e.aiff',
    });
  });

  it('has nothing for the only playable track', () => {
    expect.hasAssertions();
    expect(neighbours([row('a.flac'), row('b.jpg')], 'a.flac')).toStrictEqual({
      next: null,
      previous: null,
    });
  });

  it('has nothing for a track not in the list, or no list', () => {
    expect.hasAssertions();
    expect(neighbours(list, 'gone.flac')).toStrictEqual({
      next: null,
      previous: null,
    });
    expect(neighbours(undefined, 'a.flac')).toStrictEqual({
      next: null,
      previous: null,
    });
  });

  it('gives tracks as the player holds them', () => {
    expect.hasAssertions();
    expect(neighbours(list, 'a.flac').next).toStrictEqual({
      artist: null,
      bpmTag: null,
      file: null,
      format: 'mp3',
      id: 'd.mp3',
      title: 'd.mp3',
      username: 'peer',
    });
  });
});

describe('the cards in the order shown', () => {
  it('goes user by user, folder by folder, each folder by file name', () => {
    expect.hasAssertions();

    const users = [
      {
        directories: [
          { files: [row('z.flac'), row('m.flac')] },
          { files: [row('b.flac')] },
        ],
        username: 'first',
      },
      { directories: [{ files: [row('a.flac')] }], username: 'second' },
      { username: 'none yet' },
    ];

    expect(cardRows(users).map((file) => file.id)).toStrictEqual([
      'm.flac',
      'z.flac',
      'b.flac',
      'a.flac',
    ]);
  });

  it('leaves the folders it reads as they were', () => {
    expect.hasAssertions();

    const files = [row('z.flac'), row('m.flac')];
    cardRows([{ directories: [{ files }] }]);

    expect(files.map((file) => file.id)).toStrictEqual(['z.flac', 'm.flac']);
  });

  it('orders by the file name, not the path', () => {
    expect.hasAssertions();
    expect(
      [
        { filename: '@@a\\Zed\\b.flac' },
        { filename: '@@a\\Alpha\\c.flac' },
      ].sort(byFileName),
    ).toStrictEqual([
      { filename: '@@a\\Zed\\b.flac' },
      { filename: '@@a\\Alpha\\c.flac' },
    ]);
  });
});

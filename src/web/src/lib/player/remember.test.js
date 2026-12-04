import {
  LAST_KEY,
  MASTER_TEMPO_KEY,
  MATCH_BPM_KEY,
  MATCH_KEY,
  readLast,
  readMasterTempo,
  readMatch,
  readMatchBpm,
  readTempoRange,
  readVolume,
  setSetting,
  settingOn,
  TEMPO_KEY,
  TEMPO_RANGE_KEY,
  VOLUME_KEY,
  writeLast,
  writeMasterTempo,
  writeMatch,
  writeMatchBpm,
  writeTempoRange,
} from './remember';

const memory = (initial = {}) => {
  const values = { ...initial };

  return {
    getItem: (key) => (key in values ? values[key] : null),
    removeItem: (key) => delete values[key],
    setItem: (key, value) => {
      values[key] = String(value);
    },
    values,
  };
};

const ID = '0b9a6c7e-1d2f-4a3b-8c9d-0e1f2a3b4c5d';

describe('the remembered track', () => {
  it('reads back what was written', () => {
    const storage = memory();
    writeLast(
      {
        at: 42,
        bpmTag: 124,
        file: '/downloads/x.flac',
        format: 'flac',
        id: ID,
        tempo: -62.5,
        title: 'x',
        username: 'u',
      },
      storage,
    );
    expect(readLast(storage)).toEqual({
      at: 42,
      bpmTag: 124,
      file: '/downloads/x.flac',
      format: 'flac',
      id: ID,
      tempo: -62.5,
      title: 'x',
      username: 'u',
    });
  });

  it('reads a file that is not a whole path as none', () => {
    for (const file of ['x.flac', 42, null]) {
      const storage = memory({
        [LAST_KEY]: JSON.stringify({ file, id: ID, title: 't' }),
      });
      expect(readLast(storage).file).toBeNull();
    }
  });

  it('reads a tempo the fader could not have set as none', () => {
    // WIDE goes to ±100
    for (const tempo of [100.5, 'fast', null, -140]) {
      const storage = memory({
        [LAST_KEY]: JSON.stringify({ id: ID, tempo, title: 't' }),
      });
      expect(readLast(storage).tempo).toBe(0);
    }

    const before = memory({
      [LAST_KEY]: JSON.stringify({ id: ID, title: 't' }),
    });
    expect(readLast(before).tempo).toBe(0);
  });

  it('forgets on null, so closing the player is not undone by a reload', () => {
    const storage = memory();
    writeLast({ at: 1, id: ID, title: 'x' }, storage);
    writeLast(null, storage);
    expect(readLast(storage)).toBeNull();
  });

  it.each([
    ['not json', '{'],
    ['no id', JSON.stringify({ title: 'x' })],
    ['an id that is not an id', JSON.stringify({ id: '../etc', title: 'x' })],
    ['no title', JSON.stringify({ id: ID })],
  ])(
    'reads %s as nothing rather than as a track that cannot load',
    (_, raw) => {
      expect(readLast(memory({ [LAST_KEY]: raw }))).toBeNull();
    },
  );

  it('reads a nonsense position as the start', () => {
    const storage = memory({
      [LAST_KEY]: JSON.stringify({ at: 'x', id: ID, title: 't' }),
    });
    expect(readLast(storage).at).toBe(0);
  });

  it('survives storage that throws', () => {
    const throwing = {
      getItem: () => {
        throw new Error('blocked');
      },
    };
    expect(readLast(throwing)).toBeNull();
  });
});

describe('volume', () => {
  it('is full when never set, and clamped when set to nonsense', () => {
    expect(readVolume(memory())).toBe(1);
    expect(readVolume(memory({ [VOLUME_KEY]: '7' }))).toBe(1);
    expect(readVolume(memory({ [VOLUME_KEY]: '0.3' }))).toBe(0.3);
    expect(readVolume(memory({ [VOLUME_KEY]: 'loud' }))).toBe(1);
  });
});

describe('settings', () => {
  it('start at their defaults and keep what is set', () => {
    const storage = memory();
    expect(settingOn('slskd-player-meter', storage)).toBe(true);
    expect(settingOn('slskd-player-volume-control', storage)).toBe(false);
    expect(settingOn('slskd-player-autoplay', storage)).toBe(false);
    setSetting('slskd-player-meter', false, storage);
    expect(settingOn('slskd-player-meter', storage)).toBe(false);
  });

  it('has the tempo control off until it is switched on', () => {
    const storage = memory();
    expect(settingOn(TEMPO_KEY, storage)).toBe(false);
    setSetting(TEMPO_KEY, true, storage);
    expect(settingOn(TEMPO_KEY, storage)).toBe(true);
  });
});

describe('the tempo control', () => {
  it('starts on ±10, as a CDJ does, and keeps a range once chosen', () => {
    const storage = memory();
    expect(readTempoRange(storage)).toBe('10');

    for (const range of ['6', '16', 'wide']) {
      writeTempoRange(range, storage);
      expect(readTempoRange(storage)).toBe(range);
    }

    // the ±8 an earlier version stored is not a range any more
    expect(readTempoRange(memory({ [TEMPO_RANGE_KEY]: '8' }))).toBe('10');
    expect(readTempoRange(memory({ [TEMPO_RANGE_KEY]: 'x' }))).toBe('10');
  });

  it('has Match off, at 124, until it is set', () => {
    const storage = memory();
    expect(readMatch(storage)).toBe(false);
    expect(readMatchBpm(storage)).toBe(124);
    writeMatch(true, storage);
    writeMatchBpm(128.5, storage);
    expect(storage.values[MATCH_KEY]).toBe('on');
    expect(readMatch(storage)).toBe(true);
    expect(readMatchBpm(storage)).toBe(128.5);
    // a BPM the field would not take reads as the default
    expect(readMatchBpm(memory({ [MATCH_BPM_KEY]: '1' }))).toBe(124);
  });

  it('keeps the key unless Master Tempo is switched off', () => {
    const storage = memory();
    expect(readMasterTempo(storage)).toBe(true);
    writeMasterTempo(false, storage);
    expect(storage.values[MASTER_TEMPO_KEY]).toBe('off');
    expect(readMasterTempo(storage)).toBe(false);
  });
});

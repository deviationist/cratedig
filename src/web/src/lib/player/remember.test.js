import {
  FIXED_BPM_KEY,
  FIXED_KEY,
  LAST_KEY,
  MASTER_TEMPO_KEY,
  MIXER_METER_KEY,
  readFixed,
  readFixedBpm,
  readLast,
  readMasterTempo,
  readTempoRange,
  readVolume,
  setSetting,
  settingOn,
  SETTINGS,
  TEMPO_KEY,
  TEMPO_RANGE_KEY,
  VOLUME_KEY,
  writeFixed,
  writeFixedBpm,
  writeLast,
  writeMasterTempo,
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

  it('has the player’s parts on for a first visit: artwork, meter and its look, cursor, lanes, tempo, Signalsmith', () => {
    const storage = memory();
    const on = SETTINGS.filter((setting) =>
      settingOn(setting.key, storage),
    ).map((setting) => setting.label);

    expect(on).toEqual(
      expect.arrayContaining([
        'Album artwork',
        'Output meter',
        'Mixer-style meter (LED columns)',
        'Waveform cursor',
        'Problem lanes',
        'Tempo control',
        // shown and read in a browser only; the Mac app plays every tempo itself
        'Signalsmith player',
      ]),
    );
  });

  it('has the tempo control and the mixer-style meter on until switched off', () => {
    const storage = memory();
    expect(settingOn(TEMPO_KEY, storage)).toBe(true);
    expect(settingOn(MIXER_METER_KEY, storage)).toBe(true);
    setSetting(TEMPO_KEY, false, storage);
    setSetting(MIXER_METER_KEY, false, storage);
    expect(settingOn(TEMPO_KEY, storage)).toBe(false);
    expect(settingOn(MIXER_METER_KEY, storage)).toBe(false);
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

  it('has Fixed off, with no tempo, until it is set', () => {
    const storage = memory();
    expect(readFixed(storage)).toBe(false);
    // no default: the 124 that stood in could not be told from a typed one
    expect(readFixedBpm(storage)).toBeNull();
    writeFixed(true, storage);
    writeFixedBpm(128.5, storage);
    expect(storage.values[FIXED_KEY]).toBe('on');
    expect(readFixed(storage)).toBe(true);
    expect(readFixedBpm(storage)).toBe(128.5);
    // cleared, it is none again
    writeFixedBpm(null, storage);
    expect(storage.values[FIXED_BPM_KEY]).toBe('');
    expect(readFixedBpm(storage)).toBeNull();
    // 0 is a tempo (a standstill); what is not a number is none
    expect(readFixedBpm(memory({ [FIXED_BPM_KEY]: '0' }))).toBe(0);
    expect(readFixedBpm(memory({ [FIXED_BPM_KEY]: 'x' }))).toBeNull();
  });

  it('keeps what Match was set to: Fixed reads the keys it wrote', () => {
    const storage = memory({
      'slskd-player-tempo-match': 'on',
      'slskd-player-tempo-match-bpm': '126',
    });

    expect(readFixed(storage)).toBe(true);
    expect(readFixedBpm(storage)).toBe(126);
  });

  it('keeps the key unless Master Tempo is switched off', () => {
    const storage = memory();
    expect(readMasterTempo(storage)).toBe(true);
    writeMasterTempo(false, storage);
    expect(storage.values[MASTER_TEMPO_KEY]).toBe('off');
    expect(readMasterTempo(storage)).toBe(false);
  });
});

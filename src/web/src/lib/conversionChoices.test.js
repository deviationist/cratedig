import {
  changeFormat,
  choiceFor,
  CHOICES_KEY,
  defaultChoice,
  followingRule,
  followsRules,
  forgetChoice,
  groupProfiles,
  hasSavedChoice,
  isLossySource,
  isRuleChoice,
  LEAVE,
  mergeSame,
  normalise,
  ratesFor,
  readChoice,
  readDevice,
  rememberChoice,
  rememberDevice,
  ruleChoice,
  ruleFor,
  sourceCeilings,
  switchMode,
  targetOf,
  upTo,
} from './conversionChoices';

const memory = (initial = {}) => {
  const values = { ...initial };

  return {
    getItem: (key) => values[key] ?? null,
    setItem: (key, value) => {
      values[key] = String(value);
    },
    values,
  };
};

const PROFILES = ['pioneer-xdj-rx2', 'pioneer-cdj-3000', 'serato-dj-pro'];

const configured = (conversion) => ({ transfers: { conversion } });

const aiff = {
  bitDepth: null,
  bitrate: null,
  format: 'aiff',
  mode: 'format',
  sampleRate: null,
};

describe('remembered per extension', () => {
  it('reads back the choice last used for an extension, whatever its case', () => {
    expect.hasAssertions();

    const storage = memory();

    rememberChoice(
      'FLAC',
      { mode: 'device', profile: 'pioneer-xdj-rx2' },
      storage,
    );
    rememberChoice('wav', { ...aiff, bitDepth: 16 }, storage);

    expect(readChoice('flac', { storage })).toEqual({
      mode: 'device',
      profile: 'pioneer-xdj-rx2',
    });
    expect(readChoice('WAV', { storage })).toEqual({ ...aiff, bitDepth: 16 });
    expect(readChoice('mp3', { storage })).toBeNull();
    expect(JSON.parse(storage.values[CHOICES_KEY])).toHaveProperty('flac');
  });

  it('starts an extension with no remembered choice from the configured one', () => {
    expect.hasAssertions();

    const storage = memory();
    const options = configured({ target: 'serato-dj-pro', usesProfile: true });

    expect(
      choiceFor({ extension: 'flac', options, profiles: PROFILES, storage }),
    ).toEqual({ mode: 'device', profile: 'serato-dj-pro' });

    rememberChoice('flac', { ...aiff, sampleRate: 44_100 }, storage);

    expect(
      choiceFor({ extension: 'flac', options, profiles: PROFILES, storage }),
    ).toEqual({ ...aiff, sampleRate: 44_100 });
  });

  it('reads a store written by hand, by an older version or not at all as nothing', () => {
    expect.hasAssertions();

    const storage = memory({
      [CHOICES_KEY]: JSON.stringify({
        aiff: { mode: 'format' },
        flac: { mode: 'device', profile: 'a-toaster' },
        mp3: 'aiff',
      }),
    });

    expect(readChoice('flac', { profiles: PROFILES, storage })).toBeNull();
    expect(readChoice('mp3', { storage })).toBeNull();
    expect(readChoice('aiff', { storage })).toBeNull();
    expect(
      readChoice('flac', { storage: memory({ [CHOICES_KEY]: '{' }) }),
    ).toBeNull();
    expect(readChoice('flac', { storage: null })).toBeNull();
  });

  it('survives a store that refuses to be written', () => {
    expect.hasAssertions();

    const full = {
      getItem: () => null,
      setItem: () => {
        throw new Error('QuotaExceededError');
      },
    };

    expect(() => rememberChoice('flac', aiff, full)).not.toThrow();
  });
});

describe('defaultChoice', () => {
  it('is the configured format, or the configured device, or AIFF', () => {
    expect.hasAssertions();

    expect(
      defaultChoice(
        configured({
          bitrate: 256,
          custom: { bitDepth: 16, format: 'flac', sampleRate: 48_000 },
          usesProfile: false,
        }),
      ),
    ).toEqual({
      bitDepth: 16,
      bitrate: null,
      format: 'flac',
      mode: 'format',
      sampleRate: 48_000,
    });
    expect(
      defaultChoice(
        configured({ target: 'pioneer-cdj-3000', usesProfile: true }),
        PROFILES,
      ),
    ).toEqual({ mode: 'device', profile: 'pioneer-cdj-3000' });
    expect(defaultChoice(undefined)).toEqual(aiff);
  });
});

describe('normalise and changeFormat', () => {
  it('keeps what still fits the format and drops what does not', () => {
    expect.hasAssertions();

    const lossless = { ...aiff, bitDepth: 24, sampleRate: 96_000 };

    // to MP3: no depth, the highest bitrate, and a rate MP3 has not got goes
    expect(changeFormat(lossless, { format: 'mp3' })).toEqual({
      bitDepth: null,
      bitrate: 320,
      format: 'mp3',
      mode: 'format',
      sampleRate: null,
    });

    // to FLAC: the depth and rate stay
    expect(changeFormat(lossless, { format: 'flac' })).toEqual({
      ...lossless,
      format: 'flac',
    });

    // 32 bits as the server writes them: AIFF and WAV, not FLAC
    expect(normalise({ ...aiff, bitDepth: 32 }).bitDepth).toBe(32);
    expect(
      normalise({ ...aiff, bitDepth: 32, format: 'flac' }).bitDepth,
    ).toBeNull();
    expect(normalise({ ...aiff, bitDepth: 20 }).bitDepth).toBeNull();
    expect(normalise({ format: 'opus', mode: 'format' })).toBeNull();
    expect(ratesFor('mp3')).toEqual([32_000, 44_100, 48_000]);
    expect(ratesFor('aac')).not.toContain(176_400);
  });
});

describe('switchMode', () => {
  it('goes to a device, or back to the configured format', () => {
    expect.hasAssertions();

    const options = configured({
      custom: { format: 'wav' },
      usesProfile: false,
    });

    expect(
      switchMode({ choice: aiff, mode: 'device', options, profiles: PROFILES }),
    ).toEqual({ mode: 'device', profile: 'pioneer-xdj-rx2' });
    expect(
      switchMode({
        choice: { mode: 'device', profile: 'serato-dj-pro' },
        mode: 'format',
        options,
        profiles: PROFILES,
      }),
    ).toEqual({ ...aiff, format: 'wav' });
    expect(
      switchMode({ choice: aiff, mode: 'format', options, profiles: PROFILES }),
    ).toBe(aiff);
  });
});

// a DJ's rules, as the server says they are in effect
const RULES = [
  { bitDepth: 24, bitrate: null, format: 'aiff', from: ['flac', 'wav'] },
  { bitDepth: null, bitrate: 256, format: 'mp3', from: ['aac'] },
];

const byRules = (rulesInEffect = RULES) =>
  configured({ rulesInEffect, target: 'custom', usesProfile: false });

describe('starting from the rules', () => {
  it('starts each type from its rule, as the exact format the rule writes', () => {
    expect.hasAssertions();

    const storage = memory();
    const options = byRules();

    expect(
      choiceFor({ extension: 'flac', options, storage, type: 'flac' }),
    ).toEqual({ ...aiff, bitDepth: 24, byRule: true });
    expect(
      choiceFor({ extension: 'wav', options, storage, type: 'wav' }),
    ).toEqual({ ...aiff, bitDepth: 24, byRule: true });
    expect(
      choiceFor({ extension: 'm4a', options, storage, type: 'aac' }),
    ).toEqual({
      bitDepth: null,
      bitrate: 256,
      byRule: true,
      format: 'mp3',
      mode: 'format',
      sampleRate: null,
    });
  });

  it('starts a type with no rule from its remembered choice, or leaves it', () => {
    expect.hasAssertions();

    const storage = memory();
    const options = byRules();

    // an M4A of ALAC is a type of its own, and no rule names it
    expect(
      choiceFor({ extension: 'm4a', options, storage, type: 'alac' }),
    ).toEqual(LEAVE);
    expect(
      choiceFor({ extension: 'mp3', options, storage, type: 'mp3' }),
    ).toEqual(LEAVE);

    rememberChoice('mp3', { ...aiff, format: 'wav' }, storage);
    expect(
      choiceFor({ extension: 'mp3', options, storage, type: 'mp3' }),
    ).toEqual({ ...aiff, format: 'wav' });

    // a remembered choice never wins over a rule
    rememberChoice(
      'flac',
      { mode: 'device', profile: 'serato-dj-pro' },
      storage,
    );
    expect(
      choiceFor({ extension: 'flac', options, storage, type: 'flac' }),
    ).toEqual({ ...aiff, bitDepth: 24, byRule: true });

    // and with no rules at all, every type is left unless remembered
    expect(
      choiceFor({
        extension: 'wav',
        options: byRules([]),
        storage,
        type: 'wav',
      }),
    ).toEqual(LEAVE);
  });

  it('follows rules only where the server converts by them', () => {
    expect.hasAssertions();

    expect(followsRules(byRules())).toBe(true);
    expect(
      followsRules(
        configured({
          rulesInEffect: RULES,
          target: 'serato-dj-pro',
          usesProfile: true,
        }),
      ),
    ).toBe(false);
    expect(ruleFor(byRules(), 'aac')?.format).toBe('mp3');
    expect(ruleFor(byRules(), 'alac')).toBeNull();
    expect(ruleFor(byRules(), undefined)).toBeNull();
  });

  it('brings a bitrate between the steps down to the step below, as the server does', () => {
    expect.hasAssertions();

    expect(
      ruleChoice({ bitrate: 250, format: 'aac', from: ['ogg'] }).bitrate,
    ).toBe(224);
    expect(
      ruleChoice({ bitDepth: 32, format: 'wav', from: ['aiff'] }).bitDepth,
    ).toBe(32);
    expect(ruleChoice({ format: 'opus', from: ['flac'] })).toBeNull();
  });

  it('says whether a choice is still the rule, and goes back to the rule for an exact format', () => {
    expect.hasAssertions();

    const options = byRules();
    const rule = ruleFor(options, 'flac');

    expect(isRuleChoice({ ...aiff, bitDepth: 24 }, rule)).toBe(true);
    expect(isRuleChoice({ ...aiff, bitDepth: 16 }, rule)).toBe(false);
    expect(isRuleChoice(aiff, null)).toBe(false);

    expect(
      switchMode({
        choice: LEAVE,
        mode: 'format',
        options,
        profiles: PROFILES,
        type: 'flac',
      }),
    ).toEqual({ ...aiff, bitDepth: 24 });
    expect(
      switchMode({
        choice: aiff,
        mode: 'leave',
        options,
        profiles: PROFILES,
        type: 'flac',
      }),
    ).toEqual(LEAVE);
  });
});

describe('targetOf', () => {
  it('asks nothing of the server for files left as they are', () => {
    expect.hasAssertions();

    expect(targetOf(LEAVE)).toBeNull();
    expect(normalise({ mode: 'leave' })).toEqual(LEAVE);
  });

  it('sends a device by name, and a format with its parts', () => {
    expect.hasAssertions();

    expect(targetOf({ mode: 'device', profile: 'serato-dj-pro' })).toEqual({
      profile: 'serato-dj-pro',
    });
    expect(targetOf({ ...aiff, bitDepth: 16, sampleRate: 44_100 })).toEqual({
      bitDepth: 16,
      bitrate: null,
      format: 'aiff',
      sampleRate: 44_100,
    });
  });
});

describe('lossy source types', () => {
  it('are MP3, AAC, Ogg, Opus and WMA; an M4A is neither until the server says', () => {
    for (const type of ['mp3', 'aac', 'ogg', 'opus', 'wma']) {
      expect(isLossySource(type)).toBe(true);
    }

    for (const type of ['flac', 'wav', 'aiff', 'alac', 'ape', 'wv', 'm4a']) {
      expect(isLossySource(type)).toBe(false);
    }
  });
});

describe('switching a lossy group to an exact format', () => {
  it('starts at MP3, not at a lossless format it cannot become', () => {
    const choice = switchMode({
      choice: LEAVE,
      mode: 'format',
      options: { format: 'aiff', target: 'custom' },
      profiles: [],
      type: 'mp3',
    });

    expect(choice).toMatchObject({ format: 'mp3', mode: 'format' });
    expect(
      switchMode({
        choice: LEAVE,
        mode: 'format',
        options: { format: 'aiff', target: 'custom' },
        profiles: [],
        type: 'flac',
      }).format,
    ).not.toBe('mp3');
  });
});

describe('what is worth offering for a group', () => {
  it('goes no higher than the highest its files have, where every file is known', () => {
    expect(
      sourceCeilings([
        { bitDepth: 24, sampleRate: 44_100 },
        { bitDepth: 16, sampleRate: 48_000 },
      ]),
    ).toMatchObject({ bitDepth: 24, bitrate: null, sampleRate: 48_000 });
    expect(
      sourceCeilings([{ sampleRate: 44_100 }, { sampleRate: 44_100 }]).same
        .sampleRate,
    ).toBe(44_100);
    expect(
      mergeSame(
        [
          { text: 'Same as the source', value: 'same' },
          { text: '32 kHz', value: 32_000 },
          { text: '44.1 kHz', value: 44_100 },
        ],
        44_100,
      ),
    ).toEqual([
      { text: '44.1 kHz (unchanged)', value: 'same' },
      { text: '32 kHz', value: 32_000 },
    ]);
    // one file not known yet: nothing capped
    expect(
      sourceCeilings([{ sampleRate: 44_100 }, undefined]).sampleRate,
    ).toBeNull();

    const options = [
      { value: 'same' },
      { value: 44_100 },
      { value: 48_000 },
      { value: 96_000 },
    ];

    expect(upTo(options, 44_100).map((option) => option.value)).toEqual([
      'same',
      44_100,
    ]);
    expect(upTo(options, null)).toBe(options);
    // a ceiling under every value leaves them all, rather than none
    expect(upTo(options, 22_050)).toBe(options);
  });
});

describe('a saved choice, kept only when asked', () => {
  it('is saved, known, and forgotten for its extension alone', () => {
    const storage = memory();
    const choice = {
      bitDepth: null,
      bitrate: null,
      format: 'flac',
      mode: 'format',
      sampleRate: null,
    };

    expect(hasSavedChoice('aiff', storage)).toBe(false);

    rememberChoice('aiff', choice, storage);
    rememberChoice('wav', choice, storage);

    expect(hasSavedChoice('aiff', storage)).toBe(true);

    forgetChoice('aiff', storage);

    expect(hasSavedChoice('aiff', storage)).toBe(false);
    expect(hasSavedChoice('wav', storage)).toBe(true);
  });
});

describe('following a rule', () => {
  it('is marked, and any change makes it a one-off', () => {
    const rule = { bitDepth: 24, format: 'aiff', from: ['flac'] };
    const followed = followingRule(rule);

    expect(followed).toMatchObject({ byRule: true, format: 'aiff' });
    expect(followingRule(null)).toBeNull();
    expect(
      changeFormat(followed, { sampleRate: 44_100 }).byRule,
    ).toBeUndefined();
  });
});

describe('the device last picked', () => {
  it('is kept apart from the saved choices, and is where Compatible with starts', () => {
    const storage = memory();

    expect(readDevice(storage)).toBeNull();

    rememberDevice('pioneer-xdj-rx', storage);
    rememberDevice('', storage);

    expect(readDevice(storage)).toBe('pioneer-xdj-rx');
    expect(storage.getItem(CHOICES_KEY)).toBeNull();

    window.localStorage.setItem('slskd-conversion-device', 'serato-dj-pro');

    try {
      expect(
        switchMode({
          choice: LEAVE,
          mode: 'device',
          options: { target: 'custom' },
          profiles: ['pioneer-xdj-rx', 'serato-dj-pro'],
          type: 'flac',
        }),
      ).toEqual({ mode: 'device', profile: 'serato-dj-pro' });
    } finally {
      window.localStorage.removeItem('slskd-conversion-device');
    }
  });
});

describe('groupProfiles', () => {
  it('groups by brand A to Z with Software last, and models A to Z within each, case ignored', () => {
    expect.hasAssertions();

    const groups = groupProfiles([
      {
        brand: 'Software',
        label: 'Traktor Pro',
        model: 'Traktor Pro',
        name: 'traktor-pro',
      },
      {
        brand: 'Pioneer DJ',
        label: 'Pioneer DJ XDJ-RX',
        model: 'XDJ-RX',
        name: 'pioneer-xdj-rx',
      },
      {
        brand: 'Software',
        label: 'rekordbox',
        model: 'rekordbox',
        name: 'rekordbox',
      },
      {
        brand: 'Denon DJ',
        label: 'Denon DJ SC6000',
        model: 'SC6000',
        name: 'denon',
      },
      {
        brand: 'Pioneer DJ',
        label: 'Pioneer DJ CDJ-3000',
        model: 'CDJ-3000',
        name: 'pioneer-cdj-3000',
      },
      {
        brand: 'AlphaTheta',
        label: 'AlphaTheta XDJ-AZ',
        model: 'XDJ-AZ',
        name: 'alphatheta-xdj-az',
      },
      {
        brand: 'Software',
        label: 'Serato DJ Pro',
        model: 'Serato DJ Pro',
        name: 'serato-dj-pro',
      },
    ]);

    expect(groups.map(({ brand }) => brand)).toEqual([
      'AlphaTheta',
      'Denon DJ',
      'Pioneer DJ',
      'Software',
    ]);
    expect(groups[2].profiles.map(({ model }) => model)).toEqual([
      'CDJ-3000',
      'XDJ-RX',
    ]);
    // "rekordbox" between "Pioneer" and "Serato", whatever its case
    expect(groups[3].profiles.map(({ model }) => model)).toEqual([
      'rekordbox',
      'Serato DJ Pro',
      'Traktor Pro',
    ]);
    expect(groups[2].profiles[0].label).toBe('Pioneer DJ CDJ-3000');
  });

  it('stands in the maker or Software and the label where a profile has no brand or model', () => {
    expect.hasAssertions();

    expect(
      groupProfiles([
        { kind: 'software', label: 'Serato DJ Pro', name: 'serato-dj-pro' },
        {
          kind: 'hardware',
          label: 'Acme One',
          maker: 'Acme',
          name: 'acme-one',
        },
      ]),
    ).toEqual([
      {
        brand: 'Acme',
        profiles: [
          {
            brand: 'Acme',
            kind: 'hardware',
            label: 'Acme One',
            maker: 'Acme',
            model: 'Acme One',
            name: 'acme-one',
          },
        ],
      },
      {
        brand: 'Software',
        profiles: [
          {
            brand: 'Software',
            kind: 'software',
            label: 'Serato DJ Pro',
            model: 'Serato DJ Pro',
            name: 'serato-dj-pro',
          },
        ],
      },
    ]);
    expect(groupProfiles(null)).toEqual([]);
  });
});

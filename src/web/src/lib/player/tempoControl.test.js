import {
  applyTempo,
  bpmAt,
  bpmLabel,
  bpmTyped,
  clampExact,
  clampPct,
  deckBpm,
  direction,
  fixedPct,
  measuredBpm,
  MIN_RATE,
  parseBpm,
  rangeInUse,
  rangeLabel,
  RANGES,
  rateOf,
  signed,
  SPAN,
  STEP,
  stops,
  tempoChanges,
} from './tempoControl';

describe('the ranges', () => {
  it('are a CDJ’s four, in its steps', () => {
    expect(RANGES.map(rangeLabel)).toEqual(['±6%', '±10%', '±16%', 'WIDE']);
    expect(RANGES.map((range) => SPAN[range])).toEqual([6, 10, 16, 100]);
    expect(RANGES.map((range) => STEP[range])).toEqual([0.02, 0.05, 0.05, 0.5]);
  });
});

describe('the fader', () => {
  it('stays inside its range and on its steps', () => {
    expect(clampPct(12, '10')).toBe(10);
    expect(clampPct(-20, '16')).toBe(-16);
    expect(clampPct(-140, 'wide')).toBe(-100);
    expect(clampPct(1.013, '6')).toBe(1.02);
    expect(clampPct(1.013, '16')).toBe(1);
    expect(clampPct(1.3, 'wide')).toBe(1.5);
    expect(clampPct(Number.NaN, '10')).toBe(0);
    expect(Object.is(clampPct(-0.001, '6'), 0)).toBe(true);
  });

  it('keeps a typed tempo exact, inside the range', () => {
    expect(clampExact(-1.953_125, '10')).toBe(-1.953_125);
    expect(clampExact(17.2, '16')).toBe(16);
    expect(clampExact('x', '16')).toBe(0);
  });

  it('is a rate of 1 at 0, and never stops at the bottom of WIDE', () => {
    expect(rateOf(0)).toBe(1);
    expect(rateOf(4)).toBeCloseTo(1.04);
    expect(rateOf(-16)).toBeCloseTo(0.84);
    expect(rateOf(100)).toBe(2);
    // −100% would be a rate of 0: a pause in the Mac app, a stopped clock in
    // a browser. 1/16 instead, the slowest Chrome takes
    expect(rateOf(-100)).toBe(MIN_RATE);
    expect(MIN_RATE).toBe(1 / 16);
    expect(rateOf(-99.5)).toBe(MIN_RATE);
    expect(rateOf(-50)).toBe(0.5);
  });
});

describe('the readout', () => {
  it('signs the change with a real minus, and none at 0', () => {
    expect(signed(2.5)).toBe('+2.50%');
    expect(signed(-1.2)).toBe('−1.20%');
    expect(signed(0)).toBe('0.00%');
    expect(signed(-0.001)).toBe('0.00%');
    expect(direction(0.02)).toBe('up');
    expect(direction(-0.02)).toBe('down');
    expect(direction(0)).toBe('zero');
  });

  it('gives one decimal in WIDE, whose step is half a percent', () => {
    expect(signed(-50, 'wide')).toBe('−50.0%');
    expect(signed(-50, '16')).toBe('−50.00%');
  });

  it('gives the BPM it plays at, as a deck shows it', () => {
    expect(bpmAt(128, -2)).toBeCloseTo(125.44);
    expect(bpmAt(undefined, -2)).toBeNull();
    // the fader's figure: 0 where the track stops, not the 1/16 it is held at
    // just above
    expect(bpmAt(128, -100)).toBe(0);
    expect(bpmAt(128, -99.5)).toBeCloseTo(0.64);
    expect(stops(-100)).toBe(true);
    expect(stops(-99.5)).toBe(false);
    expect(deckBpm(177.26)).toBe('177.3');
  });

  it('reads the measured tempo from the analysis, the one at the start', () => {
    expect(measuredBpm({ tempo: { bpm: 174.5 } })).toBe(174.5);
    expect(measuredBpm({ tempo: { bpm: 0 } })).toBeNull();
    expect(measuredBpm({})).toBeNull();
    expect(measuredBpm(null)).toBeNull();
  });

  // the rule itself is tempoRange's, tested with it (tempo.test.js): this is
  // only that the readout asks it
  it('takes a tempo as changing where the shared rule finds a range', () => {
    const steps = [
      { bpm: 120, from: 0, to: 30 },
      { bpm: 128, from: 30, to: 60 },
    ];

    expect(tempoChanges({ tempo: { constant: false, segments: steps } })).toBe(
      true,
    );
    expect(tempoChanges({ tempo: { constant: true, segments: steps } })).toBe(
      false,
    );
    expect(tempoChanges(null)).toBe(false);
  });
});

describe('a typed BPM', () => {
  it('is whole or has one or two decimals, with a point or a comma', () => {
    expect(parseBpm('124')).toBe(124);
    expect(parseBpm(' 125.5 ')).toBe(125.5);
    expect(parseBpm('125,25')).toBe(125.25);
    expect(parseBpm('125.255')).toBeNull();
    expect(parseBpm('fast')).toBeNull();
    expect(parseBpm('')).toBeNull();
  });

  // it took only 40 to 300, and a fixed 20 on a 142 track was put back as a
  // typo while the fader in WIDE went to the bottom: the range bounds it now
  it('is any number from 0; the range, not a list of tempos, bounds it', () => {
    for (const [typed, value] of [
      ['0', 0],
      ['5', 5],
      ['20', 20],
      ['124', 124],
      ['124,5', 124.5],
      ['999.99', 999.99],
    ]) {
      expect(parseBpm(typed)).toBe(value);
    }

    for (const typed of ['', '.', '1.2.3', 'abc', '-5', '1e2']) {
      expect(parseBpm(typed)).toBeNull();
    }
  });
});

describe('what a BPM field lets be typed', () => {
  it('digits and one point get through, a comma as the point', () => {
    for (const typed of [
      '',
      '1',
      '12',
      '124',
      '124.',
      '124.5',
      '124.55',
      '.5',
    ]) {
      expect(bpmTyped(typed)).toBe(typed);
    }

    expect(bpmTyped('124,5')).toBe('124.5');
  });

  it('anything else is refused, as is a fourth digit or a third decimal', () => {
    for (const typed of [
      'a',
      '12a',
      '1-2',
      '1 2',
      '124.5.',
      '1.2.3',
      '1244',
      '124.555',
      '+124',
      '1e2',
    ]) {
      expect(bpmTyped(typed)).toBeNull();
    }
  });

  it('reads on a button with no trailing zeros', () => {
    expect(bpmLabel(126)).toBe('126');
    expect(bpmLabel(126.5)).toBe('126.5');
    expect(bpmLabel(126.25)).toBe('126.25');
  });
});

describe('Fixed', () => {
  it('works out the exact percentage from the track’s own BPM', () => {
    expect(fixedPct(124, 128)).toEqual({ pct: -3.125, range: '6', why: null });
    expect(fixedPct(124, 120).pct).toBeCloseTo(3.333_3, 4);
  });

  it('names the narrowest range that reaches the tempo', () => {
    // −3.13%, −6.26%, −11.43%
    expect(fixedPct(124, 128).range).toBe('6');
    expect(fixedPct(120, 128.02).range).toBe('10');
    expect(fixedPct(124, 140).range).toBe('16');
    // 20% away: beyond ±16, so WIDE, rather than refused
    expect(fixedPct(124, 155).range).toBe('wide');
    expect(fixedPct(124, 174).why).toBeNull();
  });

  it('plays as recorded and says why, rather than guess', () => {
    expect(fixedPct(260, 128)).toEqual({
      pct: 0,
      range: null,
      why: 'it would need +103.13%, beyond WIDE',
    });
    expect(fixedPct(124, null)).toEqual({
      pct: 0,
      range: null,
      why: 'this track has no BPM',
    });
    expect(fixedPct(124, undefined)).toEqual({
      pct: 0,
      range: null,
      why: 'its BPM is not measured yet',
    });
  });

  it('never takes half or double time for the same tempo: 87 on a 174 track is half its speed', () => {
    const { pct, range } = fixedPct(87, 174);

    expect(pct).toBeCloseTo(-50, 9);
    expect(range).toBe('wide');
  });

  it('reaches a tempo far below the track in WIDE, and 0 is its bottom', () => {
    // 20 on a 142.01 track: −85.92%
    const { pct, range } = fixedPct(20, 142.01);

    expect(pct).toBeCloseTo(-85.917, 2);
    expect(range).toBe('wide');
    expect(fixedPct(0, 128)).toEqual({ pct: -100, range: 'wide', why: null });
    expect(stops(fixedPct(0, 128).pct)).toBe(true);
  });
});

describe('the range in use', () => {
  it('is the chosen one, unless Fixed needs a wider one', () => {
    expect(rangeInUse('16', null)).toBe('16');
    expect(rangeInUse('16', 'wide')).toBe('wide');
    // never narrowed: a chosen range wider than needed stays
    expect(rangeInUse('wide', '6')).toBe('wide');
    expect(rangeInUse('10', '10')).toBe('10');
  });
});

describe('putting it on the element', () => {
  it('sets both rates and the pitch, and survives a rate refused', () => {
    const element = document.createElement('audio');
    applyTempo(element, 1.08, false);

    expect(element.playbackRate).toBeCloseTo(1.08);
    expect(element.defaultPlaybackRate).toBeCloseTo(1.08);
    expect(element.preservesPitch).toBe(false);

    const refusing = {
      get defaultPlaybackRate() {
        return 1;
      },
      set defaultPlaybackRate(_) {
        throw new DOMException('no', 'NotSupportedError');
      },
    };

    expect(() => applyTempo(refusing, 0.5, true)).not.toThrow();
    expect(refusing.preservesPitch).toBe(true);
    expect(() => applyTempo(null, 1, true)).not.toThrow();
  });

  it('sets the prefixed pitch too, where the browser has only that', () => {
    const element = { webkitPreservesPitch: true };
    applyTempo(element, 1, false);

    expect(element.webkitPreservesPitch).toBe(false);
  });
});

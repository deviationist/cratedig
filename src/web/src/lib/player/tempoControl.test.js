import {
  applyTempo,
  bpmAt,
  clampExact,
  clampPct,
  deckBpm,
  direction,
  matchPct,
  measuredBpm,
  MIN_RATE,
  parseBpm,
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

  it('is a tempo, not a typo on the way to one', () => {
    expect(parseBpm('1')).toBeNull();
    expect(parseBpm('12')).toBeNull();
    expect(parseBpm('40')).toBe(40);
    expect(parseBpm('300')).toBe(300);
    expect(parseBpm('301')).toBeNull();
  });
});

describe('Match', () => {
  it('works out the exact percentage from the track’s own BPM', () => {
    expect(matchPct(124, 128, '10')).toEqual({ pct: -3.125, why: null });
    expect(matchPct(124, 120, '6').pct).toBeCloseTo(3.333_3, 4);
  });

  it('plays as recorded and says why, rather than guess', () => {
    expect(matchPct(124, 174, '10')).toEqual({
      pct: 0,
      why: 'it would need −28.74%, beyond ±10%',
    });
    expect(matchPct(124, 174, 'wide').why).toBeNull();
    expect(matchPct(124, null, '10')).toEqual({
      pct: 0,
      why: 'this track has no BPM',
    });
    expect(matchPct(124, undefined, '10')).toEqual({
      pct: 0,
      why: 'its BPM is not measured yet',
    });
  });

  it('never halves or doubles: 87 is not 174', () => {
    expect(matchPct(87, 174, '16').why).toMatch(/beyond/u);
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

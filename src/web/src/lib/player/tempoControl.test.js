import {
  applyTempo,
  bpmAt,
  clampPct,
  describeRate,
  direction,
  measuredBpm,
  rateOf,
  signed,
  tempoChanges,
} from './tempoControl';

describe('the fader', () => {
  it('stays inside its range and on its steps', () => {
    expect(clampPct(12, '8')).toBe(8);
    expect(clampPct(-20, '16')).toBe(-16);
    expect(clampPct(1.013, '8')).toBe(1.02);
    expect(clampPct(1.013, '16')).toBe(1);
    expect(clampPct(Number.NaN, '8')).toBe(0);
    expect(Object.is(clampPct(-0.001, '8'), 0)).toBe(true);
  });

  it('is a rate of 1 at 0', () => {
    expect(rateOf(0)).toBe(1);
    expect(rateOf(4)).toBeCloseTo(1.04);
    expect(rateOf(-16)).toBeCloseTo(0.84);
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

  it('gives the measured tempo and the tempo it plays at', () => {
    expect(describeRate(128, 4)).toBe('128.00 → 133.12 BPM');
    expect(describeRate(128, 0)).toBe('128.00 BPM');
    expect(describeRate(null, 4)).toBeNull();
    expect(bpmAt(128, -2)).toBe('125.44 BPM');
    expect(bpmAt(undefined, -2)).toBeNull();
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

import { describeTempo, tempoRange, triedTempo } from './tempo';

const analysis = (over = {}) => ({
  provider: { name: 'cratedig', version: 'cratedig-v1+t1' },
  ...over,
});

const constant = {
  bpm: 128,
  confidence: 0.97,
  constant: true,
  segments: [{ bpm: 128, from: 0, to: 30 }],
};

describe('describeTempo', () => {
  it('shows a constant tempo to the hundredth, as a library does', () => {
    expect(describeTempo(analysis({ tempo: constant }))).toBe(
      'Tempo: 128.00 BPM',
    );
    expect(
      describeTempo(analysis({ tempo: { ...constant, bpm: 123.45 } })),
    ).toBe('Tempo: 123.45 BPM');
  });

  it('shows double time as measured, without halving it', () => {
    expect(
      describeTempo(
        analysis({
          tempo: {
            ...constant,
            bpm: 172,
            segments: [{ bpm: 172, from: 0, to: 30 }],
          },
        }),
      ),
    ).toBe('Tempo: 172.00 BPM');
  });

  it('shows where a changing tempo starts and how far it moves', () => {
    const tempo = {
      bpm: 120,
      confidence: 0.8,
      constant: false,
      segments: [
        { bpm: 120, from: 0, to: 30 },
        { bpm: 126, from: 30, to: 60 },
      ],
    };

    expect(describeTempo(analysis({ tempo }))).toBe(
      'Tempo: 120.00 BPM at the start, changing between 120.00 and 126.00 BPM',
    );
  });

  it('calls a tempo constant where its drift does not show at two decimals', () => {
    // as the helper reported a track it called not constant: segments a few
    // thousandths apart, which the line would have shown as 128.00 to 128.00
    const tempo = {
      bpm: 128,
      confidence: 0.9,
      constant: false,
      segments: [
        { bpm: 127.998, from: 0, to: 30 },
        { bpm: 128.003, from: 30, to: 60 },
      ],
    };

    expect(describeTempo(analysis({ tempo }))).toBe('Tempo: 128.00 BPM');
    expect(tempoRange(tempo)).toBeNull();
  });

  it('says "not measured" when the analyser tried and has no tempo', () => {
    expect(describeTempo(analysis())).toBe('Tempo: not measured');
    // a tempo that is not one is not shown as one
    expect(describeTempo(analysis({ tempo: { bpm: 0 } }))).toBe(
      'Tempo: not measured',
    );
    expect(describeTempo(analysis({ tempo: { bpm: '128' } }))).toBe(
      'Tempo: not measured',
    );
  });

  it('says nothing for an analyser that does not measure tempo', () => {
    expect(
      describeTempo({ provider: { name: 'cratedig', version: 'cratedig-v1' } }),
    ).toBeNull();
    expect(
      describeTempo({ provider: { name: 'media-bridge', version: 'v6' } }),
    ).toBeNull();
    expect(describeTempo(null)).toBeNull();
  });

  it('shows a tempo whoever measured it', () => {
    expect(
      describeTempo({
        provider: { name: 'media-bridge', version: 'v7' },
        tempo: constant,
      }),
    ).toBe('Tempo: 128.00 BPM');
  });
});

describe('triedTempo', () => {
  it('reads the tempo part of the label', () => {
    expect(triedTempo(analysis())).toBe(true);
    expect(
      triedTempo(analysis({ provider: { version: 'cratedig-v2+t3' } })),
    ).toBe(true);
    expect(triedTempo(analysis({ provider: { version: 'cratedig-v1' } }))).toBe(
      false,
    );
    expect(triedTempo({})).toBe(false);
  });
});

describe('tempoRange', () => {
  it('gives the lowest and highest of a tempo that changes as shown', () => {
    expect(
      tempoRange({
        bpm: 120,
        constant: false,
        segments: [
          { bpm: 120, from: 0, to: 30 },
          { bpm: 126, from: 30, to: 60 },
        ],
      }),
    ).toEqual({ high: 126, low: 120 });
  });

  it('gives none for a constant tempo, one segment, or no tempo', () => {
    expect(tempoRange(constant)).toBeNull();
    expect(
      tempoRange({
        bpm: 128,
        constant: false,
        segments: [{ bpm: 128, from: 0, to: 30 }],
      }),
    ).toBeNull();
    expect(tempoRange(undefined)).toBeNull();
  });
});

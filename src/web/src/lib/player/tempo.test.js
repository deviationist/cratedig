import {
  describeTempo,
  tagBpmText,
  tagDisagrees,
  tempoRange,
  triedTempo,
} from './tempo';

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
      describeTempo({ provider: { name: 'other-analyser', version: 'v6' } }),
    ).toBeNull();
    expect(describeTempo(null)).toBeNull();
  });

  it('shows a tempo whoever measured it', () => {
    expect(
      describeTempo({
        provider: { name: 'other-analyser', version: 'v7' },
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

describe('the file tag in the findings', () => {
  it('shows the file tag first, with the digits it holds', () => {
    expect(
      describeTempo(
        analysis({ fileTag: { bpm: 128, measured: false }, tempo: constant }),
      ),
    ).toBe("Tempo: 128 BPM, from the file's tag");
    expect(
      describeTempo(
        analysis({
          fileTag: { bpm: 127.5, measured: false },
          provider: { version: 'cratedig-v1' },
        }),
      ),
    ).toBe("Tempo: 127.50 BPM, from the file's tag");
  });

  it('names the measured tempo beside a tag only where the two clearly disagree', () => {
    expect(
      describeTempo(
        analysis({ fileTag: { bpm: 98, measured: false }, tempo: constant }),
      ),
    ).toBe(
      "Tempo: 98 BPM, from the file's tag; measured 128.00 BPM, which does not match it",
    );

    // half time is the same tempo counted another way
    expect(
      describeTempo(
        analysis({ fileTag: { bpm: 64, measured: false }, tempo: constant }),
      ),
    ).toBe("Tempo: 64 BPM, from the file's tag");
  });

  it('shows the measurement where the tag is the one cratedig wrote from it', () => {
    expect(
      describeTempo(
        analysis({
          fileTag: { bpm: 128, measured: true },
          tempo: { ...constant, bpm: 127.98 },
        }),
      ),
    ).toBe('Tempo: 127.98 BPM');
  });

  it('shows a tag where the analyser has no tempo, and not "not measured"', () => {
    expect(
      describeTempo(analysis({ fileTag: { bpm: 140, measured: false } })),
    ).toBe("Tempo: 140 BPM, from the file's tag");
  });
});

describe('tagDisagrees', () => {
  it('lets a whole-beat tag sit within one beat of the measurement', () => {
    expect(tagDisagrees(128, 127.98)).toBe(false);
    expect(tagDisagrees(127, 127.98)).toBe(false);
    expect(tagDisagrees(128, 127.01)).toBe(false);
    expect(tagDisagrees(128, 126.9)).toBe(true);
  });

  it('takes half and double time as the same tempo', () => {
    expect(tagDisagrees(86, 172)).toBe(false);
    expect(tagDisagrees(87, 173.1)).toBe(false);
    expect(tagDisagrees(172, 86.02)).toBe(false);
    expect(tagDisagrees(128, 96)).toBe(true);
  });

  it('needs both', () => {
    expect(tagDisagrees(128, null)).toBe(false);
    expect(tagDisagrees(undefined, 128)).toBe(false);
    expect(tagDisagrees(0, 128)).toBe(false);
  });
});

describe('tagBpmText', () => {
  it('writes whole beats as they are and anything else in hundredths', () => {
    expect(tagBpmText(128)).toBe('128');
    expect(tagBpmText(127.5)).toBe('127.50');
    expect(tagBpmText(86.456)).toBe('86.46');
  });
});

import api from './api';
import * as watch from './conversionWatch';

jest.mock('./api', () => ({ get: jest.fn() }));

const answers = (...lists) => {
  for (const data of lists) api.get.mockResolvedValueOnce({ data });
};

const settle = async () => {
  for (let round = 0; round < 5; round++) {
    // eslint-disable-next-line no-await-in-loop
    await Promise.resolve();
  }
};

describe('conversionWatch', () => {
  beforeEach(() => {
    jest.useFakeTimers();
    api.get.mockReset();
    watch.reset();
  });

  afterEach(() => {
    watch.reset();
    jest.useRealTimers();
  });

  it('asks again until every file has ended, then says how it went, once', async () => {
    expect.hasAssertions();

    const ended = jest.fn();
    watch.onEnded(ended);
    answers(
      [{ conversion: { progress: 0.2, state: 'converting' }, id: 'a' }],
      [{ conversion: { output: '/m/a.aiff', state: 'done' }, id: 'a' }],
    );

    watch.watchBatch(['a']);
    await settle();

    expect(watch.currentBatch().ended).toBe(false);
    expect(ended).not.toHaveBeenCalled();

    jest.advanceTimersByTime(500);
    await settle();

    expect(watch.currentBatch().ended).toBe(true);
    expect(ended).toHaveBeenCalledTimes(1);
    expect(ended).toHaveBeenCalledWith(
      expect.objectContaining({ converted: 1, failed: 0, total: 1 }),
    );
  });

  it('takes files sent while a batch runs into it', async () => {
    expect.hasAssertions();

    answers(
      [{ conversion: { state: 'converting' }, id: 'a' }],
      [
        { conversion: { state: 'converting' }, id: 'a' },
        { conversion: { state: 'queued' }, id: 'b' },
      ],
    );

    watch.watchBatch(['a']);
    await settle();
    watch.watchBatch(['b']);
    await settle();

    expect(watch.currentBatch().ids).toStrictEqual(['a', 'b']);
    expect(watch.currentBatch().files).toHaveLength(2);
  });
});

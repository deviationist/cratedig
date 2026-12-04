import api from '../api';
import { getAnalysis } from './api';

jest.mock('../api', () => ({
  get: jest.fn(),
}));

describe('getAnalysis', () => {
  afterEach(() => api.get.mockReset());

  it("puts the file's tag on the document, which is all the findings sheet is given", async () => {
    expect.hasAssertions();

    api.get.mockResolvedValue({
      data: {
        analysis: { summary: 'Fine', tempo: { bpm: 127.98 } },
        fileTag: { bpm: 128, measured: true },
        state: 'ready',
      },
    });

    const answer = await getAnalysis('a');

    expect(answer.analysis.fileTag).toEqual({ bpm: 128, measured: true });
    expect(answer.analysis.summary).toBe('Fine');
    expect(answer.state).toBe('ready');
  });

  it('leaves an answer with no tag, or no document, as it came', async () => {
    expect.hasAssertions();

    const pending = { retryAfter: 3, state: 'pending' };
    api.get.mockResolvedValue({ data: pending });

    await expect(getAnalysis('a', { wait: false })).resolves.toBe(pending);
    expect(api.get).toHaveBeenCalledWith('/player/a/analysis', {
      params: { wait: false },
      signal: undefined,
    });

    const ready = { analysis: { summary: 'Fine' }, state: 'ready' };
    api.get.mockResolvedValue({ data: ready });

    await expect(getAnalysis('a')).resolves.toBe(ready);
  });
});

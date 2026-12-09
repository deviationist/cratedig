import api from './api';
import {
  cancel,
  describeRow,
  describeSend,
  destinations,
  extensionOf,
  isEnabled,
  isEnded,
  isSendable,
  list,
  nameProblem,
  offersOf,
  retry,
  send,
  sentBefore,
  stemOf,
  summarise,
} from './send';

jest.mock('./api', () => ({
  delete: jest.fn(),
  get: jest.fn(),
  post: jest.fn(),
}));

const finished = (name, extra = {}) => ({
  direction: 'Download',
  filename: `@@peer\\Album\\${name}`,
  id: name,
  localFilename: `/downloads/Album/${name}`,
  state: 'Completed, Succeeded',
  ...extra,
});

const folder = (extra = {}) => ({
  capabilities: { modes: ['copy', 'move'], names: true, replace: true },
  label: 'Ingress',
  name: 'ingress',
  ready: true,
  removeRow: false,
  ...extra,
});

describe('send', () => {
  beforeEach(() => {
    jest.resetAllMocks();
  });

  it('is offered only where the server has it on and somewhere to send to', () => {
    const on = (settings) => isEnabled({ transfers: { send: settings } });

    expect(on({ destinations: { ingress: {} }, enabled: true })).toBe(true);
    expect(on({ enabled: true, foldersLine: 'ingress: /ingress' })).toBe(true);
    expect(on({ destinations: {}, enabled: true, foldersLine: null })).toBe(
      false,
    );
    expect(on({ destinations: { ingress: {} }, enabled: false })).toBe(false);
    expect(isEnabled({})).toBe(false);
    expect(isEnabled(undefined)).toBe(false);
  });

  it('sends finished audio downloads whose file is there, and nothing else', () => {
    expect(isSendable(finished('01.flac'))).toBe(true);
    expect(isSendable(finished('cover.jpg'))).toBe(false);
    expect(isSendable(finished('01.flac', { state: 'InProgress' }))).toBe(
      false,
    );
    expect(isSendable(finished('01.flac', { localFileExists: false }))).toBe(
      false,
    );
  });

  it('splits a name into its stem and its extension', () => {
    expect(stemOf('01 Track.flac')).toBe('01 Track');
    expect(extensionOf('01 Track.FLAC')).toBe('.flac');
    expect(stemOf('Mr. Brown.mp3')).toBe('Mr. Brown');
    expect(extensionOf('no extension')).toBe('');
    expect(stemOf('.hidden')).toBe('.hidden');
  });

  it('checks a name as the server does', () => {
    expect(nameProblem('Artist - Title (Extended Mix)')).toBeNull();
    expect(nameProblem('')).toMatch(/empty/u);
    expect(nameProblem('   ')).toMatch(/empty/u);
    expect(nameProblem(' padded')).toMatch(/space/u);
    expect(nameProblem('.hidden')).toMatch(/dot/u);
    expect(nameProblem('ends.')).toMatch(/dot/u);
    expect(nameProblem('a/b')).toMatch(/holds/u);
    expect(nameProblem('a:b')).toMatch(/holds/u);
    expect(nameProblem('x'.repeat(231))).toMatch(/long/u);
  });

  it('offers only what the chosen destinations offer between them', () => {
    expect(offersOf([])).toEqual({
      defaultMode: 'copy',
      modes: [],
      names: false,
      removeRow: false,
      replace: false,
    });

    expect(offersOf([folder()])).toEqual({
      defaultMode: 'copy',
      modes: ['copy', 'move'],
      names: true,
      removeRow: false,
      replace: true,
    });

    // a destination that takes no name, only copies, and replaces nothing:
    // a library, say
    const library = folder({
      capabilities: { modes: ['copy'], names: false, replace: false },
      name: 'library',
      removeRow: true,
    });

    expect(offersOf([library])).toEqual({
      defaultMode: 'copy',
      modes: ['copy'],
      names: false,
      removeRow: true,
      replace: false,
    });

    expect(
      offersOf([
        folder({ capabilities: { modes: ['move', 'copy'], names: true } }),
      ]).defaultMode,
    ).toBe('move');
  });

  it('knows which rows went to a destination before', () => {
    const sent = finished('01.flac', {
      sends: [{ destination: 'ingress', state: 'sent' }],
    });
    const refused = finished('02.flac', {
      sends: [{ destination: 'ingress', state: 'refused' }],
    });
    const elsewhere = finished('03.flac', {
      sends: [{ destination: 'usb', state: 'sent' }],
    });

    expect([
      ...sentBefore(
        [sent, refused, elsewhere, finished('04.flac')],
        ['ingress'],
      ),
    ]).toEqual(['01.flac']);
  });

  it('draws a row by where its sends stand', () => {
    expect(describeRow([])).toMatchObject({
      color: 'grey',
      icon: 'paper plane',
    });
    expect(
      describeRow([
        { at: '2', destination: 'ingress', state: 'sent' },
        { at: '1', destination: 'usb', progress: 0.42, state: 'sending' },
      ]),
    ).toMatchObject({
      icon: 'spinner',
      loading: true,
      tip: 'Sending to usb (42%)',
    });
    expect(
      describeRow([
        { destination: 'ingress', message: 'not mounted', state: 'waiting' },
      ]),
    ).toMatchObject({
      icon: 'hourglass half',
      tip: 'Waiting to send to ingress: not mounted',
    });
    expect(
      describeRow([{ destination: 'ingress', name: 'A.flac', state: 'sent' }]),
    ).toMatchObject({ color: 'green', tip: 'Sent to ingress as A.flac' });
    expect(
      describeRow([{ already: true, destination: 'ingress', state: 'sent' }])
        .tip,
    ).toBe('Already in ingress');
    expect(
      describeRow([
        {
          destination: 'ingress',
          message: 'a different file',
          state: 'refused',
        },
      ]),
    ).toMatchObject({ color: 'orange', icon: 'ban' });
    expect(
      describeRow([{ destination: 'ingress', state: 'failed' }]).color,
    ).toBe('red');
  });

  it('says where a send stands in words', () => {
    expect(describeSend({ state: 'queued' })).toBe('Queued');
    expect(
      describeSend({ attempts: 1, message: 'failed: busy', state: 'queued' }),
    ).toBe('Will try again: failed: busy');
    expect(describeSend({ message: 'not mounted', state: 'waiting' })).toBe(
      'Waiting: not mounted',
    );
    expect(describeSend({ progress: 0.5, state: 'sending' })).toBe(
      'Sending (50%)',
    );
    expect(describeSend({ name: 'A.flac', state: 'sent' })).toBe(
      'Sent as A.flac',
    );
    expect(describeSend({ already: true, state: 'sent' })).toBe(
      'Already there',
    );
    expect(describeSend({ message: 'no', state: 'refused' })).toBe(
      'Not sent: no',
    );
    expect(describeSend({ message: 'disk', state: 'failed' })).toBe(
      'Failed: disk',
    );
  });

  it('counts how sends ended', () => {
    expect(isEnded('sent')).toBe(true);
    expect(isEnded('waiting')).toBe(false);
    expect(
      summarise([
        { state: 'sent' },
        { state: 'refused' },
        { state: 'failed' },
        { state: 'queued' },
      ]),
    ).toEqual({ ended: 3, problems: 2, sent: 1, total: 4 });
  });

  it('asks the server at its routes', async () => {
    expect.hasAssertions();

    api.get.mockResolvedValue({ data: [] });
    api.post.mockResolvedValue({ data: { queued: [], refused: [] } });
    api.delete.mockResolvedValue({});

    await destinations();
    expect(api.get).toHaveBeenLastCalledWith('/send/destinations');

    await list();
    expect(api.get).toHaveBeenLastCalledWith('/send');

    await send({
      destinations: ['ingress'],
      items: [{ id: 'a', name: 'A.flac' }],
      mode: 'move',
      removeRow: true,
    });
    expect(api.post).toHaveBeenLastCalledWith('/send', {
      again: false,
      destinations: ['ingress'],
      items: [{ id: 'a', name: 'A.flac' }],
      mode: 'move',
      removeRow: true,
      replace: false,
    });

    await retry(5, { name: 'B.flac' });
    expect(api.post).toHaveBeenLastCalledWith('/send/5/retry', {
      name: 'B.flac',
    });

    await cancel(5);
    expect(api.delete).toHaveBeenLastCalledWith('/send/5');
  });
});

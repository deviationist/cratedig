import api from '../../lib/api';
import { SendButton, SendDialog, SendRowButton } from './Send';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

/*
 * The Send dialog driven as a person drives it, with the API mocked: the
 * destinations, a name per file, copy or move, removing the rows, sending,
 * each send watched until it ends, and what is offered when a different file
 * has the name. Then the row's control and the selection's button.
 */

jest.mock('../../lib/api', () => ({
  delete: jest.fn(),
  get: jest.fn(),
  post: jest.fn(),
}));

const noop = () => {};

const finished = (name, extra = {}) => ({
  direction: 'Download',
  filename: `@@peer\\Album\\${name}`,
  id: name,
  localFilename: `/downloads/Album/${name}`,
  state: 'Completed, Succeeded',
  ...extra,
});

const folder = (extra = {}) => ({
  capabilities: {
    formats: null,
    maxBatch: 1,
    modes: ['copy', 'move'],
    names: true,
    replace: true,
  },
  connector: 'folder',
  convert: null,
  label: 'Ingress',
  name: 'ingress',
  onCompletion: false,
  ready: true,
  reason: null,
  removeRow: false,
  ...extra,
});

// a destination that names nothing, only copies and replaces nothing
const library = (extra = {}) =>
  folder({
    capabilities: {
      formats: ['.flac'],
      maxBatch: 10,
      modes: ['copy'],
      names: false,
      replace: false,
    },
    connector: 'library',
    label: 'A library',
    name: 'library',
    ...extra,
  });

// what the server suggests for a file whose tags say enough
const tagged = (id) => ({
  id,
  name: `Artist - Title (Dub Mix)${id.slice(id.lastIndexOf('.'))}`,
  reason: null,
  tags: { artist: 'Artist', mix: 'Dub Mix', title: 'Title' },
});

let container = null;

const settle = async () => {
  for (let round = 0; round < 5; round++) {
    // eslint-disable-next-line no-await-in-loop
    await act(async () => {
      await new Promise((resolve) => {
        setTimeout(resolve, 0);
      });
    });
  }
};

/**
 * Opens the dialog, the server mocked.
 * @param {object} params
 * @param {object[]|Function} [params.destinations] - The destinations, or what throws.
 * @param {object[]} [params.files] - The rows.
 * @param {Function} [params.answer] - Answers the request to send.
 * @param {Function} [params.statuses] - Answers the list of sends, from the queued ones.
 * @param {Function} [params.suggest] - Answers the request for names from tags, from the ids.
 * @returns {Promise} Done once the dialog has settled.
 */
const mount = async ({
  answer = (request) => ({
    queued: request.items
      .flatMap((item) =>
        request.destinations.map((destination) => ({
          destination,
          id: item.id,
        })),
      )
      .map((each, index) => ({ ...each, sendId: index + 1 })),
    refused: [],
  }),
  destinations = [folder()],
  files = [finished('01 Track.flac')],
  statuses = (sends) =>
    sends.map((each) => ({
      destination: each.destination,
      downloadId: each.id,
      id: each.sendId,
      name: 'landed.flac',
      state: 'sent',
    })),
  suggest = (ids) => ids.map(tagged),
} = {}) => {
  let made = [];

  api.get.mockImplementation(async (url) => {
    if (url === '/send/destinations') {
      if (typeof destinations === 'function') return destinations();
      return { data: destinations };
    }

    return { data: statuses(made) };
  });
  api.post.mockImplementation(async (url, request) => {
    if (url === '/send') {
      const data = await answer(request);
      made = data.queued;
      return { data };
    }

    if (url === '/send/suggest') {
      return { data: suggest(request.ids) };
    }

    return { data: { id: 1, state: 'queued' } };
  });

  await act(async () => {
    ReactDOM.render(
      <SendDialog
        files={files}
        onClose={noop}
      />,
      container,
    );
  });
  await settle();
};

const body = () => document.body;

const submitButton = () => body().querySelector('.send-submit');

const buttonWith = (words) =>
  [...body().querySelectorAll('button')].find(
    (each) => each.textContent === words,
  );

const press = async (button) => {
  await act(async () => {
    button.click();
  });
  await settle();
};

const checkboxWith = (words) =>
  [...body().querySelectorAll('.ui.checkbox')].find((each) =>
    each.textContent.includes(words),
  );

const tickBox = async (words) => {
  await act(async () => {
    checkboxWith(words).querySelector('input').click();
  });
  await settle();
};

// typed as a person types: React hears the input event, not a set value
const type = async (input, value) => {
  await act(async () => {
    const setter = Object.getOwnPropertyDescriptor(
      window.HTMLInputElement.prototype,
      'value',
    ).set;
    setter.call(input, value);
    input.dispatchEvent(new Event('input', { bubbles: true }));
  });
  await settle();
};

const nameField = (file) =>
  body().querySelector(`input[aria-label="Name for ${file}"]`);

const sentBody = () =>
  api.post.mock.calls.find(([url]) => url === '/send')?.[1];

const suggestButton = (file) =>
  body().querySelector(`button[aria-label="Suggest from tags for ${file}"]`);

// the downloads names were last asked for
const suggestedFor = () =>
  api.post.mock.calls.findLast(([url]) => url === '/send/suggest')?.[1].ids;

describe('SendDialog', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('sends to the one destination there is, under each file’s own name, and watches it arrive', async () => {
    expect.hasAssertions();

    await mount();

    // one destination: ticked from the start
    expect(checkboxWith('Ingress').querySelector('input').checked).toBe(true);
    expect(nameField('01 Track.flac').value).toBe('01 Track');
    expect(submitButton().disabled).toBe(false);

    await press(submitButton());

    expect(sentBody()).toEqual({
      again: false,
      destinations: ['ingress'],
      items: [{ id: '01 Track.flac', name: '01 Track.flac' }],
      mode: 'copy',
      removeRow: false,
      replace: false,
    });

    // answered at once; the state is read back from the server
    expect(api.get).toHaveBeenCalledWith('/send');
    expect(body().textContent).toContain('Sent as landed.flac');
    expect(body().textContent).toContain('this can be closed at any time');
    expect(buttonWith('Close')).toBeDefined();
  });

  it('sends a file under the name typed for it, its extension kept', async () => {
    expect.hasAssertions();

    await mount();
    await type(nameField('01 Track.flac'), 'Artist - Title (Extended Mix)');
    await press(submitButton());

    expect(sentBody().items).toEqual([
      { id: '01 Track.flac', name: 'Artist - Title (Extended Mix).flac' },
    ]);
  });

  it('will not send a name that cannot be a file name, and says why', async () => {
    expect.hasAssertions();

    await mount();
    await type(nameField('01 Track.flac'), 'AC/DC');

    expect(body().querySelector('.send-name-problem').textContent).toMatch(
      /holds one of/u,
    );
    expect(submitButton().disabled).toBe(true);

    await type(nameField('01 Track.flac'), 'AC-DC');

    expect(body().querySelector('.send-name-problem')).toBeNull();
    expect(submitButton().disabled).toBe(false);
  });

  it('moves rather than copies when asked, and removes the rows once sent', async () => {
    expect.hasAssertions();

    await mount();

    const move = [...body().querySelectorAll('.send-mode .ui.radio')].find(
      (each) => each.textContent.startsWith('Move'),
    );

    await act(async () => {
      move.querySelector('input').click();
    });
    await tickBox('Remove from the list once sent');
    await press(submitButton());

    expect(sentBody().mode).toBe('move');
    expect(sentBody().removeRow).toBe(true);
  });

  it('starts from the destination’s own defaults', async () => {
    expect.hasAssertions();

    await mount({
      destinations: [
        folder({
          capabilities: { modes: ['move', 'copy'], names: true, replace: true },
          removeRow: true,
        }),
      ],
    });

    expect(
      checkboxWith('Remove from the list').querySelector('input').checked,
    ).toBe(true);

    await press(submitButton());

    expect(sentBody().mode).toBe('move');
    expect(sentBody().removeRow).toBe(true);
  });

  it('shows only what the chosen destination offers', async () => {
    expect.hasAssertions();

    await mount({ destinations: [library()] });

    // no names, and no copy or move: the library does neither
    expect(nameField('01 Track.flac')).toBeNull();
    expect(body().querySelector('.send-mode')).toBeNull();

    await press(submitButton());

    expect(sentBody().items).toEqual([{ id: '01 Track.flac' }]);
    expect(sentBody().mode).toBeUndefined();
  });

  it('lets nothing be sent until a destination is ticked, of several', async () => {
    expect.hasAssertions();

    await mount({ destinations: [folder(), library()] });

    expect(submitButton().disabled).toBe(true);

    await tickBox('A library');
    expect(submitButton().disabled).toBe(false);

    await tickBox('Ingress');
    await press(submitButton());

    expect(sentBody().destinations).toEqual(['library', 'ingress']);
  });

  it('says when a destination is not ready, and that the files will wait', async () => {
    expect.hasAssertions();

    await mount({
      destinations: [
        folder({ ready: false, reason: 'the folder /ingress is not there' }),
      ],
    });

    expect(body().textContent).toContain(
      'Not ready: the folder /ingress is not there. Files wait until it is.',
    );
    expect(submitButton().disabled).toBe(false);
  });

  it('says so when no destination is configured', async () => {
    expect.hasAssertions();

    await mount({ destinations: [] });

    expect(body().textContent).toContain('No destinations are configured');
    expect(submitButton().disabled).toBe(true);
  });

  it('says so when the destinations cannot be read', async () => {
    expect.hasAssertions();

    await mount({
      destinations: () => {
        throw new Error('Network Error');
      },
    });

    expect(body().textContent).toContain('The destinations could not be read');
    expect(submitButton().disabled).toBe(true);
  });

  it('says so when the request to send fails, and keeps what was chosen', async () => {
    expect.hasAssertions();

    await mount({
      answer: () => {
        throw new Error('Request failed with status code 500');
      },
    });
    await press(submitButton());

    expect(body().textContent).toContain('Not sent');
    expect(nameField('01 Track.flac')).not.toBeNull();
    expect(submitButton()).not.toBeNull();
  });

  it('shows what the server refused, with why', async () => {
    expect.hasAssertions();

    await mount({
      answer: () => ({
        queued: [],
        refused: [
          {
            code: 'gone',
            destination: 'ingress',
            id: '01 Track.flac',
            reason: 'its file is gone',
          },
        ],
      }),
    });
    await press(submitButton());

    expect(body().textContent).toContain('Not sent: its file is gone');
  });

  it('offers another name, or replacing, when a different file has the name', async () => {
    expect.hasAssertions();

    await mount({
      statuses: (made) =>
        made.map((each) => ({
          code: 'exists',
          destination: each.destination,
          id: each.sendId,
          message: 'a different file named 01 Track.flac is in Ingress already',
          name: '01 Track.flac',
          state: 'refused',
        })),
    });
    await press(submitButton());

    expect(body().textContent).toContain('a different file named');

    await press(buttonWith('Replace'));

    expect(api.post).toHaveBeenCalledWith('/send/1/retry', { replace: true });

    await press(buttonWith('Rename'));

    const field = body().querySelector('input[aria-label="New name"]');
    expect(field.value).toBe('01 Track (2)');
    // a file's name, not a person's: no contact AutoFill here either
    expect(field.getAttribute('autocomplete')).toBe('off');
    expect(field.getAttribute('autocorrect')).toBe('off');
    expect(field.getAttribute('autocapitalize')).toBe('off');
    expect(field.getAttribute('spellcheck')).toBe('false');
    expect(field.getAttribute('name')).toBe('search');

    await type(field, '01 Track (other)');
    const sendRenamed = [
      ...body().querySelectorAll('.send-rename button'),
    ].find((each) => each.textContent === 'Send');
    await press(sendRenamed);

    expect(api.post).toHaveBeenCalledWith('/send/1/retry', {
      name: '01 Track (other).flac',
    });
  });

  it('marks what was sent before, and sends it again only when asked', async () => {
    expect.hasAssertions();

    await mount({
      files: [
        finished('01 Track.flac', {
          sends: [{ destination: 'ingress', state: 'sent' }],
        }),
      ],
    });

    expect(body().textContent).toContain('sent before');

    await tickBox('Send again');
    await press(submitButton());

    expect(sentBody().again).toBe(true);
  });

  it('leaves out what cannot be sent, and says how many', async () => {
    expect.hasAssertions();

    await mount({
      files: [finished('01 Track.flac'), finished('cover.jpg')],
    });

    expect(body().textContent).toContain('1 of the 2 cannot be sent');
    await press(submitButton());

    expect(sentBody().items.map((item) => item.id)).toEqual(['01 Track.flac']);
  });

  it('suggests a file’s name from its tags, says which tags, and leaves it editable', async () => {
    expect.hasAssertions();

    await mount();

    await press(suggestButton('01 Track.flac'));

    expect(suggestedFor()).toEqual(['01 Track.flac']);
    expect(nameField('01 Track.flac').value).toBe('Artist - Title (Dub Mix)');
    expect(body().querySelector('.send-name-hint').textContent).toBe(
      'From its tags: artist “Artist”, title “Title”, mix “Dub Mix”',
    );
    // one file: its own control is the whole of it
    expect(buttonWith('Suggest all from tags')).toBeUndefined();

    await type(nameField('01 Track.flac'), 'Artist - Title (Edited)');
    await press(submitButton());

    expect(sentBody().items).toEqual([
      { id: '01 Track.flac', name: 'Artist - Title (Edited).flac' },
    ]);
  });

  it('offers the way back to the original name once the name has changed', async () => {
    expect.hasAssertions();

    const revertButton = () =>
      body().querySelector(
        'button[aria-label="Revert to the original name of 01 Track.flac"]',
      );

    await mount();

    // the file's own name: nothing to go back to
    expect(revertButton()).toBeNull();
    expect(body().querySelector('.send-original').textContent).toBe('');

    await press(suggestButton('01 Track.flac'));

    expect(nameField('01 Track.flac').value).toBe('Artist - Title (Dub Mix)');
    expect(body().querySelector('.send-original').textContent).toBe(
      'Original: 01 Track.flac',
    );

    await press(revertButton());

    expect(nameField('01 Track.flac').value).toBe('01 Track');
    expect(revertButton()).toBeNull();
    // the tags' note went with the name it described
    expect(body().querySelector('.send-name-hint')).toBeNull();

    await type(nameField('01 Track.flac'), 'Typed');

    expect(revertButton()).not.toBeNull();
  });

  it('suggests names for every file at once, and a file with no usable tags keeps its name and says why', async () => {
    expect.hasAssertions();

    await mount({
      files: [finished('01 Track.flac'), finished('02 Track.aiff')],
      suggest: () => [
        tagged('01 Track.flac'),
        {
          id: '02 Track.aiff',
          name: null,
          reason: 'it has no title tag',
          tags: { artist: 'Artist', mix: null, title: null },
        },
      ],
    });

    await press(buttonWith('Suggest all from tags'));

    expect(suggestedFor()).toEqual(['01 Track.flac', '02 Track.aiff']);
    expect(nameField('01 Track.flac').value).toBe('Artist - Title (Dub Mix)');
    expect(nameField('02 Track.aiff').value).toBe('02 Track');
    expect(body().querySelector('.send-name-none').textContent).toBe(
      'No name from its tags: it has no title tag. The name stays as it is.',
    );

    await press(submitButton());

    expect(sentBody().items).toEqual([
      { id: '01 Track.flac', name: 'Artist - Title (Dub Mix).flac' },
      { id: '02 Track.aiff', name: '02 Track.aiff' },
    ]);
  });

  it('says so when names cannot be suggested, and keeps the names', async () => {
    expect.hasAssertions();

    await mount({
      suggest: () => {
        throw new Error('The tags could not be read');
      },
    });

    await press(suggestButton('01 Track.flac'));

    expect(body().textContent).toContain('Names could not be suggested');
    expect(nameField('01 Track.flac').value).toBe('01 Track');
  });

  it('says in words what the suggest button does, and keeps the file in its name for a screen reader', async () => {
    expect.hasAssertions();

    await mount();

    const button = suggestButton('01 Track.flac');

    expect(button.textContent).toBe('From tags');
    expect(button.querySelector('.tag.icon')).not.toBeNull();
  });

  it('keeps contact AutoFill, corrections and capitals off the name field', async () => {
    expect.hasAssertions();

    await mount();

    const field = nameField('01 Track.flac');

    expect(field.getAttribute('autocomplete')).toBe('off');
    expect(field.getAttribute('autocorrect')).toBe('off');
    expect(field.getAttribute('autocapitalize')).toBe('off');
    expect(field.getAttribute('spellcheck')).toBe('false');
    // Safari leaves a field named "search" alone; the label still says what it is
    expect(field.getAttribute('name')).toBe('search');
    expect(field.getAttribute('aria-label')).toBe('Name for 01 Track.flac');
  });

  it('offers no suggestions where the destination takes no names', async () => {
    expect.hasAssertions();

    await mount({
      destinations: [library()],
      files: [finished('01 Track.flac'), finished('02 Track.flac')],
    });

    expect(suggestButton('01 Track.flac')).toBeNull();
    expect(buttonWith('Suggest all from tags')).toBeUndefined();
    expect(body().querySelector('.send-suggest')).toBeNull();
  });
});

describe('Send controls', () => {
  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('opens the dialog for a selection’s sendable rows only', async () => {
    expect.hasAssertions();

    const onSendRequested = jest.fn();
    const audio = finished('01.flac');

    await act(async () => {
      ReactDOM.render(
        <SendButton
          onSendRequested={onSendRequested}
          rows={[audio, finished('cover.jpg')]}
        />,
        container,
      );
    });

    expect(container.textContent).toBe('Send');

    await act(async () => {
      container.querySelector('button').click();
    });

    expect(onSendRequested).toHaveBeenCalledWith([audio]);
  });

  it('is not offered for a selection with nothing to send', async () => {
    expect.hasAssertions();

    await act(async () => {
      ReactDOM.render(
        <SendButton
          onSendRequested={noop}
          rows={[finished('cover.jpg')]}
        />,
        container,
      );
    });

    expect(container.innerHTML).toBe('');
  });

  it('draws a row’s control by where its sends stand, and opens the dialog for it', async () => {
    expect.hasAssertions();

    const onSendRequested = jest.fn();
    const row = finished('01.flac', {
      sends: [{ destination: 'ingress', state: 'sent' }],
    });

    await act(async () => {
      ReactDOM.render(
        <SendRowButton
          file={row}
          onSendRequested={onSendRequested}
        />,
        container,
      );
    });

    const icon = container.querySelector('.send-row');
    expect(icon.className).toContain('green');
    expect(icon.className).toContain('paper');

    await act(async () => {
      icon.click();
    });

    expect(onSendRequested).toHaveBeenCalledWith([row]);
  });

  it('shows a row whose file is gone where it was sent, without offering to send it', async () => {
    expect.hasAssertions();

    const onSendRequested = jest.fn();

    await act(async () => {
      ReactDOM.render(
        <SendRowButton
          file={finished('01.flac', {
            localFileExists: false,
            sends: [{ destination: 'ingress', mode: 'move', state: 'sent' }],
          })}
          onSendRequested={onSendRequested}
        />,
        container,
      );
    });

    const icon = container.querySelector('.send-row');
    expect(icon).not.toBeNull();

    await act(async () => {
      icon.click();
    });

    expect(onSendRequested).not.toHaveBeenCalled();
  });
});

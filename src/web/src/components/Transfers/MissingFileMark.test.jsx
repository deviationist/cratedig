import MissingFileMark from './MissingFileMark';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

const finished = {
  direction: 'Download',
  id: 'a',
  localFilename: '/downloads/a.flac',
  state: 'Completed, Succeeded',
};

describe('MissingFileMark', () => {
  let container;

  const mount = (file) =>
    act(async () => {
      ReactDOM.render(<MissingFileMark file={file} />, container);
    });

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('marks a finished download whose file the server says has gone', async () => {
    expect.hasAssertions();

    await mount({ ...finished, localFileExists: false });

    expect(container.textContent).toBe('file missing');
  });

  it('draws nothing where the file is there, or nothing is known', async () => {
    expect.hasAssertions();

    await mount({ ...finished, localFileExists: true });
    expect(container.textContent).toBe('');

    await mount({ ...finished });
    expect(container.textContent).toBe('');
  });
});

import TransferDetails from './TransferDetails';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// the shared barrel pulls in the code editor, which jest cannot parse and
// these rows do not use
jest.mock('../Shared', () => ({ Timestamp: () => null }));

const file = { id: 'a', username: 'alice', state: 'Completed, Succeeded' };

describe('TransferDetails tempo', () => {
  let container;

  const mount = (props) =>
    act(async () => {
      ReactDOM.render(
        <TransferDetails file={{ ...file, ...props }} />,
        container,
      );
    });

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('says the tempo as the findings sheet does', async () => {
    expect.hasAssertions();

    await mount({ bpm: 128 });

    expect(container.textContent).toContain('Tempo');
    expect(container.textContent).toContain('128.00 BPM');
  });

  it('gives the start and the range of a tempo that changes', async () => {
    expect.hasAssertions();

    await mount({ bpm: 126.5, bpmHigh: 140, bpmLow: 126.5 });

    expect(container.textContent).toContain(
      '126.50 BPM at the start, changing between 126.50 and 140.00 BPM',
    );
  });

  it('shows the file tag where there is one, and the measurement where it disagrees', async () => {
    expect.hasAssertions();

    await mount({ bpm: 98.4, bpmFrom: 'tag', bpmTag: 124 });

    expect(container.textContent).toContain(
      "124 BPM, from the file's tag. Measured: 98.40 BPM, which does not match it",
    );
  });

  it('adds no row for a download without one', async () => {
    expect.hasAssertions();

    await mount({});

    expect(container.textContent).not.toContain('Tempo');
    expect(container.textContent).not.toContain('BPM');
  });
});

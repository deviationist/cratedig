import {
  PlayList,
  resetPlayLists,
  shownList,
  useListChanges,
  usePlayList,
} from './PlayList';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// what a row's play button hands the player: its list, read as it is now
describe('PlayList', () => {
  let container;
  let seen;

  const Row = () => {
    seen = usePlayList();
    return null;
  };

  let beside;

  const mountBeside = (rows) =>
    act(() => {
      ReactDOM.render(
        <PlayList rows={rows}>
          <Row />
        </PlayList>,
        beside,
      );
    });

  const mount = (rows) =>
    act(() => {
      ReactDOM.render(
        <PlayList rows={rows}>
          <Row />
        </PlayList>,
        container,
      );
    });

  beforeEach(() => {
    resetPlayLists();
    seen = undefined;
    container = document.createElement('div');
    beside = document.createElement('div');
    document.body.append(container, beside);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    ReactDOM.unmountComponentAtNode(beside);
    container.remove();
    beside.remove();
  });

  it('gives a row its list, which reads the rows as they are now', () => {
    expect.hasAssertions();

    mount([{ id: 'a' }]);
    const list = seen;

    expect(list()).toStrictEqual([{ id: 'a' }]);

    // sorted again since: the same list, in its new order
    mount([{ id: 'b' }, { id: 'a' }]);

    expect(seen).toBe(list);
    expect(list()).toStrictEqual([{ id: 'b' }, { id: 'a' }]);
  });

  it('is the list shown, and stays so once it has gone', () => {
    expect.hasAssertions();
    expect(shownList()).toBeNull();

    mount([{ id: 'a' }]);

    expect(shownList()).toBe(seen);

    act(() => {
      ReactDOM.unmountComponentAtNode(container);
    });

    expect(shownList()()).toStrictEqual([{ id: 'a' }]);
  });

  it('redraws what watches the lists when their rows change', () => {
    expect.hasAssertions();

    let changes = 0;
    const Watcher = () => {
      changes = useListChanges();
      return null;
    };

    act(() => {
      ReactDOM.render(<Watcher />, container);
    });
    mountBeside([{ id: 'a' }]);
    const before = changes;
    mountBeside([{ id: 'b' }, { id: 'a' }]);

    expect(changes).toBeGreaterThan(before);
  });

  it('is null for a row in no list', () => {
    expect.hasAssertions();

    act(() => {
      ReactDOM.render(<Row />, container);
    });

    expect(seen).toBeNull();
  });
});

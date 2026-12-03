import SearchListRow from './SearchListRow';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

const finished = {
  endedAt: '2026-12-03T10:00:00Z',
  fileCount: 3_556,
  id: 'a',
  lockedFileCount: 148,
  responseCount: 179,
  searchText: 'chris stussy',
  state: 'Completed, TimedOut',
};

describe('SearchListRow', () => {
  let container;

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  const render = (props) =>
    act(() => {
      ReactDOM.render(
        <MemoryRouter initialEntries={['/searches']}>
          <table>
            <tbody>
              <SearchListRow
                onRemove={jest.fn()}
                onStop={jest.fn()}
                search={finished}
                {...props}
              />
            </tbody>
          </table>
        </MemoryRouter>,
        container,
      );
    });

  const againIcon = () => container.querySelector('.search-list-again');

  it('offers Search Again on a finished search, left of its delete icon', () => {
    render({ onSearchAgain: jest.fn() });

    const icons = [
      ...container.querySelectorAll('.search-list-action-cell .icon'),
    ];
    expect(
      icons.map((icon) => icon.classList.contains('search-list-again')),
    ).toEqual([true, false]);
    expect(icons[1].classList.contains('trash')).toBe(true);
  });

  it('runs the search again when it is clicked', async () => {
    expect.assertions(1);
    const onSearchAgain = jest.fn();
    render({ onSearchAgain });

    await act(async () => {
      againIcon().click();
    });

    expect(onSearchAgain).toHaveBeenCalledWith(finished);
  });

  it('offers none while the search is still running', () => {
    render({
      onSearchAgain: jest.fn(),
      search: { ...finished, endedAt: undefined, state: 'InProgress' },
    });

    expect(againIcon()).toBeNull();
  });

  it('offers none where the page gives it no way to search again', () => {
    render();

    expect(againIcon()).toBeNull();
  });
});

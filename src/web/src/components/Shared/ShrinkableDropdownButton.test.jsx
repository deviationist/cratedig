import ShrinkableDropdownButton from './ShrinkableDropdownButton';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

// the dropdown half is the caret alone: the option it would show beside it,
// highlighted or chosen, widened the button
describe('ShrinkableDropdownButton', () => {
  let container;
  let chosen;

  const options = [
    { key: 'all', text: 'All', value: 'All' },
    { key: 'queued', text: 'Queued', value: 'Queued' },
  ];

  const dropdown = () => container.querySelector('.ui.dropdown');

  // what the dropdown shows outside its menu
  const shown = () =>
    [...dropdown().children]
      .filter((child) => !child.classList.contains('menu'))
      .map((child) => child.textContent)
      .join('');

  beforeEach(() => {
    chosen = undefined;
    container = document.createElement('div');
    document.body.append(container);

    act(() => {
      ReactDOM.render(
        <ShrinkableDropdownButton
          icon="x"
          mediaQuery="(max-width: 1px)"
          onChange={(_, data) => {
            chosen = data.value;
          }}
          options={options}
        >
          Cancel All
        </ShrinkableDropdownButton>,
        container,
      );
    });
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
  });

  it('shows no option while the menu is open', () => {
    expect.hasAssertions();

    act(() => {
      dropdown().click();
    });

    expect(dropdown().classList.contains('active')).toBe(true);
    expect(shown()).toBe('');
  });

  it('shows no option once one is chosen, and says which', () => {
    expect.hasAssertions();

    act(() => {
      dropdown().click();
    });
    act(() => {
      [...dropdown().querySelectorAll('.item')]
        .find((item) => item.textContent === 'Queued')
        .click();
    });

    expect(chosen).toBe('Queued');
    expect(shown()).toBe('');
  });
});

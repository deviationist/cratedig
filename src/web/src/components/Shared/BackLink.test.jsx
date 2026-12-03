import BackLink from './BackLink';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter } from 'react-router-dom';

describe('BackLink', () => {
  let container;

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    delete window.webkit;
  });

  const render = (props) =>
    act(() => {
      ReactDOM.render(
        <MemoryRouter initialEntries={['/searches/1']}>
          <BackLink
            label="Searches"
            to="/searches"
            {...props}
          />
        </MemoryRouter>,
        container,
      );
    });

  it('is not drawn in a browser, which has its own back button', () => {
    render();

    expect(container.querySelector('a')).toBeNull();
  });

  it('links to the page the sub-page belongs to, named in its label and tooltip, in the Mac app', () => {
    window.webkit = {
      messageHandlers: { cratedig: { postMessage: jest.fn() } },
    };
    render();

    const link = container.querySelector('a');
    expect(link.getAttribute('href')).toBe('/searches');
    expect(link.getAttribute('aria-label')).toBe('Back to Searches');
    expect(link.getAttribute('title')).toBe('Back to Searches');
  });

  it('is a chevron alone, with no line of text', () => {
    window.webkit = {
      messageHandlers: { cratedig: { postMessage: jest.fn() } },
    };
    render();

    expect(container.querySelector('a').textContent).toBe('');
    expect(container.querySelector('a .chevron.left.icon')).not.toBeNull();
  });
});

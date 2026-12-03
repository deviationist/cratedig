import MacAppBridge from './MacAppBridge';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';
import { MemoryRouter, Route } from 'react-router-dom';

describe('MacAppBridge', () => {
  let container;
  let location;

  beforeEach(() => {
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    delete window.webkit;
    delete window.cratedigGo;
  });

  const render = () =>
    act(() => {
      ReactDOM.render(
        <MemoryRouter initialEntries={['/searches']}>
          <MacAppBridge options={{}} />
          <Route
            path="*"
            render={(props) => {
              location = props.location;
              return null;
            }}
          />
        </MemoryRouter>,
        container,
      );
    });

  it('does nothing in a browser', () => {
    render();

    expect(window.cratedigGo).toBeUndefined();
  });

  it('tells the app the sections and opens the one it asks for', () => {
    const postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    render();

    expect(postMessage).toHaveBeenCalledWith(
      expect.objectContaining({ action: 'sections' }),
    );

    act(() => window.cratedigGo('/downloads'));

    expect(location.pathname).toBe('/downloads');
  });

  it("tells the app how tall the menu is, as the window's title bar", () => {
    const postMessage = jest.fn();
    window.webkit = { messageHandlers: { cratedig: { postMessage } } };
    const menu = document.createElement('div');
    menu.className = 'ui sidebar navigation';
    document.body.append(menu);
    render();

    expect(postMessage).toHaveBeenCalledWith(
      expect.objectContaining({ action: 'window', op: 'header' }),
    );

    menu.remove();
  });
});

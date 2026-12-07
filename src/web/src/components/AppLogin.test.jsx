import AppLogin from './AppLogin';
import React from 'react';
import ReactDOM from 'react-dom';
import { act } from 'react-dom/test-utils';

describe('AppLogin', () => {
  let container;

  beforeEach(() => {
    jest.useFakeTimers();
    container = document.createElement('div');
    document.body.append(container);
  });

  afterEach(() => {
    ReactDOM.unmountComponentAtNode(container);
    container.remove();
    jest.useRealTimers();
  });

  const render = (logIn, onLoggedIn) =>
    act(async () => {
      ReactDOM.render(
        <AppLogin
          logIn={logIn}
          onLoggedIn={onLoggedIn}
        />,
        container,
      );
    });

  it('says it is connecting, with no form', async () => {
    expect.hasAssertions();

    await render(() => new Promise(() => {}), jest.fn());

    expect(container.textContent).toBe('Connecting…');
    expect(container.querySelector('input, button, form')).toBeNull();
  });

  it('asks the app for a login and says when it has one', async () => {
    expect.hasAssertions();

    const logIn = jest.fn().mockResolvedValue('token');
    const onLoggedIn = jest.fn();

    await render(logIn, onLoggedIn);

    expect(logIn).toHaveBeenCalledTimes(1);
    expect(onLoggedIn).toHaveBeenCalledTimes(1);
  });

  it('asks again after half a minute while the app gives none', async () => {
    expect.hasAssertions();

    const logIn = jest
      .fn()
      .mockResolvedValueOnce(null)
      .mockResolvedValueOnce('token');
    const onLoggedIn = jest.fn();

    await render(logIn, onLoggedIn);

    expect(onLoggedIn).not.toHaveBeenCalled();

    await act(async () => {
      jest.advanceTimersByTime(30_000);
    });

    expect(logIn).toHaveBeenCalledTimes(2);
    expect(onLoggedIn).toHaveBeenCalledTimes(1);
  });

  it('asks no more once it is gone', async () => {
    expect.hasAssertions();

    const logIn = jest.fn().mockResolvedValue(null);

    await render(logIn, jest.fn());
    ReactDOM.unmountComponentAtNode(container);
    jest.advanceTimersByTime(60_000);

    expect(logIn).toHaveBeenCalledTimes(1);
  });
});

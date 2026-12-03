import { offersLogOut, offersWideToggle } from '../lib/layout';
import * as session from '../lib/session';
import React from 'react';
import { Header, Icon, Menu, Modal } from 'semantic-ui-react';

/*
 * Menu items the server's options can take away (see lib/layout): each
 * decides for itself whether it is shown, so the menu that holds them does
 * not have to.
 */

export const WideMenuItem = ({ onToggle, options, wide }) => {
  if (!offersWideToggle(options)) {
    return null;
  }

  return (
    <Menu.Item
      className="wide-toggle"
      onClick={onToggle}
      title={
        wide
          ? 'Hold the page to 1200px'
          : 'Let the page use the width of the window'
      }
    >
      <Icon name={wide ? 'compress' : 'expand'} />
      {wide ? 'Narrow' : 'Wide'}
    </Menu.Item>
  );
};

export const LogOutMenuItem = ({ onLogOut, options }) => {
  if (!session.isLoggedIn() || !offersLogOut(options)) {
    return null;
  }

  return (
    <Modal
      actions={[
        'Cancel',
        {
          content: 'Log Out',
          key: 'done',
          negative: true,
          onClick: onLogOut,
        },
      ]}
      centered
      content="Are you sure you want to log out?"
      header={
        <Header
          content="Confirm Log Out"
          icon="sign-out"
        />
      }
      size="mini"
      trigger={
        <Menu.Item>
          <Icon name="sign-out" />
          Log Out
        </Menu.Item>
      }
    />
  );
};

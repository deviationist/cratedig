import {
  displayItems,
  groupRows,
  presetOf,
  readGrouping,
  storeGrouping,
} from '../../lib/grouping';
import MeasuredRow from './MeasuredRow';
import React, { useMemo, useState } from 'react';
import { Button, Checkbox, Icon, Popup, Table } from 'semantic-ui-react';

/**
 * A table's grouping: the stored choice, the groups, which are open, and the
 * rows as they are drawn.
 *
 * Memoised on the sorted rows and the choice, so a re-render that changes
 * neither -- a download mark arriving, a row ticked -- does not group again.
 * Off, `items` is one plain row per row and nothing else changes.
 * @param {object} params
 * @param {string} params.storageKey - Where the choice is remembered.
 * @param {object[]} params.properties - Every property the table has.
 * @param {object[]} params.presets - Its presets; the first is the default.
 * @param {object[]} params.rows - The rows, sorted and filtered.
 * @param {Function} [params.rank] - Chooses a group's best member.
 * @returns {object} `{grouping, setGrouping, groups, items, drawnRows, expanded, toggleExpanded}`.
 */
export const useGrouping = ({
  presets,
  properties,
  rank,
  rows,
  storageKey,
}) => {
  const [grouping, setGrouping] = useState(() =>
    readGrouping(storageKey, properties, presets[0]?.by ?? []),
  );
  const [expanded, setExpanded] = useState(() => new Set());

  const choose = (next) => {
    setGrouping(next);
    storeGrouping(storageKey, next);
  };

  const groups = useMemo(
    () =>
      grouping.on
        ? groupRows({ by: grouping.by, properties, rank, rows })
        : undefined,
    [grouping, properties, rank, rows],
  );

  const items = useMemo(
    () =>
      groups
        ? displayItems({ expanded, groups })
        : rows.map((row) => ({
            key: row.key,
            kind: 'row',
            member: false,
            row,
          })),
    [expanded, groups, rows],
  );

  // the rows a shift-click measures across: the ones on screen, in order
  const drawnRows = useMemo(
    () => items.filter((item) => item.kind === 'row').map((item) => item.row),
    [items],
  );

  const toggleExpanded = (key) =>
    setExpanded((old) => {
      const next = new Set(old);

      if (next.has(key)) {
        next.delete(key);
      } else {
        next.add(key);
      }

      return next;
    });

  return {
    drawnRows,
    expanded,
    grouping,
    groups,
    items,
    setGrouping: choose,
    toggleExpanded,
  };
};

/**
 * What makes two files alike: a preset, or the properties one by one.
 *
 * Picking either turns grouping on, since nobody chooses what to group by in
 * order to look at an ungrouped list. The last property cannot be unticked:
 * a key made of nothing is not a grouping, and the switch beside this is the
 * way to turn it off.
 * @param {object} params
 * @param {{on: boolean, by: string[]}} params.grouping - The choice now.
 * @param {Function} params.onChange - Given the new choice.
 * @param {object[]} params.presets - `{key, label, tip, by}`.
 * @param {object[]} params.properties - Every property the table has.
 * @returns {object} The picker.
 */
export const GroupPicker = ({ grouping, onChange, presets, properties }) => {
  const preset = presetOf(presets, grouping.by);

  const toggle = (key, on) =>
    onChange({
      by: on
        ? properties
            .map((property) => property.key)
            .filter((each) => each === key || grouping.by.includes(each))
        : grouping.by.filter((each) => each !== key),
      on: true,
    });

  return (
    <div className="flatlist-columns-menu flatlist-group-menu">
      <Button.Group
        basic
        fluid
        size="mini"
      >
        {presets.map((each) => (
          <Button
            active={preset?.key === each.key}
            content={each.label}
            key={each.key}
            onClick={() => onChange({ by: [...each.by], on: true })}
            title={each.tip}
            type="button"
          />
        ))}
      </Button.Group>
      <div className="flatlist-columns-divider" />
      {properties.map((property) => (
        <div
          className="flatlist-columns-row"
          key={property.key}
        >
          <Checkbox
            checked={grouping.by.includes(property.key)}
            disabled={
              grouping.by.length === 1 && grouping.by.includes(property.key)
            }
            label={property.label}
            onChange={(_event, data) => toggle(property.key, data.checked)}
          />
        </div>
      ))}
      <div className="flatlist-group-note">
        A file that leaves a property out joins the one group that matches it on
        the rest, and stays apart where more than one would.
      </div>
    </div>
  );
};

/**
 * The Group switch, and beside it the choice of what makes files alike.
 *
 * In the table's own bar rather than among the page's options, so it exists
 * exactly where there is a table to group and nowhere else.
 * @param {object} params
 * @param {{on: boolean, by: string[]}} params.grouping - The choice now.
 * @param {Function} params.onChange - Given the new choice.
 * @param {object[]} params.presets - The table's presets.
 * @param {object[]} params.properties - Every property the table has.
 * @returns {object} The control.
 */
export const GroupControl = ({ grouping, onChange, presets, properties }) => (
  /*
   * Two plain basic buttons joined edge to edge, not a `Button.Group basic`:
   * in a basic group the children are not `.ui.basic.button`, so they miss the
   * rules that draw Columns -- near-black on the dark bar, and in light a grey
   * block beside a loose arrow with no outline. Drawn the way Columns is, they
   * look like it in both themes (App.css, `.flatlist-group`).
   */
  <span className="flatlist-group">
    <Button
      active={grouping.on}
      aria-pressed={grouping.on}
      basic
      className="flatlist-group-toggle"
      compact
      onClick={() => onChange({ ...grouping, on: !grouping.on })}
      size="tiny"
      title="Group files that look alike"
      type="button"
    >
      <Icon name="clone outline" />
      {/* its own element, so the on colour reaches it past the dark theme's
          text rule for basic buttons, whose selector no class can outweigh */}
      <span className="flatlist-group-label">Group</span>
    </Button>
    {/* a Popup rather than a Dropdown, for the reason the column picker gives */}
    <Popup
      content={
        <GroupPicker
          grouping={grouping}
          onChange={onChange}
          presets={presets}
          properties={properties}
        />
      }
      on="click"
      position="bottom right"
      trigger={
        <Button
          aria-label="What makes files alike"
          basic
          className="flatlist-group-options"
          compact
          icon="dropdown"
          size="tiny"
          title="What makes files alike"
          type="button"
        />
      }
    />
  </span>
);

/**
 * The class a drawn row carries: none outside a group, `flatlist-member` in an
 * open one, and `flatlist-member-last` as well on the row that closes it.
 * @param {object} item - A drawn item, from `useGrouping`.
 * @returns {string|undefined} The class, if any.
 */
export const memberClass = (item) => {
  if (!item.member) return undefined;
  return item.last ? 'flatlist-member flatlist-member-last' : 'flatlist-member';
};

const onKey = (handler) => (event) => {
  if (event.key === 'Enter' || event.key === ' ') {
    event.preventDefault();
    handler();
  }
};

/**
 * A group's header row: what its files share, how many there are, and the
 * box that selects it. Clicking anywhere on it but the box opens or closes it.
 *
 * One line and ROW_H tall like every other row, so the virtualiser's estimate
 * stays right for it too.
 * @param {object} params
 * @param {object} params.check - `{checked, indeterminate}`, from `groupCheckState`.
 * @param {string} params.checkTip - What ticking the box does.
 * @param {number} params.columns - How many data columns the table draws.
 * @param {string[]} params.described - What the files share, one phrase each.
 * @param {boolean} params.disabled - Whether the box is disabled.
 * @param {boolean} params.expanded - Whether the members are drawn.
 * @param {object} params.group - The group.
 * @param {number} params.index - Its position among the drawn rows.
 * @param {Function} params.measureRef - The virtualiser's `measureElement`.
 * @param {Function} params.onCheck - Given whether the box is now ticked.
 * @param {Function} params.onToggle - Opens or closes the group.
 * @param {string} [params.summary] - What else the page has to say about it.
 * @param {string} params.title - The name to show for the group.
 * @returns {object} The row.
 */
export const GroupRow = ({
  check,
  checkTip,
  columns,
  described,
  disabled,
  expanded,
  group,
  index,
  measureRef,
  onCheck,
  onToggle,
  summary,
  title,
}) => {
  const count = `${group.members.length} files from ${group.peers} peer${group.peers === 1 ? '' : 's'}`;

  return (
    <Table.Row
      as={MeasuredRow}
      className="flatlist-group-row"
      data-index={index}
      measureRef={measureRef}
    >
      <Table.Cell className="flatlist-selector">
        <span title={checkTip}>
          <Checkbox
            checked={check.checked}
            disabled={disabled}
            fitted
            indeterminate={check.indeterminate}
            onChange={(_event, data) => onCheck(data.checked)}
          />
        </span>
      </Table.Cell>
      <Table.Cell
        className="flatlist-group-cell"
        colSpan={columns + 1}
      >
        <div
          aria-expanded={expanded}
          className="flatlist-cell flatlist-group-head"
          onClick={onToggle}
          onKeyDown={onKey(onToggle)}
          role="button"
          tabIndex={0}
          title={`${title} — ${count}`}
        >
          <Icon name={expanded ? 'caret down' : 'caret right'} />
          <span className="flatlist-name">{title}</span>
          <span className="flatlist-group-count">{count}</span>
          {described.length > 0 && (
            <span className="flatlist-group-shared">
              {described.join(' · ')}
            </span>
          )}
          {summary && <span className="flatlist-group-summary">{summary}</span>}
        </div>
      </Table.Cell>
    </Table.Row>
  );
};

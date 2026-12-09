/*
 * Grouping the rows of a table into files that look alike.
 *
 * The same release sits on dozens of peers, so a search for it is mostly the
 * same file many times over; the Downloads list collects the same file twice
 * often enough to be worth seeing. Both questions are "which of these are the
 * same thing", and the answer is a key made of what each row reports about
 * itself -- its extension, its size, its bitrate and so on. Which of those
 * make up the key is the operator's choice; this file is the machinery, and
 * each table says which properties it has.
 *
 * Built in one pass over rows that are already sorted, so the order inside a
 * group is the table's sort, and a group sits where its first member would:
 * the group's best value for that sort. Nothing is sorted twice.
 *
 * What a missing property does, which is the part that needs a rule:
 *
 * - A file that reports none of the chosen properties is not grouped at all.
 *   Knowing nothing about two files is not evidence that they are alike.
 * - Otherwise "not reported" is a value of its own. Two files group only when
 *   they report the same properties and agree on all of them -- so a missing
 *   bitrate never merges a 320 with a 128.
 * - Then a file with gaps joins a group that reports more, if exactly one such
 *   group agrees with it on everything it does report. A peer whose client
 *   leaves out the bitrate is still offering the same 9 412 117 bytes as the
 *   others. Where two groups would fit it, it stays apart: picking one would
 *   be a guess.
 *
 * Length is compared with a tolerance rather than exactly: clients round the
 * duration differently, and the same rip can read 3:09 on one peer and 3:10
 * on the next. Lengths are taken shortest first, and a group spans at most
 * LENGTH_TOLERANCE seconds from its shortest member -- so two lengths 1 s
 * apart share a group unless a third length is already holding the group
 * below them at its limit. Bounded by the shortest member rather than chained
 * neighbour to neighbour, because chaining turns a list with a track at every
 * second from 2:30 to 6:40 into one group.
 */

/**
 * How far apart, in seconds, two lengths may be and still be one group.
 */
export const LENGTH_TOLERANCE = 2;

const SEPARATOR = '\u0001';
const UNKNOWN = '\u0000';

/**
 * A property's value for a row, or undefined where the row does not report it.
 *
 * Empty strings, NaN and nulls are all "not reported": a search result is data
 * from a stranger's client, and each of those has been seen standing in for
 * nothing.
 * @param {object} property - The property's spec.
 * @param {object} row - The row.
 * @returns {*} The value, or undefined.
 */
export const valueOf = (property, row) => {
  const value = property.of(row);

  if (
    value === undefined ||
    value === null ||
    value === '' ||
    (typeof value === 'number' && !Number.isFinite(value))
  ) {
    return undefined;
  }

  return value;
};

/**
 * A number that is only a value when it is above zero.
 *
 * For the audio attributes: a bitrate, depth, rate or length of 0 is a client
 * saying it does not know, not a file that has none.
 * @param {*} value - The candidate.
 * @returns {number|undefined} The number, or undefined.
 */
export const positive = (value) =>
  typeof value === 'number' && Number.isFinite(value) && value > 0
    ? value
    : undefined;

const byPosition = (a, b) => a - b;

/**
 * Splits one bucket's members by length, as LENGTH_TOLERANCE allows.
 * @param {object} params
 * @param {number[]} params.members - Positions in the sorted rows.
 * @param {(number|undefined)[]} params.lengths - Each row's length, by position.
 * @param {number} params.tolerance - The tolerance, in seconds.
 * @returns {{members: number[], length: object|undefined}[]} The clusters.
 */
const splitByLength = ({ members, lengths, tolerance }) => {
  const known = members
    .filter((at) => lengths[at] !== undefined)
    .sort((a, b) => lengths[a] - lengths[b] || a - b);
  const unknown = members.filter((at) => lengths[at] === undefined);
  const clusters = [];

  for (const at of known) {
    const last = clusters.at(-1);

    if (last && lengths[at] - last.min <= tolerance) {
      last.members.push(at);
      last.max = lengths[at];
    } else {
      clusters.push({ max: lengths[at], members: [at], min: lengths[at] });
    }
  }

  // the gap rule again: a member with no length joins the only cluster there
  // is, and stays apart where there are several to choose from
  if (unknown.length > 0) {
    if (clusters.length === 1) {
      clusters[0].members.push(...unknown);
    } else {
      clusters.push({ max: undefined, members: unknown, min: undefined });
    }
  }

  return clusters.map((cluster) => ({
    length:
      cluster.min === undefined
        ? undefined
        : { max: cluster.max, min: cluster.min },
    members: cluster.members.sort(byPosition),
  }));
};

/**
 * Folds buckets with gaps into the one bucket that reports more and agrees,
 * where there is exactly one. See the rule at the top of the file.
 * @param {object[]} buckets - Every bucket, mutated: `into` is set on those merged away.
 */
const foldGaps = (buckets) => {
  const gappy = buckets
    .filter((bucket) => bucket.unknown > 0 && bucket.known.length > 0)
    // most specific first, so a bucket that is itself folded is out of the way
    // before a vaguer one looks for somewhere to go
    .sort((a, b) => a.unknown - b.unknown);

  if (gappy.length === 0) {
    return;
  }

  // one index per pattern of reported properties, built only for the patterns
  // a gappy bucket actually has -- a handful, whatever the row count
  const indexes = new Map();

  const indexFor = (known) => {
    const mask = known.join(',');

    if (!indexes.has(mask)) {
      const index = new Map();

      for (const candidate of buckets) {
        const reportsMore =
          candidate.known.length > known.length &&
          known.every((slot) => candidate.values[slot] !== undefined);

        if (reportsMore) {
          const projection = known
            .map((slot) => candidate.values[slot])
            .join(SEPARATOR);

          index.set(projection, [...(index.get(projection) ?? []), candidate]);
        }
      }

      indexes.set(mask, index);
    }

    return indexes.get(mask);
  };

  for (const bucket of gappy) {
    const projection = bucket.known
      .map((slot) => bucket.values[slot])
      .join(SEPARATOR);
    const live = (indexFor(bucket.known).get(projection) ?? []).filter(
      (candidate) => candidate.into === undefined && candidate !== bucket,
    );

    if (live.length === 1) {
      const [target] = live;

      target.members = [...target.members, ...bucket.members].sort(byPosition);
      bucket.into = target;
    }
  }
};

/**
 * What every member of a group says about one property, where they agree.
 * @param {object} property - The property's spec.
 * @param {object[]} members - The group's rows.
 * @returns {*} The shared value, or undefined where none is reported.
 */
const sharedValueOf = (property, members) => {
  for (const member of members) {
    const value = valueOf(property, member);

    if (value !== undefined) {
      return value;
    }
  }

  return undefined;
};

/**
 * The rows, grouped into files that look alike.
 * @param {object} params
 * @param {object[]} params.rows - The rows, already sorted and filtered; each has a unique `key`.
 * @param {string[]} params.by - The keys of the properties that make up a group's key.
 * @param {object[]} params.properties - Every property the table has: `{key, label, of, format, kind}`; `kind: 'length'` is compared with the tolerance.
 * @param {Function} [params.rank] - A comparator choosing a group's best member; the first in the table's order where absent.
 * @param {number} [params.tolerance] - The length tolerance, in seconds.
 * @returns {object[]} The groups, in the table's order: `{key, members, best, values, length, peers}`.
 */
export const groupRows = ({
  rows = [],
  by = [],
  properties = [],
  rank,
  tolerance = LENGTH_TOLERANCE,
}) => {
  const chosen = properties.filter((property) => by.includes(property.key));
  const discrete = chosen.filter((property) => property.kind !== 'length');
  const lengthProperty = chosen.find((property) => property.kind === 'length');
  const lengths = lengthProperty
    ? rows.map((row) => valueOf(lengthProperty, row))
    : [];
  const singles = [];
  const buckets = new Map();

  if (chosen.length > 0) {
    for (const [at, row] of rows.entries()) {
      const values = discrete.map((property) => valueOf(property, row));
      const known = [];

      for (const [slot, value] of values.entries()) {
        if (value !== undefined) {
          known.push(slot);
        }
      }

      if (
        known.length === 0 &&
        (!lengthProperty || lengths[at] === undefined)
      ) {
        singles.push(at);
      } else {
        const key = values
          .map((value) => (value === undefined ? UNKNOWN : String(value)))
          .join(SEPARATOR);
        const bucket = buckets.get(key);

        if (bucket) {
          bucket.members.push(at);
        } else {
          buckets.set(key, {
            key,
            known,
            members: [at],
            unknown: values.length - known.length,
            values: values.map((value) =>
              value === undefined ? undefined : String(value),
            ),
          });
        }
      }
    }
  } else {
    singles.push(...rows.keys());
  }

  const all = [...buckets.values()];

  foldGaps(all);

  const groups = [];

  for (const bucket of all) {
    if (bucket.into === undefined) {
      const clusters = lengthProperty
        ? splitByLength({ lengths, members: bucket.members, tolerance })
        : [{ length: undefined, members: bucket.members }];

      for (const cluster of clusters) {
        groups.push({
          key: lengthProperty
            ? `${bucket.key}${SEPARATOR}${cluster.length?.min ?? UNKNOWN}`
            : bucket.key,
          length: cluster.length,
          positions: cluster.members,
        });
      }
    }
  }

  for (const at of singles) {
    groups.push({ key: `row${SEPARATOR}${rows[at].key}`, positions: [at] });
  }

  return groups
    .sort((a, b) => a.positions[0] - b.positions[0])
    .map(({ key, length, positions }) => {
      const members = positions.map((at) => rows[at]);
      const values = {};

      for (const property of discrete) {
        values[property.key] = sharedValueOf(property, members);
      }

      return {
        best: rank ? [...members].sort(rank)[0] : members[0],
        key,
        length,
        members,
        peers: new Set(members.map((member) => member.username)).size,
        values,
      };
    });
};

/**
 * What a group's header says it has in common, one phrase per property.
 *
 * Only what is reported: a property every member leaves out is not drawn as a
 * blank, and one the operator did not group by is not drawn at all.
 * @param {object} params
 * @param {object} params.group - A group from `groupRows`.
 * @param {string[]} params.by - The properties it was grouped by.
 * @param {object[]} params.properties - Every property the table has.
 * @returns {string[]} The phrases, in the properties' order.
 */
export const describeGroup = ({ group, by = [], properties = [] }) =>
  properties
    .filter((property) => by.includes(property.key))
    .map((property) => {
      if (property.kind === 'length') {
        if (!group.length) {
          return undefined;
        }

        const { max, min } = group.length;

        return min === max
          ? property.format(min)
          : `${property.format(min)}–${property.format(max)}`;
      }

      const value = group.values[property.key];

      return value === undefined ? undefined : property.format(value);
    })
    .filter(Boolean);

/**
 * The rows as the table draws them: a header per group, and its members while
 * it is open. A group of one is drawn as the plain row it is -- a header over a
 * single file says nothing the row does not.
 * @param {object} params
 * @param {object[]} params.groups - From `groupRows`.
 * @param {Set<string>} params.expanded - The keys of the open groups.
 * @returns {object[]} `{kind: 'group', key, group}` and `{kind: 'row', key, row, member}`.
 */
export const displayItems = ({ groups = [], expanded = new Set() }) => {
  const items = [];

  for (const group of groups) {
    if (group.members.length === 1) {
      const [row] = group.members;

      items.push({ key: row.key, kind: 'row', member: false, row });
    } else {
      items.push({
        group,
        key: `group${SEPARATOR}${group.key}`,
        kind: 'group',
      });

      if (expanded.has(group.key)) {
        for (const [index, row] of group.members.entries()) {
          items.push({
            group,
            key: row.key,
            kind: 'row',
            // the last member closes the group's block (App.css)
            last: index === group.members.length - 1,
            member: true,
            row,
          });
        }
      }
    }
  }

  return items;
};

/**
 * What a group's checkbox should show, for each way a page selects a group.
 *
 * `members`: the whole group is the selection, so the box is a select-all over
 * it -- ticked when every member is, a dash when some are.
 *
 * `best`: one member stands for the group, so the box is ticked as soon as any
 * member is. A group of the same file from twenty peers is dealt with once one
 * copy is chosen, whichever one it was.
 * @param {object} params
 * @param {object} params.group - The group.
 * @param {Set<string>} params.selected - The selected row keys.
 * @param {string} params.mode - 'members' or 'best'.
 * @returns {{checked: boolean, indeterminate: boolean, count: number}} The box.
 */
export const groupCheckState = ({ group, selected = new Set(), mode }) => {
  const count = group.members.filter((member) =>
    selected.has(member.key),
  ).length;

  if (mode === 'best') {
    return { checked: count > 0, count, indeterminate: false };
  }

  return {
    checked: count > 0 && count === group.members.length,
    count,
    indeterminate: count > 0 && count < group.members.length,
  };
};

/**
 * The selection after a group's checkbox is clicked.
 * @param {object} params
 * @param {object} params.group - The group.
 * @param {Set<string>} params.selected - The selection now.
 * @param {boolean} params.checked - What the box has become.
 * @param {string} params.mode - 'members' or 'best'; see `groupCheckState`.
 * @returns {Set<string>} The new selection.
 */
export const toggleGroup = ({ group, selected = new Set(), checked, mode }) => {
  const next = new Set(selected);

  // unticking always clears the whole group, in either mode: a box that is
  // ticked because some member is should untick to nothing, not to "the
  // members other than the best one"
  for (const member of group.members) {
    next.delete(member.key);
  }

  if (checked) {
    if (mode === 'best') {
      next.add(group.best.key);
    } else {
      for (const member of group.members) {
        next.add(member.key);
      }
    }
  }

  return next;
};

/**
 * Reads a stored grouping choice, and copes with anything else.
 *
 * Off, with the table's first preset, where nothing is stored or what is
 * stored cannot be read. Unknown properties are dropped, as an unknown column
 * is: the value outlives the version that wrote it.
 * @param {object} params
 * @param {string|null} params.stored - The saved JSON, or null.
 * @param {object[]} params.properties - Every property the table has.
 * @param {string[]} params.fallback - The properties to group by when none are stored.
 * @returns {{on: boolean, by: string[]}} The choice.
 */
export const parseGrouping = ({ stored, properties = [], fallback = [] }) => {
  const known = new Set(properties.map((property) => property.key));
  const defaults = { by: fallback.filter((key) => known.has(key)), on: false };

  if (typeof stored !== 'string') {
    return defaults;
  }

  try {
    const parsed = JSON.parse(stored);
    const by = Array.isArray(parsed?.by)
      ? [...new Set(parsed.by.filter((key) => known.has(key)))]
      : defaults.by;

    return {
      by: by.length > 0 ? by : defaults.by,
      on: parsed?.on === true,
    };
  } catch {
    return defaults;
  }
};

/**
 * Reads the grouping choice stored under a key.
 * @param {string} storageKey - The localStorage key.
 * @param {object[]} properties - Every property the table has.
 * @param {string[]} fallback - The default properties.
 * @returns {{on: boolean, by: string[]}} The choice.
 */
export const readGrouping = (storageKey, properties, fallback) => {
  try {
    return parseGrouping({
      fallback,
      properties,
      stored: window.localStorage.getItem(storageKey),
    });
  } catch {
    return parseGrouping({ fallback, properties, stored: null });
  }
};

/**
 * Saves the grouping choice under a key.
 * @param {string} storageKey - The localStorage key.
 * @param {{on: boolean, by: string[]}} grouping - The choice.
 */
export const storeGrouping = (storageKey, grouping) => {
  try {
    window.localStorage.setItem(storageKey, JSON.stringify(grouping));
  } catch {
    // a preference that cannot be saved is still a preference for this tab
  }
};

/**
 * Which preset a set of properties is, if it is one.
 * @param {object[]} presets - `{key, by}`.
 * @param {string[]} by - The properties chosen.
 * @returns {object|undefined} The preset.
 */
export const presetOf = (presets = [], by = []) =>
  presets.find(
    (preset) =>
      preset.by.length === by.length &&
      preset.by.every((key) => by.includes(key)),
  );

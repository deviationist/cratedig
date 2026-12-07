import './Conversion.css';
import * as conversion from '../../lib/conversion';
import * as choices from '../../lib/conversionChoices';
import { currentNameOf, wasReplaced } from '../../lib/conversionHistory';
import { chooseFolder } from '../../lib/desktopApp';
import { errorMessage } from '../../lib/errors';
import { toast } from '../../lib/toast';
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import {
  Button,
  Checkbox,
  Dropdown,
  Icon,
  Label,
  Loader,
  Modal,
  Popup,
  Segment,
} from 'semantic-ui-react';

const NO_CHANGES = Object.freeze({});

/**
 * Some audio in one line: its format, a lossless or lossy label beside it, and
 * its depth or bitrate and rate. Parts marked as changed stand out, so a copy
 * shows at a glance what converting does to it.
 * @param {object} params
 * @param {string} [params.bytes] - The file's size in words, shown last:
 * "31.42 MB", or "about 9.8 MB" for a copy not made yet.
 * @param {object} [params.changes] - Which parts differ from the source's, as
 * `conversion.changesOf` gives them.
 * @param {object} [params.summary] - The server's summary of the audio.
 * @param {'lossless'|'lossy'} [params.quality] - The label, where the caller
 * has worked it out; the summary's own otherwise.
 * @returns {object} The line, or nothing for no audio.
 */
export const AudioLine = ({
  bytes,
  changes = NO_CHANGES,
  quality,
  summary,
}) => {
  const parts = conversion.audioParts(summary, quality);

  if (!parts) return null;

  const marked = (part) => (changes[part] ? ' conversion-changed' : '');

  return (
    <span className="conversion-audio">
      <span className={`conversion-format${marked('format')}`}>
        {parts.format}
      </span>
      <Label
        basic
        className={`conversion-quality conversion-${parts.quality}`}
        color={parts.quality === 'lossless' ? 'green' : 'orange'}
        size="mini"
      >
        {parts.quality}
      </Label>
      {parts.detail && (
        <span className="conversion-detail">
          {parts.size && (
            <span className={`conversion-size${marked('size')}`}>
              {parts.size}
            </span>
          )}
          {parts.size && parts.rate && ', '}
          {parts.rate && (
            <span className={`conversion-rate${marked('rate')}`}>
              {parts.rate}
            </span>
          )}
        </span>
      )}
      {bytes && <span className="conversion-bytes">{bytes}</span>}
    </span>
  );
};

/**
 * A source and the copy made of it, each with its label. The copy's label is
 * lossless only where the source's was.
 * @param {object} params
 * @param {object} [params.copy] - The copy's summary, if there is one.
 * @param {object} [params.source] - The source's summary.
 * @returns {object} The pair, each with its size: the copy's real one once
 * it is made, an estimate until then.
 */
export const SourceAndCopy = ({ copy, source }) => (
  <span className="conversion-pair">
    <AudioLine
      bytes={conversion.sourceSizeWords(source)}
      summary={source}
    />
    {copy && (
      <>
        <Icon
          aria-hidden="true"
          className="conversion-arrow"
          name="long arrow alternate right"
        />
        <AudioLine
          bytes={conversion.copySizeOf({ copy, source })?.words}
          changes={conversion.changesOf({ copy, source })}
          quality={conversion.copyQualityOf({ copy, source })}
          summary={copy}
        />
      </>
    )}
  </span>
);

/**
 * The row's Convert control, and where its conversion stands: waiting,
 * converting, done, left, refused or failed, with the source and the copy,
 * each lossless or lossy, in its tooltip. A press opens the dialog, which
 * shows what would happen before anything does.
 * @param {object} params
 * @param {object} params.file - The row.
 * @param {Function} params.onConvertRequested - Opens the dialog for some rows.
 * @returns {object} The control, or nothing for a row that cannot be converted.
 */
export const ConvertRowButton = ({ file, onConvertRequested }) => {
  if (!conversion.isConvertible(file) && !file.conversion) {
    return null;
  }

  const status = file.conversion;
  const control = conversion.describeStatus({ status });
  const busy = conversion.isBusy(status);

  return (
    <Popup
      content={
        <div className="conversion-tip">
          <div>{control.tip}</div>
          {status?.source && (
            <SourceAndCopy
              copy={status.copy}
              source={status.source}
            />
          )}
        </div>
      }
      // a tooltip, on hover only: Semantic's default opens it on click too, so
      // pressing Convert left it open above the dialog the press opened
      on="hover"
      position="left center"
      trigger={
        <Icon
          aria-label="Convert"
          className="conversion-row"
          color={control.color}
          disabled={busy}
          link={!busy}
          loading={control.loading}
          name={control.icon}
          onClick={() => {
            if (!busy && conversion.isConvertible(file)) {
              onConvertRequested([file]);
            }
          }}
        />
      }
    />
  );
};

/**
 * Convert, for a selection: offered as soon as something in it can be
 * converted; the dialog says what becomes of each.
 * @param {object} params
 * @param {string} [params.content] - The label.
 * @param {Function} params.onConvertRequested - Opens the dialog for some rows.
 * @param {object[]} params.rows - The selected rows.
 * @returns {object} The button, or nothing.
 */
export const ConvertButton = ({
  content = 'Convert',
  onConvertRequested,
  rows,
}) => {
  const convertible = rows.filter((row) => conversion.isConvertible(row));

  if (convertible.length === 0) return null;

  return (
    <Button
      color="violet"
      content={content}
      icon="exchange"
      onClick={() => onConvertRequested(convertible)}
    />
  );
};

// under a file a conversion already replaced: the copy is made from this file,
// and the original download is no longer there to make a better one from
const CONVERTED_BEFORE = 'Converted before; the original download is gone';

// a file's size, on its own line of a before or after box
const SideSize = ({ words }) =>
  words ? (
    <div className="conversion-bytes conversion-side-bytes">{words}</div>
  ) : null;

// what a file that is not converted shows where its copy would be
const OUTCOME_ICONS = {
  leave: { name: 'minus circle' },
  refuse: { color: 'orange', name: 'ban' },
  unavailable: { color: 'red', name: 'warning circle' },
};

/**
 * One download in the dialog: its name, then what it is before and what it
 * becomes after, side by side, and why. Each side ends with its size, on a
 * line of its own so the two are read against each other: the source's own,
 * and an estimate of the copy's ("about 9.8 MB"). A file not converted shows, in the
 * copy's place, that it is left or refused, with the reason beneath. A screen
 * reader is given the pair as one sentence, before then after.
 * @param {object} params
 * @param {object} params.answer - The server's preview.
 * @param {string} params.name - The file's name.
 * @param {boolean} [params.replaced] - Whether a conversion already replaced
 *   the file downloaded: a new copy can be no better than this file, so the
 *   before box says so.
 * @param {boolean} [params.skipped] - Whether its group is skipped: it says
 *   Skipped, with no reason under it.
 * @returns {object} The row.
 */
export const PreviewRow = ({
  answer,
  name,
  replaced = false,
  skipped = false,
}) => {
  const verdict = conversion.verdictOf(answer);
  const copy = verdict.kind === 'convert' ? answer.copy : null;
  const outcome = OUTCOME_ICONS[verdict.kind];

  return (
    <li className={`conversion-preview conversion-${verdict.kind}`}>
      <div className="conversion-sr">
        {conversion.spokenPreview(answer)}
        {copy && answer.copyName ? `, as ${answer.copyName}` : ''}
        {replaced ? `. ${CONVERTED_BEFORE}` : ''}
      </div>
      <div
        aria-hidden="true"
        className="conversion-before-after"
      >
        <div className="conversion-side conversion-before">
          <div
            className="conversion-name"
            title={name}
          >
            {name}
          </div>
          {answer.source ? (
            <AudioLine summary={answer.source} />
          ) : (
            <span className="conversion-outcome">Not readable</span>
          )}
          <SideSize words={conversion.sourceSizeWords(answer.source)} />
          {replaced && (
            <span className="conversion-converted-before">
              {CONVERTED_BEFORE}
            </span>
          )}
        </div>
        <Icon
          className="conversion-arrow"
          name="long arrow alternate right"
        />
        <div className="conversion-side conversion-after">
          {copy && (
            <div
              className="conversion-name"
              title={answer.copyName ?? undefined}
            >
              {answer.copyName ?? 'New file'}
            </div>
          )}
          {copy ? (
            <AudioLine
              changes={conversion.changesOf(answer)}
              quality={conversion.copyQualityOf(answer)}
              summary={copy}
            />
          ) : (
            <span className="conversion-outcome">
              {outcome && (
                <Icon
                  color={outcome.color}
                  name={outcome.name}
                />
              )}
              {skipped ? 'Skipped' : verdict.title ?? 'Converted'}
            </span>
          )}
          {copy && <SideSize words={conversion.copySizeOf(answer)?.words} />}
        </div>
      </div>
      {verdict.reason && !skipped && (
        // the sentence above already says why a file is not converted
        <div
          aria-hidden={verdict.kind === 'convert' ? undefined : 'true'}
          className="conversion-reason"
        >
          {verdict.reason}
        </div>
      )}
    </li>
  );
};

const SAME = 'same';

const formatName = (format) =>
  format === 'alac' ? 'ALAC' : String(format).toUpperCase();

const kilohertzText = (rate) =>
  `${Number((rate / 1_000).toFixed(3)).toString()} kHz`;

const FORMAT_OPTIONS = choices.FORMATS.map((format) => ({
  description: choices.isLosslessFormat(format) ? 'lossless' : 'lossy',
  key: format,
  text: formatName(format),
  value: format,
}));

const depthOptions = (format) => [
  { key: SAME, text: 'Same as the source', value: SAME },
  ...choices.depthsFor(format).map((depth) => ({
    key: depth,
    text: `${depth}-bit`,
    value: depth,
  })),
];

const BITRATE_OPTIONS = choices.BITRATES.map((kbps) => ({
  key: kbps,
  text: `${kbps} kbps`,
  value: kbps,
}));

const rateOptions = (format) => [
  { key: SAME, text: 'Same as the source', value: SAME },
  ...choices.ratesFor(format).map((rate) => ({
    key: rate,
    text: kilohertzText(rate),
    value: rate,
  })),
];

const valueOf = (value) => (value === SAME ? null : value);

// what a select shows for a choice above what its files have: the highest
// offered, or the source's own, which is what the copy gets either way
const shownValue = (options, value) => {
  if (value === null || value === undefined) return SAME;
  if (options.some((option) => option.value === value)) return value;
  const offered = options
    .map((option) => option.value)
    .filter((offeredValue) => typeof offeredValue === 'number');

  return offered.length > 0 &&
    offered.every((offeredValue) => offeredValue < value)
    ? options.some((option) => option.value === SAME)
      ? SAME
      : Math.max(...offered)
    : value;
};

// the least height an open menu is given, and the gap it keeps from the
// window's edge, where it is measured as it opens
const MENU_LEAST = 120;
const MENU_MARGIN = 12;
// between a select and its open menu
const MENU_GAP = 4;

// a floating menu's place, as the custom properties Conversion.css reads
const placed = (room) =>
  room
    ? {
        '--conversion-menu-bottom':
          room.bottom === null ? 'auto' : `${room.bottom}px`,
        '--conversion-menu-left': `${room.left}px`,
        '--conversion-menu-room': `${room.height}px`,
        '--conversion-menu-top': room.top === null ? 'auto' : `${room.top}px`,
        '--conversion-menu-width': `${room.width}px`,
      }
    : null;

/**
 * Whether the browser places the dialog's open menus itself, by CSS anchor
 * positioning (see Conversion.css). The stylesheet asks the same question in
 * its `@supports`, so a menu is placed by one or the other, never both.
 * @returns {boolean} Whether it does.
 */
export const anchorsMenus = () =>
  typeof window.CSS?.supports === 'function' &&
  window.CSS.supports('anchor-name: --a');

// each field's menu is anchored to its own select, by a name of its own
let anchorCount = 0;

/**
 * A labelled selection in the dialog. Its open menu draws over the dialog's
 * edges rather than inside it, as a native select's does: it opens toward the
 * side of the window with more room and may grow to all of that room, so a
 * long list shows as much as fits. Where the browser has CSS anchor
 * positioning, it places the menu and moves it to the other side as the
 * dialog scrolls or the window changes; elsewhere the room is measured once,
 * as the menu opens.
 * @param {object} params
 * @param {string} params.label - What it chooses, shown above it and named to a screen reader.
 * @returns {object} The field.
 */
const Field = ({ label, ...props }) => {
  const box = useRef(null);
  const anchor = useRef(null);
  const [room, setRoom] = useState(null);
  const anchored = anchorsMenus();

  if (anchored && !anchor.current) {
    anchorCount += 1;
    anchor.current = `--conversion-menu-${anchorCount}`;
  }

  // where the browser cannot anchor a menu, it is placed here instead: fixed
  // against the window at its select, on the side with more room, and placed
  // again on every scroll and resize while it is open, so it turns to face up
  // once the select nears the bottom (or down once it nears the top)
  const measure = () => {
    const select = box.current?.querySelector('.ui.dropdown');
    const edges = select?.getBoundingClientRect();

    if (!edges) return;

    const below = window.innerHeight - edges.bottom - MENU_MARGIN;
    const above = edges.top - MENU_MARGIN;
    const upward = above > below;

    setRoom({
      bottom: upward ? window.innerHeight - edges.top + MENU_GAP : null,
      height: Math.max(MENU_LEAST, (upward ? above : below) - MENU_GAP),
      left: edges.left,
      top: upward ? null : edges.bottom + MENU_GAP,
      upward,
      width: edges.width,
    });
  };

  // listened for for as long as the field is there, and acted on only while
  // its menu shows: Semantic's own open and close calls do not follow the menu
  // closely enough to listen by (in the app, a close came while it showed)
  useEffect(() => {
    if (anchored) return undefined;

    let frame = 0;
    const again = () => {
      if (!box.current?.querySelector('.ui.dropdown.active')) return;
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(measure);
    };

    // any scroll on the way up, the dialog's content or the page, moves it
    window.addEventListener('scroll', again, true);
    window.addEventListener('resize', again);

    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('scroll', again, true);
      window.removeEventListener('resize', again);
    };
    // measure reads only refs and the window
  }, [anchored]); // eslint-disable-line react-hooks/exhaustive-deps

  // anchored: the select's name, and how many entries its menu has, so the
  // menu asks for no more room than they take (see Conversion.css)
  const style = anchored
    ? {
        '--conversion-anchor': anchor.current,
        '--conversion-menu-entries': String(props.options?.length ?? 0),
      }
    : placed(room);

  return (
    <div
      className={
        anchored
          ? 'conversion-field conversion-field-anchored'
          : 'conversion-field conversion-field-floating'
      }
      ref={box}
      style={style}
    >
      <span
        aria-hidden="true"
        className="conversion-field-label"
      >
        {label}
      </span>
      <Dropdown
        aria-label={label}
        fluid
        onOpen={anchored ? undefined : measure}
        selection
        upward={anchored ? false : Boolean(room?.upward)}
        {...props}
      />
    </div>
  );
};

// a brand's heading in the Device menu. Semantic takes it as a disabled item,
// so the arrow keys pass over it and a click on it does nothing; to a screen
// reader it is hidden, as it is no option, and each item's name says its brand
const MenuHeading = ({ children, ...props }) => (
  <div
    {...props}
    aria-checked={undefined}
    aria-disabled={undefined}
    aria-hidden="true"
    aria-selected={undefined}
    role="presentation"
  >
    {children}
  </div>
);

// the Device menu: a heading per brand, and under it that brand's devices by
// model; the closed select shows the chosen one's full label
const deviceOptions = (profiles) =>
  choices.groupProfiles(profiles).flatMap(({ brand, profiles: devices }) => [
    {
      as: MenuHeading,
      className: 'conversion-menu-heading',
      disabled: true,
      key: `brand:${brand}`,
      text: brand,
      value: `brand:${brand}`,
    },
    ...devices.map((profile) => ({
      'aria-label': `${brand}, ${profile.model}`,
      className: 'conversion-menu-device',
      content: profile.model,
      key: profile.name,
      text: profile.label,
      value: profile.name,
    })),
  ]);

// the ways a group can go: by its rule where it has one, an exact format, a
// device, and skipped where the dialog has more than one group (with one,
// skipping it leaves nothing to convert, which is Cancel)
const modesOf = ({ hasRule, skipLabel }) =>
  [
    hasRule && { content: 'Your rule', mode: 'rule' },
    { content: 'Exact format', mode: 'format' },
    { content: 'Compatible with', mode: 'device' },
    skipLabel && { content: skipLabel, mode: 'skip' },
  ].filter(Boolean);

/**
 * How one group of files is to be converted: an exact format with its rate
 * and depth or bitrate, compatible with a device, or not at all.
 * @param {object} params
 * @param {object} [params.ceilings] - The highest rate, depth and bitrate the
 *   group's files have (`sourceCeilings`), where known.
 * @param {object} params.choice - The choice, as `lib/conversionChoices` shapes it.
 * @param {boolean} [params.disabled] - Whether the group is skipped: its
 *   settings shown as they are, greyed out.
 * @param {boolean} [params.hasRule] - Whether a rule covers the group's type.
 * @param {string} [params.skipLabel] - The words of the Skip button, where
 *   skipping is offered.
 * @param {boolean} [params.lossySource] - Whether the group's files are lossy.
 * @param {Function} params.onChoice - Takes the changed choice.
 * @param {Function} params.onMode - Takes the way of choosing switched to.
 * @param {object[]} [params.profiles] - The device profiles, once known.
 * @returns {object} The form.
 */
export const ChoiceForm = ({
  ceilings = {},
  choice,
  disabled: skipped = false,
  hasRule = false,
  lossySource = false,
  onChoice,
  onMode,
  profiles,
  skipLabel,
}) => {
  const device = choice.mode === 'device';
  const leave = choice.mode === 'leave';
  const lossless = choices.isLosslessFormat(choice.format);
  // nothing above what the group's files have: a copy is never raised
  const same = ceilings.same ?? {};
  const rates = choices.mergeSame(
    choices.upTo(rateOptions(choice.format), ceilings.sampleRate),
    same.sampleRate,
  );
  const depths = choices.mergeSame(
    choices.upTo(depthOptions(choice.format), ceilings.bitDepth),
    same.bitDepth,
  );
  const bitrates = choices.upTo(BITRATE_OPTIONS, ceilings.bitrate);
  // a lossy file never becomes lossless: only the lossy formats are offered
  const formats = lossySource
    ? FORMAT_OPTIONS.filter((option) => !choices.isLosslessFormat(option.value))
    : FORMAT_OPTIONS;
  const change = (part) => onChoice(choices.changeFormat(choice, part));
  const current = skipped
    ? 'skip'
    : choice.byRule
      ? 'rule'
      : device
        ? 'device'
        : leave
          ? null
          : 'format';

  return (
    <div
      aria-disabled={skipped || undefined}
      className={`conversion-choice${skipped ? ' conversion-skipped' : ''}`}
    >
      <span
        aria-hidden="true"
        className="conversion-field-label"
      >
        Convert to
      </span>
      <Button.Group
        aria-label="Convert to"
        className="conversion-modes"
        role="group"
        size="tiny"
      >
        {modesOf({ hasRule, skipLabel }).map(({ content, mode }) => {
          const pressed = current === mode;
          const disabled = mode === 'device' && (profiles?.length ?? 0) === 0;

          // Semantic's own Button sets aria-pressed only as a toggle, which
          // paints it green; the same classes on a plain button say which way
          // is in use without that
          return (
            <button
              aria-pressed={pressed}
              className={[
                'ui',
                pressed && 'active primary',
                disabled && 'disabled',
                'button',
              ]
                .filter(Boolean)
                .join(' ')}
              disabled={disabled}
              key={mode}
              onClick={() => onMode(mode)}
              type="button"
            >
              {content}
            </button>
          );
        })}
      </Button.Group>
      {leave ? null : device ? (
        <div className="conversion-fields conversion-fields-device">
          <Field
            label="Device"
            onChange={(_event, { value }) =>
              onChoice({ mode: 'device', profile: value })
            }
            options={deviceOptions(profiles)}
            value={choice.profile}
          />
        </div>
      ) : (
        <div className="conversion-fields">
          <Field
            label="Format"
            onChange={(_event, { value }) => change({ format: value })}
            options={formats}
            placeholder="Choose"
            value={lossySource && lossless ? null : choice.format}
          />
          <Field
            label="Sample rate"
            onChange={(_event, { value }) =>
              change({ sampleRate: valueOf(value) })
            }
            options={rates}
            value={shownValue(rates, choice.sampleRate)}
          />
          {lossless ? (
            <Field
              label="Bit depth"
              onChange={(_event, { value }) =>
                change({ bitDepth: valueOf(value) })
              }
              options={depths}
              value={shownValue(depths, choice.bitDepth)}
            />
          ) : (
            <Field
              label="Bitrate"
              onChange={(_event, { value }) => change({ bitrate: value })}
              options={bitrates}
              value={shownValue(bitrates, choice.bitrate)}
            />
          )}
        </div>
      )}
    </div>
  );
};

/**
 * A group's head note: "Your saved choice", for a type with no rule that
 * started from one. Otherwise nothing: the pressed way says where the choice
 * comes from.
 * @param {object} params
 * @param {object} [params.rule] - The rule for the group's type.
 * @param {boolean} [params.saved] - Whether it started from a saved choice.
 * @returns {?object} The words, or nothing.
 */
export const RuleNote = ({ rule, saved }) =>
  // the pressed way says the rest: Your rule, or a one-off
  !rule && saved ? (
    <span className="conversion-rule">Your saved choice</span>
  ) : null;

// a group's classes: a skipped one fades all under its ways
const groupClass = (skipped) =>
  skipped ? 'conversion-group conversion-group-skipped' : 'conversion-group';

// the Skip button's words, counted
const skipWords = (count) =>
  count === 1 ? 'Skip this file' : `Skip these ${count} files`;

// why a group's files are left as they are, where its choice converts nothing
const leftBecause = ({ known, label, rule, skipped }) => {
  if (skipped) return 'skipped';

  // where the server converts by rules, a type with none is left by them
  return known && !rule
    ? `no rule converts ${label ?? 'its type'}`
    : 'chosen here';
};

/**
 * One extension's files in the dialog, of one type where the server has said:
 * their choice, and what each would become by it, asked of the server again
 * whenever the choice changes. Files left as they are ask nothing.
 * @param {object} params
 * @param {object} params.choice - The group's choice.
 * @param {string|null} [params.directory] - For files that are not downloads,
 * the folder their copies go in; null for beside each one.
 * @param {string} params.extension - The files' extension.
 * @param {object[]} params.files - The group's rows.
 * @param {string} params.groupKey - The group's key, as `groupByExtension` gives it.
 * @param {object} [params.known] - What the server said of each file when the
 * dialog opened, by id, where it was asked: its source, for files left.
 * @param {Function} params.onChoice - Takes the group's changed choice.
 * @param {Function} params.onMode - Takes the way of choosing switched to.
 * @param {Function} params.onPreviewed - Told the ids the server would
 * convert, or null while it is asked.
 * @param {Function} [params.onRemember] - Takes whether to save the choice.
 * @param {Function} [params.onSplit] - Splits the group into one item per
 *   file, where it has more than one and is not one of those items already.
 * @param {object[]} [params.profiles] - The device profiles, once known.
 * @param {boolean} [params.remember] - Whether the choice is to be saved.
 * @param {object} [params.rule] - The rule for the files' type, where there is one.
 * @param {boolean} [params.saved] - Whether it started from a saved choice.
 * @param {boolean} [params.rules] - Whether the server converts by rules.
 * @param {boolean} [params.skipped] - Whether its files are skipped.
 * @param {boolean} [params.showSkip] - Whether skipping is offered: with more
 *   than one group, since with one Cancel does it.
 * @param {string} [params.type] - The files' type, where the server has said.
 * @returns {object} The group.
 */
const ConvertGroup = ({
  choice,
  directory = null,
  extension,
  files,
  groupKey,
  known,
  onChoice,
  onMode,
  onPreviewed,
  onRemember,
  onSplit,
  profiles,
  remember,
  rule,
  rules,
  saved,
  showSkip = false,
  skipped = false,
  type,
}) => {
  const [previews, setPreviews] = useState(null);
  // asking the server about a new choice: the rows it had stay on screen,
  // dimmed, until the answer replaces them, so the group never empties and
  // the dialog keeps its height
  const [checking, setChecking] = useState(false);
  const [failed, setFailed] = useState(null);
  // a skipped group asks nothing and converts nothing, its choice kept as it is
  const used = skipped ? choices.LEAVE : choice;
  const asked = JSON.stringify(used);
  const target = choices.targetOf(used);

  useEffect(() => {
    // a later choice's answer replaces this one; an earlier one that arrives
    // after it is dropped, so the list never shows a choice no longer made
    let live = true;

    setChecking(Boolean(target));
    setFailed(null);
    // files left as they are need no answer: nothing is converted
    onPreviewed(groupKey, target ? null : []);

    const ask = async () => {
      try {
        const answer = await conversion.preview(
          files.map((file) => file.id),
          target,
          directory,
        );

        if (!live) return;
        setPreviews(answer);
        setChecking(false);
        onPreviewed(groupKey, conversion.convertedIds(answer));
      } catch (error) {
        if (!live) return;
        setChecking(false);
        setFailed(errorMessage(error));
        onPreviewed(groupKey, []);
      }
    };

    if (target) ask();

    return () => {
      live = false;
    };
    // the files are the ones the dialog opened with; only the choice, and for
    // files that are not downloads the folder, change
  }, [asked, directory]); // eslint-disable-line react-hooks/exhaustive-deps

  // the file as it is now, and whether a conversion already replaced the one
  // downloaded
  const names = new Map(files.map((file) => [file.id, currentNameOf(file)]));
  const replaced = new Set(
    files.filter((file) => wasReplaced(file)).map((file) => file.id),
  );
  const label = conversion.typeLabel(type);

  // where the server converts by rules, a type with none is left by them; any
  // other group left was left by the choice made here
  const why = leftBecause({ known, label, rule, skipped });
  // a file the server could not read when the dialog opened (gone, say) says
  // so, rather than that it is left
  const left = files.map((file) => {
    const answer = known?.[file.id];

    return answer && !answer.source && !answer.outcome
      ? answer
      : {
          copy: null,
          id: file.id,
          outcome: 'leave',
          reason: why,
          source: answer?.source,
        };
  });
  // a new choice's first answer is awaited with the files as they are shown,
  // dimmed: never an empty group
  const shown = target ? previews ?? left : left;

  return (
    <Segment className={groupClass(skipped)}>
      <div className="conversion-group-head">
        <span className="conversion-extension">
          {extension ? `.${extension}` : 'no extension'}
        </span>
        {label && label.toLowerCase() !== extension && (
          <span className="conversion-type">{label}</span>
        )}
        <span className="conversion-count">
          {files.length === 1 ? '1 file' : `${files.length} files`}
        </span>
        <RuleNote
          choice={choice}
          rule={rule}
          rules={rules}
          saved={saved}
          type={type}
        />
        {onSplit && files.length > 1 && (
          <Checkbox
            checked={false}
            className="conversion-split"
            label="Choose for each file"
            onChange={() => onSplit()}
          />
        )}
      </div>
      <ChoiceForm
        ceilings={choices.sourceCeilings(
          files.map((file) => known?.[file.id]?.source),
        )}
        choice={choice}
        disabled={skipped}
        hasRule={Boolean(rule)}
        lossySource={choices.isLossySource(type ?? extension)}
        onChoice={onChoice}
        onMode={onMode}
        profiles={profiles}
        skipLabel={showSkip ? skipWords(files.length) : undefined}
      />
      {/* a type with a rule starts from it every time; for one without, the
          choice is kept for next time only when asked */}
      {!rule && !skipped && onRemember && (
        <Checkbox
          checked={Boolean(remember)}
          className="conversion-remember"
          label={`Remember this choice for .${extension} files`}
          onChange={(_event, { checked }) => onRemember?.(checked)}
        />
      )}
      {failed && <p className="conversion-failed">{failed}</p>}
      {shown.length > 0 && (
        <>
          <div
            aria-hidden="true"
            className="conversion-columns"
          >
            <span>Before</span>
            <span />
            <span>After</span>
          </div>
          <ul
            aria-busy={checking || undefined}
            aria-label={`${extension ? `.${extension}` : 'Files'}: before and after`}
            className={`conversion-files${checking ? ' conversion-checking' : ''}`}
          >
            {shown.map((answer) => (
              <PreviewRow
                answer={answer}
                key={answer.id}
                name={names.get(answer.id) ?? answer.id}
                replaced={replaced.has(answer.id)}
                skipped={skipped}
              />
            ))}
          </ul>
        </>
      )}
    </Segment>
  );
};

/**
 * Where the copies of files that are not downloads go: beside each one, or
 * into a folder chosen in the Mac app's own picker, flat.
 * @param {object} params
 * @param {string|null} params.directory - The folder, or null for beside each file.
 * @param {Function} params.onChange - Called with the folder, or null.
 * @returns {object} The choice.
 */
export const SaveTo = ({ directory, onChange }) => {
  const pick = async () => {
    const chosen = await chooseFolder();

    // no folder chosen leaves the choice as it was
    if (chosen) onChange(chosen);
  };

  return (
    <div className="conversion-save-to conversion-choice">
      <span className="conversion-field-label">Save the copies</span>
      {/* drawn as the ways to convert are, the one in use pressed */}
      <Button.Group
        aria-label="Save the copies"
        className="conversion-modes"
        role="group"
        size="tiny"
      >
        <button
          aria-pressed={!directory}
          className={directory ? 'ui button' : 'ui active primary button'}
          onClick={() => onChange(null)}
          type="button"
        >
          Beside each file
        </button>
        <button
          aria-pressed={Boolean(directory)}
          className={directory ? 'ui active primary button' : 'ui button'}
          onClick={pick}
          type="button"
        >
          In a folder…
        </button>
      </Button.Group>
      {directory && (
        <div
          className="conversion-save-path"
          title={directory}
        >
          {directory}
        </div>
      )}
    </div>
  );
};

/**
 * What the dialog's Convert button says: how many files it converts, that
 * there is nothing to convert, or that the server is still being asked.
 * @param {object} params
 * @param {number} params.count - The files the server said it would convert.
 * @param {boolean} params.pending - Whether a group's answer is still awaited.
 * @returns {string} The words.
 */
export const convertLabel = ({ count, pending }) => {
  if (pending) return 'Checking files';
  if (count === 0) return 'Nothing to convert';
  return count === 1 ? 'Convert 1 file' : `Convert ${count} files`;
};

/**
 * Convert: the files grouped by extension, each group converted to an exact
 * format, for a device, or left, chosen here. Where the server converts by
 * rules, each file's type is asked of it first, an extension holding two
 * types (an M4A of ALAC beside one of AAC) is split, and each group starts
 * from the rule for its type; a type with no rule starts from the choice last
 * used for its extension in this browser, or is left. Where it converts for a
 * device, each group starts from the choice last used for its extension, or
 * that device. Each file's source and the copy it would get, each lossless or
 * lossy, or why it would be left or refused, is asked of the server again as a
 * choice changes. Convert sends only the files the server said it would
 * convert, each group with its choice, and remembers for its extension the
 * choice of each group whose type has no rule.
 * @param {object} params
 * @param {object[]} params.files - The rows to convert.
 * @param {Function} params.onClose - Closes the dialog.
 * @param {object} [params.options] - The server's options, for the configured target and rules.
 * @param {boolean} [params.standalone] - Whether the files are not downloads
 * (docs/audio-conversion.md, "Files that are not downloads"): their copies go
 * beside each one or into a folder chosen here, and what was sent goes to
 * `onSent` rather than a toast.
 * @param {Function} [params.onSent] - For files that are not downloads: called
 * with the server's answers once they are sent.
 * @returns {object} The dialog.
 */
export const ConvertDialog = ({
  files,
  onClose,
  onSent,
  options,
  standalone = false,
}) => {
  // the rows it was opened with: the page polls, and a poll is not a new question
  const shown = useMemo(
    () => files.slice(0, conversion.MAXIMUM_PREVIEWS),
    [], // eslint-disable-line react-hooks/exhaustive-deps
  );
  const rules = choices.followsRules(options);
  const [groups, setGroups] = useState(null);
  const [known, setKnown] = useState(null);
  const [profiles, setProfiles] = useState(null);
  const [chosen, setChosen] = useState(null);
  const [ready, setReady] = useState({});
  const [sending, setSending] = useState(false);
  // per group without a rule: whether its choice is saved for next time, and
  // whether it started from one (then the box starts ticked)
  const [remember, setRemember] = useState({});
  const [saved, setSaved] = useState({});
  // groups whose files are left out of this conversion
  const [skipped, setSkipped] = useState({});
  // groups split into one item per file, each with its own choice
  const [split, setSplit] = useState({});
  // what each group last had under Exact format and under Compatible with,
  // while the dialog is open, so going back to one finds it as it was left
  const [lastBy, setLastBy] = useState({});
  // for files that are not downloads: the folder their copies go in, or
  // null for beside each one
  const [directory, setDirectory] = useState(null);

  useEffect(() => {
    let live = true;

    // the profiles first, so a remembered device that has since gone is not
    // offered; and, where there are rules, each file's type, since an M4A is
    // ALAC or AAC by what it holds, and each has its own rule
    const load = async () => {
      const [list, answers] = await Promise.all([
        conversion.profiles().catch((error) => {
          // exact formats need no profiles; "Compatible with" is then disabled
          console.error(error);
          return [];
        }),
        rules
          ? conversion.preview(shown.map((file) => file.id)).catch((error) => {
              // without the types, each group starts as if it had no rule
              console.error(error);
              return [];
            })
          : null,
      ]);

      if (!live) return;

      const names = list.map((profile) => profile.name);
      const grouped = conversion.groupByExtension(
        shown,
        conversion.typesOf(answers),
      );

      setProfiles(list);
      setKnown(
        answers
          ? Object.fromEntries(answers.map((answer) => [answer.id, answer]))
          : null,
      );
      setGroups(grouped);
      const started = Object.fromEntries(
        grouped.map(({ extension, key }) => [
          key,
          choices.hasSavedChoice(extension),
        ]),
      );
      setSaved(started);
      setRemember(started);
      const starts = Object.fromEntries(
        grouped.map(({ extension, key, type }) => [
          key,
          choices.choiceFor({ extension, options, profiles: names, type }),
        ]),
      );
      setChosen(starts);
      setLastBy(
        Object.fromEntries(
          Object.entries(starts)
            .filter(([, choice]) => !choice?.byRule && choice?.mode !== 'leave')
            .map(([key, choice]) => [key, { [choice.mode]: choice }]),
        ),
      );
    };

    load();

    return () => {
      live = false;
    };
    // once, when the dialog opens
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const onPreviewed = useCallback(
    (key, converted) =>
      setReady((previous) => ({ ...previous, [key]: converted })),
    [],
  );

  const choose = (key, choice) => {
    setChosen((previous) => ({ ...previous, [key]: choice }));

    const way = choice?.byRule ? null : choice?.mode;

    if (way === 'device') {
      choices.rememberDevice(choice.profile);
    }

    if (way === 'format' || way === 'device') {
      setLastBy((previous) => ({
        ...previous,
        [key]: { ...previous[key], [way]: choice },
      }));
    }
  };

  // a press on one of a group's ways: Your rule, Exact format, Compatible with
  // or Skip. pressing the way it was on before it was skipped only brings it
  // back; Exact format from the rule keeps the rule's values, as a one-off
  const switchTo = ({ key, mode, type }) => {
    const current = chosen[key];

    if (mode === 'skip') {
      setSkipped((previous) => ({ ...previous, [key]: true }));
      return;
    }

    const was = current?.byRule
      ? 'rule'
      : current?.mode === 'device'
        ? 'device'
        : 'format';
    const back = skipped[key] && mode === was;
    setSkipped((previous) => ({ ...previous, [key]: false }));

    if (back) return;

    const last = lastBy[key]?.[mode];

    if (mode === 'rule') {
      choose(key, choices.followingRule(choices.ruleFor(options, type)));
    } else if (last) {
      choose(key, last);
    } else if (mode === 'format' && current?.byRule) {
      choose(key, choices.normalise(current));
    } else {
      choose(
        key,
        choices.switchMode({
          choice: current,
          mode,
          options,
          profiles: (profiles ?? []).map((profile) => profile.name),
          type,
        }),
      );
    }
  };

  // what the dialog converts in: each group, or for a split one, one item per
  // file, keyed under the group's
  const units = (groups ?? []).flatMap((group) =>
    split[group.key]
      ? group.files.map((file) => ({
          ...group,
          files: [file],
          key: `${group.key}/${file.id}`,
          parent: group.key,
        }))
      : [{ ...group, parent: null }],
  );

  // a group split: each file starts from the group's choice, as it was, and
  // the group's own is kept for when they are put back together
  const splitGroup = (group) => {
    const copy = (map) =>
      Object.fromEntries(
        group.files.map((file) => [
          `${group.key}/${file.id}`,
          map[`${group.key}/${file.id}`] ?? map[group.key],
        ]),
      );

    setChosen((previous) => ({ ...previous, ...copy(previous) }));
    setLastBy((previous) => ({ ...previous, ...copy(previous) }));
    setSkipped((previous) => ({ ...previous, ...copy(previous) }));
    setSplit((previous) => ({ ...previous, [group.key]: true }));
  };

  const ids = units.flatMap(({ key }) => ready[key] ?? []);
  // a group's answer is awaited until it says which files it converts
  const pending = !chosen || units.some(({ key }) => ready[key] == null);

  const send = async () => {
    setSending(true);

    try {
      // a type with a rule starts from it every time: a choice made for it here
      // is for this time only. one without is saved only when asked, and a
      // saved one unticked is forgotten
      for (const { extension, key, parent, type } of units) {
        // a skipped group changes nothing saved either, nor does one file of
        // a split group: a choice is kept for a type, not a file
        if (!parent && !skipped[key] && !choices.ruleFor(options, type)) {
          if (remember[key]) {
            choices.rememberChoice(extension, chosen[key]);
          } else {
            choices.forgetChoice(extension);
          }
        }
      }

      const responses = await Promise.all(
        units
          .filter(({ key }) => (ready[key] ?? []).length > 0)
          .map(({ key }) =>
            conversion.convert(
              ready[key],
              choices.targetOf(chosen[key]),
              standalone ? directory : undefined,
            ),
          ),
      );

      if (standalone) {
        onSent?.(responses);
        return;
      }

      const outcome = conversion.describeRequests(responses);

      toast[outcome.kind](outcome.message);
      onClose();
    } catch (error) {
      toast.error(errorMessage(error));
      setSending(false);
    }
  };

  const renderUnit = ({ extension, files: grouped, key, parent, type }) => (
    <ConvertGroup
      choice={chosen[key]}
      directory={standalone ? directory : null}
      extension={extension}
      files={grouped}
      groupKey={key}
      key={key}
      known={known}
      onChoice={(choice) => choose(key, choice)}
      onMode={(mode) => switchTo({ key, mode, type: type ?? extension })}
      onPreviewed={onPreviewed}
      onRemember={
        parent
          ? undefined
          : (checked) =>
              setRemember((previous) => ({ ...previous, [key]: checked }))
      }
      onSplit={
        parent
          ? undefined
          : () => splitGroup((groups ?? []).find((group) => group.key === key))
      }
      profiles={profiles}
      remember={remember[key]}
      rule={choices.ruleFor(options, type)}
      rules={rules}
      saved={parent ? false : saved[key]}
      showSkip={units.length > 1}
      skipped={Boolean(skipped[key])}
      type={type}
    />
  );

  return (
    <Modal
      className={
        anchorsMenus()
          ? 'conversion-dialog conversion-dialog-fitted conversion-dialog-anchored'
          : 'conversion-dialog conversion-dialog-fitted'
      }
      onClose={onClose}
      open
      size="small"
    >
      <Modal.Header>
        Convert
        <span className="conversion-header-count">
          {shown.length === 1 ? '1 file' : `${shown.length} files`}
        </span>
      </Modal.Header>
      {/* with anchored menus, the content scrolls between the header and the
          buttons, and a menu, placed against the window, is not clipped by
          it; without them, the dialog scrolls with the page, as a scrolling
          content would clip a menu, and a long list of files scrolls within
          its group (see Conversion.css) */}
      <Modal.Content>
        {files.length > shown.length && (
          <p className="conversion-why">
            {`The first ${shown.length} of ${files.length} are shown and converted; convert the rest in another go.`}
          </p>
        )}
        {standalone && (
          <SaveTo
            directory={directory}
            onChange={setDirectory}
          />
        )}
        {!chosen && (
          <Loader
            active
            inline="centered"
            size="small"
          />
        )}
        {chosen &&
          (groups ?? []).map((group) =>
            split[group.key] ? (
              <div
                className="conversion-split-set"
                key={group.key}
              >
                <div className="conversion-split-bar">
                  <span>
                    {`${group.extension ? `.${group.extension}` : 'No extension'}, ${group.files.length} files, each chosen on its own`}
                  </span>
                  <Checkbox
                    checked
                    className="conversion-split"
                    label="Choose for each file"
                    onChange={() =>
                      setSplit((previous) => ({
                        ...previous,
                        [group.key]: false,
                      }))
                    }
                  />
                </div>
                {units
                  .filter((unit) => unit.parent === group.key)
                  .map((unit) => renderUnit(unit))}
              </div>
            ) : (
              renderUnit({ ...group, parent: null })
            ),
          )}
      </Modal.Content>
      <Modal.Actions>
        <Button onClick={onClose}>Cancel</Button>
        <Button
          className="conversion-submit"
          content={convertLabel({ count: ids.length, pending })}
          disabled={pending || ids.length === 0 || sending}
          icon="exchange"
          loading={sending}
          onClick={send}
          primary
        />
      </Modal.Actions>
    </Modal>
  );
};

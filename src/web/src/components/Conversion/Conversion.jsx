import './Conversion.css';
import * as conversion from '../../lib/conversion';
import * as choices from '../../lib/conversionChoices';
import { errorMessage } from '../../lib/errors';
import { getFileName } from '../../lib/util';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { toast } from 'react-toastify';
import {
  Button,
  Dropdown,
  Icon,
  Label,
  Loader,
  Modal,
  Popup,
  Segment,
  Table,
} from 'semantic-ui-react';

/**
 * Some audio in one line: its format, a lossless or lossy label beside it, and
 * its depth or bitrate and rate.
 * @param {object} params
 * @param {object} [params.summary] - The server's summary of the audio.
 * @param {'lossless'|'lossy'} [params.quality] - The label, where the caller
 * has worked it out; the summary's own otherwise.
 * @returns {object} The line, or nothing for no audio.
 */
export const AudioLine = ({ quality, summary }) => {
  const parts = conversion.audioParts(summary, quality);

  if (!parts) return null;

  return (
    <span className="conversion-audio">
      <span className="conversion-format">{parts.format}</span>
      <Label
        basic
        className={`conversion-quality conversion-${parts.quality}`}
        color={parts.quality === 'lossless' ? 'green' : 'orange'}
        size="mini"
      >
        {parts.quality}
      </Label>
      {parts.detail && (
        <span className="conversion-detail">{parts.detail}</span>
      )}
    </span>
  );
};

/**
 * A source and the copy made of it, each with its label. The copy's label is
 * lossless only where the source's was.
 * @param {object} params
 * @param {object} [params.copy] - The copy's summary, if there is one.
 * @param {object} [params.source] - The source's summary.
 * @returns {object} The pair.
 */
export const SourceAndCopy = ({ copy, source }) => (
  <span className="conversion-pair">
    <AudioLine summary={source} />
    {copy && (
      <>
        <Icon
          className="conversion-arrow"
          name="long arrow alternate right"
        />
        <AudioLine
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
      color="olive"
      content={content}
      icon="exchange"
      onClick={() => onConvertRequested(convertible)}
    />
  );
};

/**
 * One download in the dialog: its name, its source and the copy it would get,
 * and what will happen, in the server's words.
 * @param {object} params
 * @param {object} params.answer - The server's preview.
 * @param {string} params.name - The file's name.
 * @returns {object} The row.
 */
export const PreviewRow = ({ answer, name }) => {
  const verdict = conversion.verdictOf(answer);

  return (
    <Table.Row
      className={`conversion-preview conversion-${verdict.kind}`}
      negative={verdict.kind === 'refuse'}
    >
      <Table.Cell>
        <div className="conversion-name">{name}</div>
        <SourceAndCopy
          copy={answer.copy}
          source={answer.source}
        />
        <div className="conversion-verdict">{verdict.words}</div>
      </Table.Cell>
    </Table.Row>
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
  { key: SAME, text: 'Same depth as the source', value: SAME },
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
  { key: SAME, text: 'Same rate as the source', value: SAME },
  ...choices.ratesFor(format).map((rate) => ({
    key: rate,
    text: kilohertzText(rate),
    value: rate,
  })),
];

const valueOf = (value) => (value === SAME ? null : value);

/**
 * How one group of files is to be converted: an exact format with its rate
 * and depth or bitrate, compatible with a device, or not at all.
 * @param {object} params
 * @param {object} params.choice - The choice, as `lib/conversionChoices` shapes it.
 * @param {boolean} [params.lossySource] - Whether the group's files are lossy.
 * @param {Function} params.onChoice - Takes the changed choice.
 * @param {Function} params.onMode - Takes the way of choosing switched to.
 * @param {object[]} [params.profiles] - The device profiles, once known.
 * @returns {object} The form.
 */
export const ChoiceForm = ({
  choice,
  lossySource = false,
  onChoice,
  onMode,
  profiles,
}) => {
  const device = choice.mode === 'device';
  const leave = choice.mode === 'leave';
  const lossless = choices.isLosslessFormat(choice.format);
  // a lossy file never becomes lossless: only the lossy formats are offered
  const formats = lossySource
    ? FORMAT_OPTIONS.filter((option) => !choices.isLosslessFormat(option.value))
    : FORMAT_OPTIONS;
  const change = (part) => onChoice(choices.changeFormat(choice, part));

  return (
    <div className="conversion-choice">
      <Button.Group size="tiny">
        <Button
          active={!device && !leave}
          content="Exact format"
          onClick={() => onMode('format')}
          type="button"
        />
        <Button
          active={device}
          content="Compatible with"
          disabled={(profiles?.length ?? 0) === 0}
          onClick={() => onMode('device')}
          type="button"
        />
        <Button
          active={leave}
          content="Leave as it is"
          onClick={() => onMode('leave')}
          type="button"
        />
      </Button.Group>
      {leave ? null : device ? (
        <Dropdown
          aria-label="Device"
          onChange={(_event, { value }) =>
            onChoice({ mode: 'device', profile: value })
          }
          options={(profiles ?? []).map((profile) => ({
            key: profile.name,
            text: profile.label,
            value: profile.name,
          }))}
          selection
          value={choice.profile}
        />
      ) : (
        <>
          <Dropdown
            aria-label="Format"
            compact
            onChange={(_event, { value }) => change({ format: value })}
            options={formats}
            placeholder="Format"
            selection
            value={lossySource && lossless ? null : choice.format}
          />
          <Dropdown
            aria-label="Sample rate"
            onChange={(_event, { value }) =>
              change({ sampleRate: valueOf(value) })
            }
            options={rateOptions(choice.format)}
            selection
            value={choice.sampleRate ?? SAME}
          />
          {lossless ? (
            <Dropdown
              aria-label="Bit depth"
              onChange={(_event, { value }) =>
                change({ bitDepth: valueOf(value) })
              }
              options={depthOptions(choice.format)}
              selection
              value={choice.bitDepth ?? SAME}
            />
          ) : (
            <Dropdown
              aria-label="Bitrate"
              onChange={(_event, { value }) => change({ bitrate: value })}
              options={BITRATE_OPTIONS}
              selection
              value={choice.bitrate}
            />
          )}
        </>
      )}
    </div>
  );
};

/**
 * The words above the dialog's groups: where each file type starts.
 * @param {object} params
 * @param {boolean} params.rules - Whether the server converts by rules.
 * @returns {object} The words.
 */
export const ConvertNote = ({ rules }) => (
  <p className="conversion-why">
    {rules
      ? 'Each file type starts from your rule for it, and a choice made here for such a type is for this time only. A type with no rule starts from the choice last used for it in this browser, or is left as it is.'
      : 'Each file type’s choice is remembered in this browser.'}
  </p>
);

/**
 * Whether a group goes by the rule for its type, or by a choice made for this
 * once, where there is a rule for it.
 * @param {object} params
 * @param {object} params.choice - The group's choice.
 * @param {object} [params.rule] - The rule for the group's type.
 * @param {string} [params.type] - The group's type.
 * @returns {object} The words, or nothing where there is no rule.
 */
export const RuleNote = ({ choice, rule, type }) => {
  if (!rule) return null;

  const label = conversion.typeLabel(type) ?? type;

  return (
    <span className="conversion-rule">
      {choices.isRuleChoice(choice, rule)
        ? `By your rule for ${label}`
        : `For this time only, not your rule for ${label}`}
    </span>
  );
};

/**
 * One extension's files in the dialog, of one type where the server has said:
 * their choice, and what each would become by it, asked of the server again
 * whenever the choice changes. Files left as they are ask nothing.
 * @param {object} params
 * @param {object} params.choice - The group's choice.
 * @param {string} params.extension - The files' extension.
 * @param {object[]} params.files - The group's rows.
 * @param {string} params.groupKey - The group's key, as `groupByExtension` gives it.
 * @param {object} [params.known] - What the server said of each file when the
 * dialog opened, by id, where it was asked: its source, for files left.
 * @param {Function} params.onChoice - Takes the group's changed choice.
 * @param {Function} params.onMode - Takes the way of choosing switched to.
 * @param {Function} params.onPreviewed - Told the ids the server would convert, empty while it is asked.
 * @param {object[]} [params.profiles] - The device profiles, once known.
 * @param {object} [params.rule] - The rule for the files' type, where there is one.
 * @param {string} [params.type] - The files' type, where the server has said.
 * @returns {object} The group.
 */
const ConvertGroup = ({
  choice,
  extension,
  files,
  groupKey,
  known,
  onChoice,
  onMode,
  onPreviewed,
  profiles,
  rule,
  type,
}) => {
  const [previews, setPreviews] = useState(null);
  const [failed, setFailed] = useState(null);
  const asked = JSON.stringify(choice);
  const target = choices.targetOf(choice);

  useEffect(() => {
    // a later choice's answer replaces this one; an earlier one that arrives
    // after it is dropped, so the list never shows a choice no longer made
    let live = true;

    setPreviews(null);
    setFailed(null);
    onPreviewed(groupKey, []);

    const ask = async () => {
      try {
        const answer = await conversion.preview(
          files.map((file) => file.id),
          target,
        );

        if (!live) return;
        setPreviews(answer);
        onPreviewed(groupKey, conversion.convertedIds(answer));
      } catch (error) {
        if (live) setFailed(errorMessage(error));
      }
    };

    // files left as they are need no answer: nothing is converted
    if (target) ask();

    return () => {
      live = false;
    };
    // the files are the ones the dialog opened with; only the choice changes
  }, [asked]); // eslint-disable-line react-hooks/exhaustive-deps

  const names = new Map(
    files.map((file) => [file.id, getFileName(file.filename)]),
  );
  const label = conversion.typeLabel(type);

  // where the server converts by rules, a type with none is left by them; any
  // other group left was left by the choice made here
  const why =
    known && !rule ? `no rule converts ${label ?? 'its type'}` : 'chosen here';
  // a file the server could not read when the dialog opened (gone, say) says
  // so, rather than that it is left
  const shown = target
    ? previews
    : files.map((file) => {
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

  return (
    <Segment className="conversion-group">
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
          type={type}
        />
      </div>
      <ChoiceForm
        choice={choice}
        lossySource={choices.isLossySource(type ?? extension)}
        onChoice={onChoice}
        onMode={onMode}
        profiles={profiles}
      />
      {failed && <p className="conversion-failed">{failed}</p>}
      {!shown && !failed && (
        <Loader
          active
          inline="centered"
          size="small"
        />
      )}
      {shown && (
        <Table
          basic="very"
          compact
          unstackable
        >
          <Table.Body>
            {shown.map((answer) => (
              <PreviewRow
                answer={answer}
                key={answer.id}
                name={names.get(answer.id) ?? answer.id}
              />
            ))}
          </Table.Body>
        </Table>
      )}
    </Segment>
  );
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
 * @returns {object} The dialog.
 */
export const ConvertDialog = ({ files, onClose, options }) => {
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
      setChosen(
        Object.fromEntries(
          grouped.map(({ extension, key, type }) => [
            key,
            choices.choiceFor({ extension, options, profiles: names, type }),
          ]),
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

  const choose = (key, choice) =>
    setChosen((previous) => ({ ...previous, [key]: choice }));

  const ids = (groups ?? []).flatMap(({ key }) => ready[key] ?? []);

  const send = async () => {
    setSending(true);

    try {
      // a type with a rule starts from it every time: a choice made for it here
      // is for this time only
      for (const { extension, key, type } of groups) {
        if (!choices.ruleFor(options, type)) {
          choices.rememberChoice(extension, chosen[key]);
        }
      }

      const responses = await Promise.all(
        groups
          .filter(({ key }) => (ready[key] ?? []).length > 0)
          .map(({ key }) =>
            conversion.convert(ready[key], choices.targetOf(chosen[key])),
          ),
      );
      const outcome = conversion.describeRequests(responses);

      toast[outcome.kind](outcome.message);
      onClose();
    } catch (error) {
      toast.error(errorMessage(error));
      setSending(false);
    }
  };

  return (
    <Modal
      className="conversion-dialog"
      onClose={onClose}
      open
      size="small"
    >
      <Modal.Header>
        {shown.length === 1
          ? 'Convert 1 file'
          : `Convert ${shown.length} files`}
      </Modal.Header>
      <Modal.Content scrolling>
        <ConvertNote rules={rules} />
        {files.length > shown.length && (
          <p className="conversion-why">
            {`The first ${shown.length} of ${files.length} are shown and converted; convert the rest in another go.`}
          </p>
        )}
        {!chosen && (
          <Loader
            active
            inline="centered"
            size="small"
          />
        )}
        {chosen &&
          groups.map(({ extension, files: grouped, key, type }) => (
            <ConvertGroup
              choice={chosen[key]}
              extension={extension}
              files={grouped}
              groupKey={key}
              key={key}
              known={known}
              onChoice={(choice) => choose(key, choice)}
              onMode={(mode) =>
                choose(
                  key,
                  choices.switchMode({
                    choice: chosen[key],
                    mode,
                    options,
                    profiles: (profiles ?? []).map((profile) => profile.name),
                    type,
                  }),
                )
              }
              onPreviewed={onPreviewed}
              profiles={profiles}
              rule={choices.ruleFor(options, type)}
              type={type}
            />
          ))}
      </Modal.Content>
      <Modal.Actions>
        <Button onClick={onClose}>Cancel</Button>
        <Button
          color="olive"
          content={
            ids.length === 1 ? 'Convert 1 file' : `Convert ${ids.length} files`
          }
          disabled={ids.length === 0 || sending}
          icon="exchange"
          loading={sending}
          onClick={send}
        />
      </Modal.Actions>
    </Modal>
  );
};

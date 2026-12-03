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
          size="small"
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

const DEPTH_OPTIONS = [
  { key: SAME, text: 'Same depth as the source', value: SAME },
  ...choices.BIT_DEPTHS.map((depth) => ({
    key: depth,
    text: `${depth}-bit, or the source's if lower`,
    value: depth,
  })),
];

const BITRATE_OPTIONS = choices.BITRATES.map((kbps) => ({
  key: kbps,
  text: `${kbps} kbps, or the source's if lower`,
  value: kbps,
}));

const rateOptions = (format) => [
  { key: SAME, text: 'Same rate as the source', value: SAME },
  ...choices.ratesFor(format).map((rate) => ({
    key: rate,
    text: `${kilohertzText(rate)}, or the source's if lower`,
    value: rate,
  })),
];

const valueOf = (value) => (value === SAME ? null : value);

/**
 * How one group of files is to be converted: an exact format with its rate
 * and depth or bitrate, or compatible with a device. Every part says that a
 * source below it is not raised, because the server will not.
 * @param {object} params
 * @param {object} params.choice - The choice, as `lib/conversionChoices` shapes it.
 * @param {Function} params.onChoice - Takes the changed choice.
 * @param {Function} params.onMode - Takes the way of choosing switched to.
 * @param {object[]} [params.profiles] - The device profiles, once known.
 * @returns {object} The form.
 */
export const ChoiceForm = ({ choice, onChoice, onMode, profiles }) => {
  const device = choice.mode === 'device';
  const lossless = !device && choices.isLosslessFormat(choice.format);
  const change = (part) => onChoice(choices.changeFormat(choice, part));

  return (
    <div className="conversion-choice">
      <Button.Group size="tiny">
        <Button
          active={!device}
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
      </Button.Group>
      {device ? (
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
            options={FORMAT_OPTIONS}
            selection
            value={choice.format}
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
              options={DEPTH_OPTIONS}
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
 * One extension's files in the dialog: their choice, and what each would
 * become by it, asked of the server again whenever the choice changes.
 * @param {object} params
 * @param {object} params.choice - The group's choice.
 * @param {string} params.extension - The files' extension.
 * @param {object[]} params.files - The group's rows.
 * @param {Function} params.onChoice - Takes the group's changed choice.
 * @param {Function} params.onMode - Takes the way of choosing switched to.
 * @param {Function} params.onPreviewed - Told the ids the server would convert, empty while it is asked.
 * @param {object[]} [params.profiles] - The device profiles, once known.
 * @returns {object} The group.
 */
const ConvertGroup = ({
  choice,
  extension,
  files,
  onChoice,
  onMode,
  onPreviewed,
  profiles,
}) => {
  const [previews, setPreviews] = useState(null);
  const [failed, setFailed] = useState(null);
  const asked = JSON.stringify(choice);

  useEffect(() => {
    // a later choice's answer replaces this one; an earlier one that arrives
    // after it is dropped, so the list never shows a choice no longer made
    let live = true;

    setPreviews(null);
    setFailed(null);
    onPreviewed(extension, []);

    const ask = async () => {
      try {
        const answer = await conversion.preview(
          files.map((file) => file.id),
          choices.targetOf(choice),
        );

        if (!live) return;
        setPreviews(answer);
        onPreviewed(extension, conversion.convertedIds(answer));
      } catch (error) {
        if (live) setFailed(errorMessage(error));
      }
    };

    ask();

    return () => {
      live = false;
    };
    // the files are the ones the dialog opened with; only the choice changes
  }, [asked]); // eslint-disable-line react-hooks/exhaustive-deps

  const names = new Map(
    files.map((file) => [file.id, getFileName(file.filename)]),
  );

  return (
    <Segment className="conversion-group">
      <div className="conversion-group-head">
        <span className="conversion-extension">
          {extension ? `.${extension}` : 'no extension'}
        </span>
        <span className="conversion-count">
          {files.length === 1 ? '1 file' : `${files.length} files`}
        </span>
      </div>
      <ChoiceForm
        choice={choice}
        onChoice={onChoice}
        onMode={onMode}
        profiles={profiles}
      />
      {failed && <p className="conversion-failed">{failed}</p>}
      {!previews && !failed && (
        <Loader
          active
          inline="centered"
          size="small"
        />
      )}
      {previews && (
        <Table
          basic="very"
          compact
          unstackable
        >
          <Table.Body>
            {previews.map((answer) => (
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
 * format or for a device, chosen here, starting from the choice last used for
 * that extension in this browser or else the configured one. Each file's
 * source and the copy it would get, each lossless or lossy, or why it would be
 * left or refused, is asked of the server again as a choice changes. Convert
 * sends only the files the server said it would convert, each group with its
 * choice, and remembers every group's choice for its extension.
 * @param {object} params
 * @param {object[]} params.files - The rows to convert.
 * @param {Function} params.onClose - Closes the dialog.
 * @param {object} [params.options] - The server's options, for the configured target.
 * @returns {object} The dialog.
 */
export const ConvertDialog = ({ files, onClose, options }) => {
  // the rows it was opened with: the page polls, and a poll is not a new question
  const shown = useMemo(
    () => files.slice(0, conversion.MAXIMUM_PREVIEWS),
    [], // eslint-disable-line react-hooks/exhaustive-deps
  );
  const groups = useMemo(() => conversion.groupByExtension(shown), [shown]);
  const [profiles, setProfiles] = useState(null);
  const [chosen, setChosen] = useState(null);
  const [ready, setReady] = useState({});
  const [sending, setSending] = useState(false);

  useEffect(() => {
    let live = true;

    // the profiles first, so a remembered device that has since gone is not offered
    const load = async () => {
      let list = [];

      try {
        list = await conversion.profiles();
      } catch (error) {
        // exact formats need no profiles; "Compatible with" is then disabled
        console.error(error);
      }

      if (!live) return;

      const names = list.map((profile) => profile.name);
      setProfiles(list);
      setChosen(
        Object.fromEntries(
          groups.map(({ extension }) => [
            extension,
            choices.choiceFor({ extension, options, profiles: names }),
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
    (extension, converted) =>
      setReady((previous) => ({ ...previous, [extension]: converted })),
    [],
  );

  const choose = (extension, choice) =>
    setChosen((previous) => ({ ...previous, [extension]: choice }));

  const ids = groups.flatMap(({ extension }) => ready[extension] ?? []);

  const send = async () => {
    setSending(true);

    try {
      for (const { extension } of groups) {
        choices.rememberChoice(extension, chosen[extension]);
      }

      const responses = await Promise.all(
        groups
          .filter(({ extension }) => (ready[extension] ?? []).length > 0)
          .map(({ extension }) =>
            conversion.convert(
              ready[extension],
              choices.targetOf(chosen[extension]),
            ),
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
        <p className="conversion-why">
          A copy is never made at a higher sample rate, bit depth or bitrate
          than its source, and a lossy file never becomes a lossless format.
          Each file type&apos;s choice is remembered in this browser.
        </p>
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
          groups.map(({ extension, files: grouped }) => (
            <ConvertGroup
              choice={chosen[extension]}
              extension={extension}
              files={grouped}
              key={extension}
              onChoice={(choice) => choose(extension, choice)}
              onMode={(mode) =>
                choose(
                  extension,
                  choices.switchMode({
                    choice: chosen[extension],
                    mode,
                    options,
                    profiles: (profiles ?? []).map((profile) => profile.name),
                  }),
                )
              }
              onPreviewed={onPreviewed}
              profiles={profiles}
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

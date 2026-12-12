import './Send.css';
import { errorMessage } from '../../lib/errors';
import * as sendLibrary from '../../lib/send';
import React, { useEffect, useMemo, useState } from 'react';
import {
  Button,
  Checkbox,
  Icon,
  Input,
  Label,
  Loader,
  Message,
  Modal,
  Popup,
  Radio,
  Table,
} from 'semantic-ui-react';

/**
 * The row's Send control, and where its sends stand: queued or waiting,
 * sending, sent, refused or failed, with why in its tooltip. A press opens the
 * dialog for the row.
 * @param {object} params
 * @param {object} params.file - The row.
 * @param {Function} params.onSendRequested - Opens the dialog for some rows.
 * @returns {object} The control, or nothing for a row that cannot be sent.
 */
export const SendRowButton = ({ file, onSendRequested }) => {
  const sendable = sendLibrary.isSendable(file);

  if (!sendable && !(file.sends?.length > 0)) {
    return null;
  }

  const control = sendLibrary.describeRow(file.sends);

  return (
    <Popup
      content={control.tip}
      on="hover"
      position="left center"
      trigger={
        <Icon
          aria-label="Send"
          className="send-row"
          color={control.color}
          link={sendable}
          loading={control.loading}
          name={control.icon}
          onClick={() => {
            if (sendable) onSendRequested([file]);
          }}
        />
      }
    />
  );
};

/**
 * Send, for a selection: offered as soon as something in it can be sent.
 * @param {object} params
 * @param {string} [params.content] - The label.
 * @param {Function} params.onSendRequested - Opens the dialog for some rows.
 * @param {object[]} params.rows - The selected rows.
 * @returns {object} The button, or nothing.
 */
export const SendButton = ({ content = 'Send', onSendRequested, rows }) => {
  const sendable = rows.filter((row) => sendLibrary.isSendable(row));

  if (sendable.length === 0) return null;

  return (
    <Button
      color="blue"
      content={content}
      icon="paper plane"
      onClick={() => onSendRequested(sendable)}
    />
  );
};

// a destination as the list of them shows it: its name, and why it waits
const DestinationChoice = ({ checked, destination, onChange }) => (
  <div className="send-destination">
    <Checkbox
      checked={checked}
      label={destination.label}
      onChange={(_, { checked: next }) => onChange(next)}
    />
    {destination.convert && (
      <Label
        basic
        size="tiny"
      >
        {`converted for ${destination.convert} first`}
      </Label>
    )}
    {!destination.ready && (
      <div className="send-destination-waiting">
        <Icon name="hourglass half" />
        {`Not ready: ${destination.reason ?? 'unknown'}. Files wait until it is.`}
      </div>
    )}
  </div>
);

// a name at a destination is a file's name, not a person's: nothing is filled
// in, corrected or capitalised. Safari offers "AutoFill Contact" on a field it
// reads as a person's name (its label or aria-label says "name") and ignores
// autocomplete="off" there, but it leaves alone a field whose name attribute
// says "search". Given to the <input> itself: Input would put spellCheck on
// its wrapper
const FILE_NAME_INPUT = {
  autoCapitalize: 'off',
  autoComplete: 'off',
  autoCorrect: 'off',
  name: 'search',
  spellCheck: false,
};

// one file in the list of names. Where names are taken the field comes first,
// at full width: it is what is edited, and it starts as the file's own name.
// Under it the way back -- the original name and Revert, once the name has
// changed -- and the suggestion from the file's tags, with the tags behind it
// said under that. The extension stays as it is
const NameRow = ({
  file,
  onChange,
  onRevert,
  onSuggest,
  sentBefore,
  showName,
  stem,
  suggesting,
  suggestion,
}) => {
  const name = sendLibrary.fileNameOf(file);
  const extension = sendLibrary.extensionOf(name);
  const changed = stem !== sendLibrary.stemOf(name);
  const problem = showName ? sendLibrary.nameProblem(stem) : null;
  const hint = sendLibrary.describeSuggestion(suggestion);
  const sent = sentBefore && (
    <Label
      basic
      className="send-sent-before"
      color="green"
      size="tiny"
    >
      sent before
    </Label>
  );

  if (!showName) {
    return (
      <li className="send-file-item">
        <span className="send-file">{name}</span>
        {sent}
      </li>
    );
  }

  return (
    <li className="send-file-item">
      <Input
        aria-label={`Name for ${name}`}
        error={Boolean(problem)}
        fluid
        input={FILE_NAME_INPUT}
        label={{ basic: true, content: extension }}
        labelPosition="right"
        onChange={(_, { value }) => onChange(value)}
        value={stem}
      />
      {problem && <div className="send-name-problem">{problem}</div>}
      <div className="send-name-meta">
        <span className="send-original">
          {changed && (
            <>
              <span className="send-original-label">Original: </span>
              {name}
            </>
          )}
          {sent}
        </span>
        <span className="send-name-actions">
          {changed && (
            <Button
              aria-label={`Revert to the original name of ${name}`}
              basic
              className="send-revert"
              content="Revert"
              icon="undo"
              onClick={onRevert}
              size="small"
              title={`Back to ${name}`}
              type="button"
            />
          )}
          <Button
            aria-label={`Suggest from tags for ${name}`}
            basic
            className="send-suggest"
            content="From tags"
            disabled={suggesting}
            icon="tag"
            loading={suggesting}
            onClick={onSuggest}
            size="small"
            title="Suggest a name from the file's tags"
            type="button"
          />
        </span>
      </div>
      {hint && (
        <div
          className={`send-name-hint${suggestion.name ? '' : ' send-name-none'}`}
        >
          {hint}
        </div>
      )}
    </li>
  );
};

// what can be done about a send that a different file's name refused: send it
// under another name, or in place of that file
const ExistsActions = ({ canReplace, extension, onRetry, send }) => {
  const [renaming, setRenaming] = useState(false);
  const [stem, setStem] = useState(
    `${sendLibrary.stemOf(send.name ?? '')} (2)`,
  );
  const problem = sendLibrary.nameProblem(stem);

  if (renaming) {
    return (
      <div className="send-rename">
        <Input
          aria-label="New name"
          error={Boolean(problem)}
          input={FILE_NAME_INPUT}
          label={{ basic: true, content: extension }}
          labelPosition="right"
          onChange={(_, { value }) => setStem(value)}
          size="mini"
          value={stem}
        />
        <Button
          content="Send"
          disabled={Boolean(problem)}
          onClick={() => onRetry({ name: `${stem}${extension}` })}
          primary
          size="mini"
        />
        <Button
          content="Cancel"
          onClick={() => setRenaming(false)}
          size="mini"
        />
      </div>
    );
  }

  return (
    <div className="send-exists-actions">
      <Button
        content="Rename"
        icon="pencil"
        onClick={() => setRenaming(true)}
        size="mini"
      />
      {canReplace && (
        <Button
          color="orange"
          content="Replace"
          icon="exchange"
          onClick={() => onRetry({ replace: true })}
          size="mini"
        />
      )}
    </div>
  );
};

const STATE_ICONS = {
  cancelled: { color: 'grey', name: 'minus circle' },
  failed: { color: 'red', name: 'warning circle' },
  queued: { color: 'grey', name: 'hourglass half' },
  refused: { color: 'orange', name: 'ban' },
  sending: { color: 'blue', loading: true, name: 'spinner' },
  sent: { color: 'green', name: 'check' },
  waiting: { color: 'grey', name: 'hourglass half' },
};

/**
 * The Send dialog: the destinations to send to, a name for each file, copy or
 * move and whether the rows leave the list -- each only where a chosen
 * destination offers it -- then each send as it goes, watched until it ends.
 * Closing it stops nothing: the files go on the server.
 * @param {object} params
 * @param {object[]} params.files - The rows to send.
 * @param {Function} params.onClose - Closes the dialog.
 * @returns {object} The dialog.
 */
export const SendDialog = ({ files, onClose }) => {
  const sendable = useMemo(
    () => files.filter((file) => sendLibrary.isSendable(file)),
    [files],
  );
  const byId = useMemo(
    () => new Map(sendable.map((file) => [file.id, file])),
    [sendable],
  );

  const [destinations, setDestinations] = useState(null);
  const [loadError, setLoadError] = useState(null);
  const [chosen, setChosen] = useState([]);
  const [stems, setStems] = useState(() =>
    Object.fromEntries(
      sendable.map((file) => [
        file.id,
        sendLibrary.stemOf(sendLibrary.fileNameOf(file)),
      ]),
    ),
  );
  const [suggestions, setSuggestions] = useState({});
  const [suggesting, setSuggesting] = useState([]);
  const [suggestError, setSuggestError] = useState(null);
  const [mode, setMode] = useState(null);
  const [removeRow, setRemoveRow] = useState(null);
  const [again, setAgain] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState(null);
  const [answer, setAnswer] = useState(null);
  const [statuses, setStatuses] = useState({});
  const [watching, setWatching] = useState(0);

  useEffect(() => {
    let live = true;

    (async () => {
      try {
        const all = await sendLibrary.destinations();
        if (!live) return;
        setDestinations(all);
        // one destination is the one: ticked from the start
        if (all.length === 1) setChosen([all[0].name]);
      } catch (error) {
        if (live) setLoadError(errorMessage(error));
      }
    })();

    return () => {
      live = false;
    };
  }, []);

  const picked = useMemo(
    () => (destinations ?? []).filter((d) => chosen.includes(d.name)),
    [chosen, destinations],
  );
  const offers = sendLibrary.offersOf(picked);
  const effectiveMode = mode ?? offers.defaultMode;
  const effectiveRemoveRow = removeRow ?? offers.removeRow;
  const before = sendLibrary.sentBefore(sendable, chosen);
  const problems = offers.names
    ? sendable.filter((file) => sendLibrary.nameProblem(stems[file.id]))
    : [];

  // the sends this dialog made, watched until each has ended; again after a
  // retry. Their state is read from the server, so closing the dialog loses
  // nothing
  const tracked = useMemo(
    () => (answer?.queued ?? []).map((queued) => queued.sendId),
    [answer],
  );

  useEffect(() => {
    if (tracked.length === 0) return undefined;

    let live = true;
    let timer = null;

    const poll = async () => {
      try {
        const all = await sendLibrary.list();
        if (!live) return;
        const mine = new Set(tracked);
        const next = {};

        for (const status of all) {
          if (mine.has(status.id)) next[status.id] = status;
        }

        setStatuses((previous) => ({ ...previous, ...next }));

        const ended = tracked.every(
          (id) => next[id] && sendLibrary.isEnded(next[id].state),
        );

        if (!ended) timer = setTimeout(poll, sendLibrary.POLL_MS);
      } catch {
        if (live) timer = setTimeout(poll, sendLibrary.POLL_MS * 2);
      }
    };

    poll();

    return () => {
      live = false;
      if (timer) clearTimeout(timer);
    };
  }, [tracked, watching]);

  const submit = async () => {
    setSubmitting(true);
    setSubmitError(null);

    try {
      const items = sendable.map((file) => ({
        id: file.id,
        name: offers.names
          ? `${stems[file.id]}${sendLibrary.extensionOf(sendLibrary.fileNameOf(file))}`
          : undefined,
      }));

      setAnswer(
        await sendLibrary.send({
          again,
          destinations: chosen,
          items,
          mode: offers.modes.length > 1 ? effectiveMode : undefined,
          removeRow: effectiveRemoveRow,
        }),
      );
    } catch (error) {
      setSubmitError(errorMessage(error));
    } finally {
      setSubmitting(false);
    }
  };

  // names from the files' tags, filled into their fields; a file with no
  // usable tags keeps the name it has, and its hint says why
  const suggestFor = async (ids) => {
    setSuggesting((previous) => [...previous, ...ids]);
    setSuggestError(null);

    try {
      const found = await sendLibrary.suggest(ids);
      const named = found.filter((each) => each.name);

      setSuggestions((previous) => ({
        ...previous,
        ...Object.fromEntries(found.map((each) => [each.id, each])),
      }));
      setStems((previous) => ({
        ...previous,
        ...Object.fromEntries(
          named.map((each) => [each.id, sendLibrary.stemOf(each.name)]),
        ),
      }));
    } catch (error) {
      setSuggestError(errorMessage(error));
    } finally {
      setSuggesting((previous) => previous.filter((id) => !ids.includes(id)));
    }
  };

  const retry = async (id, changes) => {
    try {
      const status = await sendLibrary.retry(id, changes);
      setStatuses((previous) => ({ ...previous, [id]: status }));
      setWatching((count) => count + 1);
    } catch (error) {
      setSubmitError(errorMessage(error));
    }
  };

  const labelOf = (name) =>
    (destinations ?? []).find((d) => d.name === name)?.label ?? name;
  const nameOf = (id) => sendLibrary.fileNameOf(byId.get(id)) || id;

  const renderChoosing = () => {
    if (loadError) {
      return (
        <Message
          content={loadError}
          error
          header="The destinations could not be read"
        />
      );
    }

    if (!destinations) {
      return (
        <Loader
          active
          inline="centered"
        />
      );
    }

    if (destinations.length === 0) {
      return (
        <Message
          content="Add one under transfers.send in the configuration: a folder another program watches, for example."
          header="No destinations are configured"
          info
        />
      );
    }

    return (
      <>
        <div className="send-destinations">
          {destinations.map((destination) => (
            <DestinationChoice
              checked={chosen.includes(destination.name)}
              destination={destination}
              key={destination.name}
              onChange={(checked) =>
                setChosen((previous) =>
                  checked
                    ? [...previous, destination.name]
                    : previous.filter((name) => name !== destination.name),
                )
              }
            />
          ))}
        </div>
        {offers.names && sendable.length > 1 && (
          <div className="send-suggest-all">
            <Button
              basic
              content="Suggest all from tags"
              disabled={suggesting.length > 0}
              icon="tags"
              loading={suggesting.length === sendable.length}
              onClick={() => suggestFor(sendable.map((file) => file.id))}
              size="small"
              type="button"
            />
          </div>
        )}
        {suggestError && (
          <Message
            content={suggestError}
            header="Names could not be suggested"
            warning
          />
        )}
        <div className="send-files-heading">
          {offers.names ? 'Name at the destination' : 'Files'}
        </div>
        <ul className="send-files">
          {sendable.map((file) => (
            <NameRow
              file={file}
              key={file.id}
              onChange={(value) =>
                setStems((previous) => ({ ...previous, [file.id]: value }))
              }
              onRevert={() => {
                setStems((previous) => ({
                  ...previous,
                  [file.id]: sendLibrary.stemOf(sendLibrary.fileNameOf(file)),
                }));
                // the tags' note describes a name no longer in the field
                setSuggestions((previous) => ({
                  ...previous,
                  [file.id]: undefined,
                }));
              }}
              onSuggest={() => suggestFor([file.id])}
              sentBefore={before.has(file.id)}
              showName={offers.names}
              stem={stems[file.id]}
              suggesting={suggesting.includes(file.id)}
              suggestion={suggestions[file.id]}
            />
          ))}
        </ul>
        <div className="send-choices">
          {offers.modes.length > 1 && (
            <div className="send-mode">
              <Radio
                checked={effectiveMode === 'copy'}
                label="Copy: the download keeps its file"
                name="send-mode"
                onChange={() => setMode('copy')}
              />
              <Radio
                checked={effectiveMode === 'move'}
                label="Move: the download's file is removed once it has arrived"
                name="send-mode"
                onChange={() => setMode('move')}
              />
            </div>
          )}
          {picked.length > 0 && (
            <Checkbox
              checked={effectiveRemoveRow}
              label="Remove from the list once sent"
              onChange={(_, { checked }) => setRemoveRow(checked)}
            />
          )}
          {before.size > 0 && (
            <Checkbox
              checked={again}
              label={`Send again what was sent before (${before.size})`}
              onChange={(_, { checked }) => setAgain(checked)}
            />
          )}
        </div>
      </>
    );
  };

  const renderSends = () => (
    <>
      <Table
        className="send-progress"
        compact
        unstackable
      >
        <Table.Body>
          {answer.queued.map(({ destination, id, sendId }) => {
            const status = statuses[sendId] ?? { state: 'queued' };
            const look = STATE_ICONS[status.state] ?? STATE_ICONS.queued;
            const exists =
              status.state === 'refused' && status.code === sendLibrary.EXISTS;

            return (
              <Table.Row key={sendId}>
                <Table.Cell>
                  <Icon
                    color={look.color}
                    loading={look.loading}
                    name={look.name}
                  />
                  {nameOf(id)}
                </Table.Cell>
                <Table.Cell>{labelOf(destination)}</Table.Cell>
                <Table.Cell className="send-state">
                  {sendLibrary.describeSend(status)}
                  {exists && (
                    <ExistsActions
                      canReplace={
                        (destinations ?? []).find((d) => d.name === destination)
                          ?.capabilities?.replace === true
                      }
                      extension={sendLibrary.extensionOf(status.name ?? '')}
                      onRetry={(changes) => retry(sendId, changes)}
                      send={status}
                    />
                  )}
                  {status.state === 'failed' && (
                    <Button
                      content="Retry"
                      icon="redo"
                      onClick={() => retry(sendId, {})}
                      size="mini"
                    />
                  )}
                </Table.Cell>
              </Table.Row>
            );
          })}
          {answer.refused.map(({ destination, id, reason }) => (
            <Table.Row key={`${id}-${destination}`}>
              <Table.Cell>
                <Icon
                  color="orange"
                  name="ban"
                />
                {nameOf(id)}
              </Table.Cell>
              <Table.Cell>{labelOf(destination)}</Table.Cell>
              <Table.Cell className="send-state">{`Not sent: ${reason}`}</Table.Cell>
            </Table.Row>
          ))}
        </Table.Body>
      </Table>
      <p className="send-note">
        The files go on the server: this can be closed at any time.
      </p>
    </>
  );

  return (
    <Modal
      className="send-dialog"
      onClose={onClose}
      open
      size="small"
    >
      <Modal.Header>
        Send
        <span className="send-header-count">
          {sendable.length === 1 ? '1 file' : `${sendable.length} files`}
        </span>
      </Modal.Header>
      <Modal.Content scrolling>
        {sendable.length < files.length && !answer && (
          <p className="send-why">
            {`${files.length - sendable.length} of the ${files.length} cannot be sent: only finished audio downloads whose file is still there can.`}
          </p>
        )}
        {submitError && (
          <Message
            content={submitError}
            error
            header="Not sent"
          />
        )}
        {answer ? renderSends() : renderChoosing()}
      </Modal.Content>
      <Modal.Actions>
        {answer ? (
          <Button onClick={onClose}>Close</Button>
        ) : (
          <>
            <Button onClick={onClose}>Cancel</Button>
            <Button
              className="send-submit"
              content={
                sendable.length === 1 ? 'Send' : `Send ${sendable.length}`
              }
              disabled={
                submitting ||
                chosen.length === 0 ||
                sendable.length === 0 ||
                problems.length > 0
              }
              icon="paper plane"
              loading={submitting}
              onClick={submit}
              primary
            />
          </>
        )}
      </Modal.Actions>
    </Modal>
  );
};

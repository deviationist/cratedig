import * as conversion from '../../lib/conversion';
import * as watch from '../../lib/conversionWatch';
import {
  canShowInFinder,
  conversionsEndedNote,
  inMacApp,
  listenForFilesToConvert,
  showInFinder,
} from '../../lib/desktopApp';
import { toast } from '../../lib/toast';
import { getFileName } from '../../lib/util';
import { ConvertDialog } from './Conversion';
import React, { useEffect, useState } from 'react';
import { Button, Icon, Modal, Progress } from 'semantic-ui-react';

// the Convert page, while it is open: files dropped or chosen go on its list,
// to be added to one by one, rather than straight into the dialog
let collector = null;

/**
 * Takes the files the app hands over, while the caller is there, instead of
 * opening the Convert dialog with them. Returns what lets go again.
 * @param {Function} handler - Called with the registered files.
 * @returns {Function} What stops collecting.
 */
export const collectFiles = (handler) => {
  collector = handler;

  return () => {
    if (collector === handler) collector = null;
  };
};

/**
 * The batch being converted, as the shared watcher last read it.
 * @returns {object|null} The batch: ids, files, ended.
 */
export const useBatch = () => {
  const [batch, setBatch] = useState(watch.currentBatch());

  useEffect(() => watch.subscribe(setBatch), []);

  return batch;
};

/**
 * Sends a batch's conversions to the server's queue and watches them.
 * @param {object[]} responses - The server's answers to the dialog's requests.
 * @returns {string[]} The files queued.
 */
export const sentFrom = (responses) => {
  const queued = responses.flatMap((response) => response?.queued ?? []);
  const refused = responses.flatMap((response) => response?.refused ?? []);

  if (refused.length > 0) {
    toast.warning(conversion.describeRequests(responses).message);
  }

  watch.watchBatch(queued);
  return queued;
};

/**
 * One file's line: its name, where its conversion stands with a bar while it
 * converts, the reason where it failed, and Show in Finder for the copy.
 * @param {object} params
 * @param {object} params.file - The server's file, with its `conversion`.
 * @returns {object} The line.
 */
export const ProgressRow = ({ file }) => {
  const status = file.conversion;
  const shown = conversion.describeStatus({ status });
  const done = status?.state === 'done' && status.output;
  const converting = status?.state === 'converting';

  return (
    <li className="conversion-progress-row">
      <Icon
        color={shown.color}
        loading={shown.loading}
        name={shown.icon}
      />
      <div className="conversion-progress-text">
        <div
          className="conversion-name"
          title={file.path}
        >
          {done ? getFileName(status.output) : file.name}
        </div>
        {converting && typeof status.progress === 'number' ? (
          <Progress
            className="conversion-file-bar"
            percent={Math.round(status.progress * 100)}
            size="tiny"
          />
        ) : (
          <div
            className={
              status?.state === 'failed'
                ? 'conversion-progress-state conversion-progress-failed'
                : 'conversion-progress-state'
            }
            title={shown.tip}
          >
            {shown.tip}
          </div>
        )}
      </div>
      {done && canShowInFinder() && (
        <Button
          basic
          className="conversion-progress-finder"
          content="Show in Finder"
          onClick={() => showInFinder(status.output)}
          size="mini"
          type="button"
        />
      )}
    </li>
  );
};

/**
 * The overall bar's colour: blue while converting, then green, or orange
 * where a file failed.
 * @param {object} params
 * @param {boolean} params.ended - Whether every file has ended.
 * @param {number} params.failed - How many failed.
 * @returns {string} The colour.
 */
const batchColour = ({ ended, failed }) => {
  if (!ended) return 'blue';
  return failed > 0 ? 'orange' : 'green';
};

/**
 * A batch's overall line: "Converting 3 of 10", and a bar for the whole.
 * @param {object} params
 * @param {object[]} params.files - The batch's files.
 * @param {boolean} params.ended - Whether every one has ended.
 * @returns {object} The line.
 */
export const BatchProgress = ({ ended, files }) => {
  const summary = conversion.batchSummary(files);

  return (
    <div className="conversion-batch">
      <div className="conversion-batch-words">
        {conversion.describeBatch(summary)}
      </div>
      <Progress
        className="conversion-batch-bar"
        color={batchColour({ ended, failed: summary.failed })}
        percent={Math.round(summary.part * 100)}
        size="small"
      />
    </div>
  );
};

/**
 * Files that are not downloads, converted in the Mac app
 * (docs/audio-conversion.md, "Files that are not downloads"): the drop target
 * while files are dragged over the window, the Convert dialog with what was
 * dropped or chosen (on the Convert page, its list takes them instead), and
 * the batch's progress until it is closed. However it is closed, the batch is
 * watched until it ends, and then the app notifies and the page says so.
 * Nothing outside the Mac app.
 * @param {object} params
 * @param {object} [params.options] - The server's options, for the dialog.
 * @returns {object} The drop target and the dialogs, while there are any.
 */
const ConvertFiles = ({ options }) => {
  const [over, setOver] = useState(false);
  const [rows, setRows] = useState(null);
  const [showing, setShowing] = useState(false);
  const batch = useBatch();

  useEffect(() => {
    if (!inMacApp()) return undefined;

    const stopListening = listenForFilesToConvert({
      onFiles: ({ files, refused }) => {
        setOver(false);

        if (refused.length > 0) {
          toast.warning(conversion.describeRefusedPaths(refused));
        }

        if (files.length > 0 && collector) {
          collector(files);
        } else if (files.length > 0) {
          setRows(conversion.rowsOfFiles(files));
        }
      },
      onOver: setOver,
    });

    // the app's own notification ("4 files converted") says it while the
    // window is not in focus, in place of the toast (lib/toast)
    const stopEnding = watch.onEnded((summary) => {
      const words = conversion.describeBatch(summary);
      const said = { notification: conversionsEndedNote(summary) };

      if (summary.failed > 0) toast.warning(words, said);
      else toast.success(words, said);
    });

    return () => {
      stopListening();
      stopEnding();
    };
  }, []);

  const onSent = (responses) => {
    setRows(null);
    setShowing(sentFrom(responses).length > 0);
  };

  return (
    <>
      {over && (
        <div
          aria-hidden="true"
          className="conversion-drop-target"
        >
          <div className="conversion-drop-words">
            <Icon
              name="exchange"
              size="big"
            />
            <div>Drop to convert</div>
            <div className="conversion-drop-note">The originals are kept</div>
          </div>
        </div>
      )}
      {rows && (
        <ConvertDialog
          files={rows}
          onClose={() => setRows(null)}
          onSent={onSent}
          options={options}
          standalone
        />
      )}
      {showing && batch && (
        <Modal
          className="conversion-dialog conversion-progress"
          onClose={() => setShowing(false)}
          open
          size="small"
        >
          <Modal.Header>
            {batch.ended ? 'Converted' : 'Converting'}
            <span className="conversion-header-count">
              {batch.ids.length === 1 ? '1 file' : `${batch.ids.length} files`}
            </span>
          </Modal.Header>
          <Modal.Content>
            <BatchProgress
              ended={batch.ended}
              files={batch.files}
            />
            <ul className="conversion-progress-list">
              {batch.files.map((file) => (
                <ProgressRow
                  file={file}
                  key={file.id}
                />
              ))}
            </ul>
          </Modal.Content>
          <Modal.Actions>
            <Button
              content={batch.ended ? 'Done' : 'Close'}
              onClick={() => setShowing(false)}
              primary={batch.ended}
            />
          </Modal.Actions>
        </Modal>
      )}
    </>
  );
};

export default ConvertFiles;

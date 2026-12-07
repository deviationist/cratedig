import * as conversion from '../../lib/conversion';
import * as watch from '../../lib/conversionWatch';
import {
  conversionsEndedNote,
  listenForDroppedFiles,
  listenForFilesToConvert,
  offers,
  shellWords,
  showInFinder,
  takesFilesToConvert,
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
 * How long a bar stays full before the end state replaces it. Display only:
 * the conversion, the batch's end, its toast and its notification are not
 * held.
 */
export const HOLD_MS = 1_000;

/**
 * Tells whether a value has just changed in a way that is held for a moment:
 * true for `HOLD_MS` after `starts(previous, next)` says so.
 * @param {*} value - What is watched.
 * @param {Function} starts - Given the previous and the new value, whether to hold.
 * @returns {boolean} Whether it is held now.
 */
export const useHold = (value, starts) => {
  const [previous, setPrevious] = useState(value);
  const [holding, setHolding] = useState(false);

  // adjusted while rendering, so the end state is never drawn first
  if (previous !== value) {
    setPrevious(value);
    if (starts(previous, value)) setHolding(true);
  }

  useEffect(() => {
    if (!holding) return undefined;

    const timer = setTimeout(() => setHolding(false), HOLD_MS);
    return () => clearTimeout(timer);
  }, [holding]);

  return holding;
};

const isWaiting = (state) => state === 'queued' || state === 'converting';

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
 * A Show in Finder (or Show in folder) button for one file. Where the server
 * says the file is gone (`exists` is false), the button is off and says why on
 * hover; it never opens the file manager on a missing path.
 * @param {object} params
 * @param {boolean} [params.exists] - Whether the file is still there; unknown counts as there.
 * @param {string} params.path - The file's path.
 * @param {string} params.words - The button's words.
 * @param {string} [params.icon] - Its icon.
 * @param {string} [params.tip] - What hovering says while the file is there; its path by default.
 * @returns {object} The button.
 */
const FinderButton = ({
  exists,
  icon = 'folder open outline',
  path,
  tip,
  words,
}) => {
  const gone = exists === false;

  return (
    <Button
      className="conversion-progress-finder"
      content={words}
      disabled={gone}
      icon={icon}
      onClick={() => {
        if (!gone) showInFinder(path);
      }}
      title={gone ? 'This file was moved or deleted' : tip ?? path}
      type="button"
    />
  );
};

/**
 * A file's size and its copy's, under its line: the copy's is an estimate
 * ("about 9.8 MB") until it is made, and its real size after. A copy that
 * will not be made (the file was left, refused or failed) shows none.
 * @param {object} params
 * @param {number} [params.known] - The file's size as it was registered, for
 * while its conversion has not read it yet.
 * @param {object} [params.status] - Where its conversion stands.
 * @returns {object|null} The sizes, or nothing where no size is known.
 */
const FileSizes = ({ known, status }) => {
  const source = conversion.sourceSizeWords(status?.source, known);

  if (!source) return null;

  const copy =
    isWaiting(status?.state) || status?.state === 'done'
      ? conversion.copySizeOf(status)
      : null;

  return (
    <div className="conversion-progress-state conversion-progress-sizes">
      {source}
      {copy && (
        <>
          <Icon
            aria-label="becomes"
            className="conversion-arrow"
            name="long arrow alternate right"
          />
          {copy.words}
        </>
      )}
    </div>
  );
};

/**
 * One file's line: its name, where its conversion stands with a bar while it
 * converts, the reason where it failed, and Show in Finder (or folder) for the
 * copy. Under it, the sizes: the source's, then the copy's, an estimate
 * ("about 9.8 MB") until the copy is made and its real size after.
 * A file that has just finished keeps its full bar for `HOLD_MS` before the
 * line shows it done; a failure shows at once.
 * @param {object} params
 * @param {object} params.file - The server's file, with its `conversion`.
 * @param {boolean} [params.timing] - Whether to show when it ended and how long it took.
 * @returns {object} The line.
 */
export const ProgressRow = ({ file, timing = false }) => {
  const holding = useHold(
    file.conversion?.state,
    (was, now) => isWaiting(was) && now === 'done',
  );
  const status = holding
    ? { ...file.conversion, progress: 1, state: 'converting' }
    : file.conversion;
  const when = timing ? conversion.describeTiming(file.conversion) : null;
  const shown = conversion.describeStatus({ status });
  const done = status?.state === 'done' && status.output;
  const converting = status?.state === 'converting';
  const words = shellWords();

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
        <FileSizes
          known={file.size}
          status={status}
        />
        {when && (
          <div
            className="conversion-progress-state conversion-progress-timing"
            title={when.title}
          >
            {when.text}
          </div>
        )}
      </div>
      {done && offers('showInFinder') && (
        <Button.Group
          basic
          className="conversion-progress-actions"
          size="small"
        >
          <FinderButton
            exists={file.copyExists}
            path={status.output}
            tip={
              timing && file.path
                ? `Show the copy ${words.inFileManager}: ${status.output}`
                : undefined
            }
            words={timing && file.path ? 'Copy' : words.showFile}
          />
          {timing && file.path && (
            <FinderButton
              exists={file.originalExists}
              icon="file audio outline"
              path={file.path}
              tip={`Show the original ${words.inFileManager}: ${file.path}`}
              words="Original"
            />
          )}
        </Button.Group>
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
  // a batch that ended without a failure keeps its full bar for a moment
  const holding = useHold(
    ended ? 'ended' : 'running',
    (was, now) => was === 'running' && now === 'ended' && summary.failed === 0,
  );
  const shown = holding
    ? { ...summary, ended: summary.total - 1, part: 1 }
    : summary;

  return (
    <div className="conversion-batch">
      <div className="conversion-batch-words">
        {conversion.describeBatch(shown)}
      </div>
      <Progress
        className="conversion-batch-bar"
        color={batchColour({
          ended: ended && !holding,
          failed: summary.failed,
        })}
        percent={Math.round(shown.part * 100)}
        size="small"
      />
    </div>
  );
};

/**
 * Files that are not downloads, converted in a desktop app
 * (docs/audio-conversion.md, "Files that are not downloads"): the drop target
 * while files are dragged over the window, the Convert dialog with what was
 * dropped or chosen (on the Convert page, its list takes them instead), and
 * the batch's progress until it is closed. However it is closed, the batch is
 * watched until it ends, and then the app notifies and the page says so.
 * Nothing outside an app that takes files to convert. Where the page takes
 * drops itself (the Windows app), it drives the drop target too, while the
 * server converts such files.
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
    if (!takesFilesToConvert()) return undefined;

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

  // files dropped on the window, where the page takes the drop itself and the
  // app reads the paths (lib/desktopApp): only while the server converts them
  const takesDrops = conversion.convertsFiles(options);
  useEffect(
    () => (takesDrops ? listenForDroppedFiles({ onOver: setOver }) : undefined),
    [takesDrops],
  );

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

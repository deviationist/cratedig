import * as conversion from '../../lib/conversion';
import {
  canShowInFinder,
  inMacApp,
  listenForFilesToConvert,
  showInFinder,
} from '../../lib/desktopApp';
import { getFileName } from '../../lib/util';
import { ConvertDialog } from './Conversion';
import React, { useEffect, useState } from 'react';
import { toast } from 'react-toastify';
import { Button, Icon, Modal } from 'semantic-ui-react';

const POLL_MS = 1_000;
const POLL_AGAIN_MS = 3_000;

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
 * One file's line in the progress list: its name, where its conversion
 * stands, and Show in Finder for the copy once it is made.
 * @param {object} params
 * @param {object} params.file - The server's file, with its `conversion`.
 * @returns {object} The line.
 */
export const ProgressRow = ({ file }) => {
  const status = file.conversion;
  const shown = conversion.describeStatus({ status });
  const done = status?.state === 'done' && status.output;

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
        <div className="conversion-progress-state">{shown.tip}</div>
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
 * Files that are not downloads, converted in the Mac app
 * (docs/audio-conversion.md, "Files that are not downloads"): the drop target
 * while files are dragged over the window, the Convert dialog with what was
 * dropped or chosen, and then each file's progress, until it is closed. The
 * conversions go on if it is closed first. Nothing outside the Mac app.
 * @param {object} params
 * @param {object} [params.options] - The server's options, for the dialog.
 * @returns {object} The drop target and the dialogs, while there are any.
 */
const ConvertFiles = ({ options }) => {
  const [over, setOver] = useState(false);
  const [rows, setRows] = useState(null);
  const [sent, setSent] = useState(null);
  const [progress, setProgress] = useState([]);

  useEffect(() => {
    if (!inMacApp()) return undefined;

    return listenForFilesToConvert({
      onFiles: ({ files, refused }) => {
        setOver(false);

        if (refused.length > 0) {
          toast.warning(conversion.describeRefusedPaths(refused));
        }

        if (files.length > 0 && collector) {
          collector(files);
        } else if (files.length > 0) {
          setSent(null);
          setRows(conversion.rowsOfFiles(files));
        }
      },
      onOver: setOver,
    });
  }, []);

  // each file's progress, asked again until every one has ended
  useEffect(() => {
    if (!sent) return undefined;

    let live = true;
    let timer;

    const poll = async () => {
      try {
        const all = await conversion.registeredFiles();
        if (!live) return;

        const mine = all.filter((file) => sent.includes(file.id));
        setProgress(mine);

        if (!conversion.allEnded(mine)) timer = setTimeout(poll, POLL_MS);
      } catch {
        if (live) timer = setTimeout(poll, POLL_AGAIN_MS);
      }
    };

    poll();

    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [sent]);

  const onSent = (responses) => {
    const queued = responses.flatMap((response) => response?.queued ?? []);
    const refused = responses.flatMap((response) => response?.refused ?? []);

    if (refused.length > 0) {
      toast.warning(conversion.describeRequests(responses).message);
    }

    setRows(null);
    setProgress([]);
    setSent(queued.length > 0 ? queued : null);
  };

  const ended = conversion.allEnded(progress) && progress.length > 0;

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
      {sent && (
        <Modal
          className="conversion-dialog conversion-progress"
          onClose={() => setSent(null)}
          open
          size="small"
        >
          <Modal.Header>
            {ended ? 'Converted' : 'Converting'}
            <span className="conversion-header-count">
              {sent.length === 1 ? '1 file' : `${sent.length} files`}
            </span>
          </Modal.Header>
          <Modal.Content>
            <ul className="conversion-progress-list">
              {progress.map((file) => (
                <ProgressRow
                  file={file}
                  key={file.id}
                />
              ))}
            </ul>
          </Modal.Content>
          <Modal.Actions>
            <Button
              content={ended ? 'Done' : 'Close'}
              onClick={() => setSent(null)}
              primary={ended}
            />
          </Modal.Actions>
        </Modal>
      )}
    </>
  );
};

export default ConvertFiles;

import { urlBase } from '../../config';
import * as conversion from '../../lib/conversion';
import {
  chooseFilesToConvert,
  inDesktopApp,
  offers,
  shellWords,
  takesFilesToConvert,
} from '../../lib/desktopApp';
import { errorMessage } from '../../lib/errors';
import { toast } from '../../lib/toast';
import { ConvertDialog } from './Conversion';
import {
  BatchProgress,
  collectFiles,
  ProgressRow,
  sentFrom,
  useBatch,
} from './ConvertFiles';
import React, { useEffect, useState } from 'react';
import { useHistory } from 'react-router-dom';
import {
  Button,
  Header,
  Icon,
  Menu,
  Message,
  Segment,
} from 'semantic-ui-react';

const POLL_MS = 2_000;

const TABS = [
  { icon: 'exchange', key: 'files', title: 'Convert' },
  { icon: 'history', key: 'history', title: 'History' },
];

/**
 * The files on the list, with those just added at the end: a file added
 * again stays where it was, once.
 * @param {object[]} list - The files on the list: id, path, name.
 * @param {object[]} added - The files added.
 * @returns {object[]} The list.
 */
export const addToList = (list, added) => {
  const known = new Set(list.map((file) => file.id));

  return [...list, ...added.filter((file) => !known.has(file.id))];
};

/**
 * Convert's first tab: the place to drop or choose files, the list they
 * gather on, and the batch converting now.
 * @param {object} params
 * @param {object} [params.options] - The server's options.
 * @returns {object} The tab.
 */
const FilesTab = ({ options }) => {
  const [list, setList] = useState([]);
  const [converting, setConverting] = useState(null);
  const batch = useBatch();

  useEffect(
    () =>
      collectFiles((files) =>
        setList((previous) => addToList(previous, files)),
      ),
    [],
  );

  const onSent = (responses) => {
    sentFrom(responses);
    setConverting(null);
    setList([]);
  };

  return (
    <>
      <Segment
        className="convert-drop-zone"
        placeholder
        raised
      >
        <Header icon>
          <Icon name="exchange" />
          Drop audio files or folders here
          <Header.Subheader>
            Or anywhere on the window, as many times as you like: each adds to
            the list below. The originals are kept.
          </Header.Subheader>
        </Header>
        {offers('chooseFiles') && (
          <Button
            content="Choose Files…"
            icon="folder open"
            onClick={() => chooseFilesToConvert()}
            primary={list.length === 0}
          />
        )}
      </Segment>
      {list.length > 0 && (
        <Segment
          className="convert-list"
          raised
        >
          <div className="convert-list-head">
            <Header as="h4">
              {list.length === 1
                ? '1 file to convert'
                : `${list.length} files to convert`}
            </Header>
          </div>
          <ul className="conversion-progress-list">
            {list.map((file) => (
              <li
                className="conversion-progress-row"
                key={file.id}
              >
                <Icon name="file audio outline" />
                <div className="conversion-progress-text">
                  <div
                    className="conversion-name"
                    title={file.path}
                  >
                    {file.name}
                  </div>
                  <div className="conversion-progress-state">{file.path}</div>
                </div>
                {conversion.sizeWords(file.size) && (
                  <span className="conversion-progress-state convert-list-size">
                    {conversion.sizeWords(file.size)}
                  </span>
                )}
                <Button
                  aria-label={`Remove ${file.name} from the list`}
                  basic
                  icon="x"
                  onClick={() =>
                    setList((previous) =>
                      previous.filter((each) => each.id !== file.id),
                    )
                  }
                  size="mini"
                  title="Remove from the list"
                />
              </li>
            ))}
          </ul>
        </Segment>
      )}
      {batch && (
        <Segment
          className="convert-batch"
          raised
        >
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
        </Segment>
      )}
      {list.length > 0 && (
        <div
          className="convert-actions"
          role="toolbar"
        >
          <Button
            basic
            content="Clear"
            onClick={() => setList([])}
          />
          <Button
            content={
              list.length === 1
                ? 'Convert 1 file…'
                : `Convert ${list.length} files…`
            }
            icon="exchange"
            onClick={() => setConverting(conversion.rowsOfFiles(list))}
            primary
          />
        </div>
      )}
      {converting && (
        <ConvertDialog
          files={converting}
          onClose={() => setConverting(null)}
          onSent={onSent}
          options={options}
          standalone
        />
      )}
    </>
  );
};

/**
 * Convert's History tab: every file converted since the app started, each
 * with where it went and Show in Finder, until cleared. Clearing forgets
 * those that have ended; their copies stay where they are.
 * @returns {object} The tab.
 */
const HistoryTab = () => {
  const [files, setFiles] = useState(null);
  const [clearing, setClearing] = useState(false);

  const read = async () => {
    const all = await conversion.registeredFiles();
    setFiles(all.filter((file) => file.conversion));
  };

  useEffect(() => {
    let live = true;
    let timer;

    const poll = async () => {
      try {
        const all = await conversion.registeredFiles();
        if (live) setFiles(all.filter((file) => file.conversion));
      } catch {
        // asked again at the next turn
      }

      if (live) timer = setTimeout(poll, POLL_MS);
    };

    poll();

    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, []);

  const clear = async () => {
    setClearing(true);

    try {
      await conversion.clearRegisteredFiles();
      await read();
    } catch (error) {
      toast.error(errorMessage(error));
    } finally {
      setClearing(false);
    }
  };

  if (files === null) return null;

  if (files.length === 0) {
    return (
      <Segment
        className="convert-history-empty"
        placeholder
        raised
      >
        <Header icon>
          <Icon name="history" />
          Nothing converted yet
          <Header.Subheader>
            {`Files converted from ${shellWords().computer} show here until the app quits, or until you clear them.`}
          </Header.Subheader>
        </Header>
      </Segment>
    );
  }

  return (
    <Segment raised>
      <div className="convert-list-head">
        <Header as="h4">Converted since the app started</Header>
        <Button
          basic
          content="Clear History"
          disabled={clearing}
          icon="trash alternate outline"
          loading={clearing}
          onClick={clear}
          size="small"
          title="Take every finished conversion off this list; the copies and the originals stay where they are. One still converting stays until it ends."
        />
      </div>
      <ul className="conversion-progress-list">
        {files.map((file) => (
          <ProgressRow
            file={file}
            key={file.id}
            timing
          />
        ))}
      </ul>
    </Segment>
  );
};

/**
 * Convert, in the menu: files on the computer that are not downloads
 * (docs/audio-conversion.md, "Files that are not downloads"), in two tabs:
 * Convert, to gather files and convert them, with the batch running now; and
 * History, what was converted since the app started, clearable.
 * @param {object} params
 * @param {object} [params.options] - The server's options.
 * @param {object} [params.match] - The route, whose `tab` names the tab.
 * @returns {object} The page.
 */
const ConvertPage = ({ match, options }) => {
  const history = useHistory();
  const tab = TABS.some(({ key }) => key === match?.params?.tab)
    ? match.params.tab
    : 'files';
  const offered = takesFilesToConvert() && conversion.convertsFiles(options);

  if (!offered) {
    return (
      <div className="convert-page">
        <Message info>
          {inDesktopApp()
            ? 'Converting files needs conversion turned on, in Settings, under Conversion.'
            : 'Converting files from this computer works in the cratedig app.'}
        </Message>
      </div>
    );
  }

  return (
    <div className="convert-page">
      <Menu
        className="convert-tabs"
        pointing
        secondary
      >
        {TABS.map(({ icon, key, title }) => (
          <Menu.Item
            active={tab === key}
            key={key}
            onClick={() =>
              history.push(
                key === 'files'
                  ? `${urlBase}/convert`
                  : `${urlBase}/convert/${key}`,
              )
            }
          >
            <Icon name={icon} />
            {title}
          </Menu.Item>
        ))}
      </Menu>
      {tab === 'history' ? <HistoryTab /> : <FilesTab options={options} />}
    </div>
  );
};

export default ConvertPage;

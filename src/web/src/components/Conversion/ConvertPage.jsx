import * as conversion from '../../lib/conversion';
import { chooseFilesToConvert, inMacApp } from '../../lib/desktopApp';
import { ConvertDialog } from './Conversion';
import { collectFiles, ProgressRow } from './ConvertFiles';
import React, { useEffect, useState } from 'react';
import { toast } from 'react-toastify';
import { Button, Header, Icon, Message, Segment } from 'semantic-ui-react';

const POLL_MS = 2_000;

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
 * Convert, in the menu: files on the Mac that are not downloads
 * (docs/audio-conversion.md, "Files that are not downloads"). Files dropped
 * anywhere on the window, or chosen, while it is open go on its list, added
 * to one at a time or many at once, each removable, until Convert opens the
 * dialog with all of them. Below, what was converted since the app started,
 * each with Show in Finder.
 * @param {object} params
 * @param {object} [params.options] - The server's options.
 * @returns {object} The page.
 */
const ConvertPage = ({ options }) => {
  const [list, setList] = useState([]);
  const [converting, setConverting] = useState(null);
  const [done, setDone] = useState([]);
  const offered = inMacApp() && conversion.convertsFiles(options);

  useEffect(
    () =>
      offered
        ? collectFiles((files) =>
            setList((previous) => addToList(previous, files)),
          )
        : undefined,
    [offered],
  );

  // the server's list, asked again while the page is open: a conversion sent
  // from the dialog shows up here, and its progress with it
  useEffect(() => {
    if (!offered) return undefined;

    let live = true;
    let timer;

    const poll = async () => {
      try {
        const all = await conversion.registeredFiles();
        if (live) setDone(all.filter((file) => file.conversion));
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
  }, [offered]);

  if (!offered) {
    return (
      <Message info>
        {inMacApp()
          ? 'Converting files needs conversion turned on, in Settings, under Conversion.'
          : 'Converting files from this computer works in the cratedig Mac app.'}
      </Message>
    );
  }

  const onSent = (responses) => {
    const refused = responses.flatMap((response) => response?.refused ?? []);

    if (refused.length > 0) {
      toast.warning(conversion.describeRequests(responses).message);
    }

    setConverting(null);
    setList([]);
  };

  return (
    <div className="convert-page">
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
        <Button
          content="Choose Files…"
          icon="folder open"
          onClick={() => chooseFilesToConvert()}
          primary={list.length === 0}
        />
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
            <Button
              basic
              content="Clear"
              onClick={() => setList([])}
              size="small"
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
              size="small"
            />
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
      {done.length > 0 && (
        <Segment raised>
          <Header as="h4">Converted since the app started</Header>
          <ul className="conversion-progress-list">
            {done.map((file) => (
              <ProgressRow
                file={file}
                key={file.id}
              />
            ))}
          </ul>
        </Segment>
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
    </div>
  );
};

export default ConvertPage;

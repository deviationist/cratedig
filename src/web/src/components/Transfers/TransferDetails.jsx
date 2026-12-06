import { copyBlocks, historyBlocks } from '../../lib/conversionHistory';
import * as desktopApp from '../../lib/desktopApp';
import { toast } from '../../lib/toast';
import {
  bpmDescription,
  describeRetrievalError,
  retrieveCopy,
} from '../../lib/transfers';
import { formatBytes } from '../../lib/util';
import { Timestamp } from '../Shared';
import React, { useState } from 'react';
import { Button, Table } from 'semantic-ui-react';

// Regex patterns for field name formatting
const UPPERCASE_PATTERN = /([A-Z])/gu;
const FIRST_CHAR_PATTERN = /^./u;
const DURATION_PATTERN = /^\d{2}:\d{2}:\d{2}/u;

// Convert camelCase to Title Case with spaces
const formatFieldName = (fieldName) => {
  return fieldName
    .replaceAll(UPPERCASE_PATTERN, ' $1')
    .replace(FIRST_CHAR_PATTERN, (string) => string.toUpperCase())
    .trim();
};

// Format value based on field type
const formatValue = (key, value) => {
  if (value === null || value === undefined) {
    return 'N/A';
  }

  const lowerKey = key.toLowerCase();

  // Format datetime fields
  if (
    (lowerKey.includes('at') || lowerKey.includes('time')) &&
    typeof value === 'string' &&
    value.includes(':')
  ) {
    // Check if it's a duration (HH:MM:SS format)
    if (DURATION_PATTERN.test(value)) {
      return value;
    }

    // Otherwise it's a datetime
    return (
      <Timestamp
        at={value}
        variant="full"
      />
    );
  }

  // Format byte-related fields
  if (lowerKey.includes('bytes') || key === 'size') {
    return formatBytes(value);
  }

  // Format speed
  if (lowerKey.includes('speed')) {
    return `${formatBytes(value)}/s`;
  }

  // Format percentage
  if (lowerKey.includes('percent')) {
    if (typeof value === 'number') {
      return `${value.toFixed(2)}%`;
    }

    return String(value);
  }

  return String(value);
};

// labels and values, as a definition list
const Rows = ({ rows }) => (
  <dl>
    {rows.map(([label, value]) => (
      <React.Fragment key={label}>
        <dt>{label}</dt>
        <dd>{value}</dd>
      </React.Fragment>
    ))}
  </dl>
);

/**
 * A download's conversion history: what was downloaded, then each conversion
 * that replaced its file, with what it was made for and the file it made. The
 * last is the file now.
 * @param {object} params
 * @param {object[]} params.blocks - The blocks, as `historyBlocks` gives them.
 * @returns {object} The history.
 */
const History = ({ blocks }) => (
  <section
    aria-label="Conversion history"
    className="transfer-history"
  >
    {blocks.map((block) => (
      <div
        className="transfer-history-step"
        key={block.key}
      >
        <div className="transfer-history-title">
          {block.title}
          {block.at && (
            <>
              {' on '}
              <Timestamp
                at={block.at}
                variant="full"
              />
            </>
          )}
          {block.now && (
            <span className="transfer-history-now">the file now</span>
          )}
        </div>
        <Rows rows={block.rows} />
      </div>
    ))}
  </section>
);

/**
 * What can be done with one copy: show it in its folder in the app, download
 * it in a browser where retrieval is on, or nothing where it is gone.
 * @param {object} params
 * @param {object} params.copy - The copy, as `copyBlocks` gives it.
 * @param {object} params.file - The transfer.
 * @param {boolean} [params.retrievalEnabled] - Whether files can be fetched to the browser.
 * @returns {object|null} The action, or nothing.
 */
const CopyAction = ({ copy, file, retrievalEnabled }) => {
  const [busy, setBusy] = useState(false);

  if (!copy.exists) {
    return <span className="transfer-history-gone">moved or deleted</span>;
  }

  if (desktopApp.offers('showInFinder')) {
    return (
      <Button
        basic
        compact
        content={desktopApp.shellWords().showFile}
        icon="folder open outline"
        onClick={() => desktopApp.showInFinder(copy.path)}
        size="mini"
      />
    );
  }

  if (!retrievalEnabled || copy.id === undefined || copy.id === null) {
    return null;
  }

  const download = async () => {
    try {
      setBusy(true);
      await retrieveCopy({
        copyId: copy.id,
        filename: copy.name,
        id: file.id,
        username: file.username,
      });
    } catch (error) {
      console.error(error);
      toast.error(describeRetrievalError(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Button
      basic
      compact
      content="Download"
      disabled={busy}
      icon="download"
      loading={busy}
      onClick={download}
      size="mini"
    />
  );
};

/**
 * A download's converted copies, kept beside it: one block each, with its
 * date, what it was made for, its file and readings, and what can be done
 * with it.
 * @param {object} params
 * @param {object[]} params.copies - The copies, as `copyBlocks` gives them.
 * @param {object} params.file - The transfer.
 * @param {boolean} [params.retrievalEnabled] - Whether files can be fetched to the browser.
 * @returns {object} The copies.
 */
const Copies = ({ copies, file, retrievalEnabled }) => (
  <section
    aria-label="Copies"
    className="transfer-history transfer-copies"
  >
    <div className="transfer-history-head">Copies</div>
    {copies.map((copy) => (
      <div
        className="transfer-history-step transfer-copy"
        key={copy.key}
      >
        <div className="transfer-history-title">
          Copy
          {copy.at && (
            <>
              {' made '}
              <Timestamp
                at={copy.at}
                variant="full"
              />
            </>
          )}
        </div>
        <Rows rows={copy.rows} />
        <div className="transfer-copy-action">
          <CopyAction
            copy={copy}
            file={file}
            retrievalEnabled={retrievalEnabled}
          />
        </div>
      </div>
    ))}
  </section>
);

const TransferDetails = ({ file, retrievalEnabled = false }) => {
  // Fields to display in the popup
  const fields = [
    'id',
    'username',
    'direction',
    'filename',
    // where the file actually is on the server. it is also what says why a
    // completed download has no download button: nothing was recorded to serve
    'localFilename',
    'size',
    'startOffset',
    'state',
    'requestedAt',
    'enqueuedAt',
    'startedAt',
    'endedAt',
    'bytesTransferred',
    'averageSpeed',
    'bytesRemaining',
    'elapsedTime',
    'percentComplete',
    'remainingTime',
    'attempts',
    'exception',
  ];

  // from the file's own tag, or the stored analysis where it has none: no row
  // for a file with neither
  const tempo = bpmDescription(file);

  // where a conversion replaced the file: none for a download never replaced
  const history = historyBlocks(file);

  // the copies kept beside it: none for a download never converted that way
  const copies = copyBlocks(file);

  return (
    <div className="transfer-details">
      <Table
        basic="very"
        compact
        size="small"
      >
        <Table.Body>
          {fields.map((field) => {
            const value = file[field];
            return (
              <Table.Row key={field}>
                <Table.Cell style={{ fontWeight: 'bold', paddingRight: '1em' }}>
                  {formatFieldName(field)}
                </Table.Cell>
                <Table.Cell>{formatValue(field, value)}</Table.Cell>
              </Table.Row>
            );
          })}
          {tempo && (
            <Table.Row>
              <Table.Cell style={{ fontWeight: 'bold', paddingRight: '1em' }}>
                Tempo
              </Table.Cell>
              <Table.Cell>{tempo}</Table.Cell>
            </Table.Row>
          )}
        </Table.Body>
      </Table>
      {history.length > 0 && <History blocks={history} />}
      {copies.length > 0 && (
        <Copies
          copies={copies}
          file={file}
          retrievalEnabled={retrievalEnabled}
        />
      )}
    </div>
  );
};

export default TransferDetails;

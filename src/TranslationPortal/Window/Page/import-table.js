'use strict';

// An import's comparison as one table (G31): a heading per group with its count, then each difference as "What changes |
// On this PC now | From the file". Every word arrives as data and is set as text, never split, so a name holding any
// character, an arrow included, reads as the user wrote it.
function renderImportTable(table, differences) {
  const groups = new Map();
  for (const difference of differences) {
    if (!groups.has(difference.group)) {
      groups.set(difference.group, []);
    }
    groups.get(difference.group).push(difference);
  }
  const head = document.createElement('thead');
  head.append(importTableRow(importTableColumns, 'th', 'col'));
  const bodies = [...groups].map(([group, rows]) => {
    const body = document.createElement('tbody');
    const heading = document.createElement('tr');
    heading.className = 'import-group';
    const cell = document.createElement('th');
    cell.scope = 'rowgroup';
    cell.colSpan = 3;
    cell.textContent = group + ' · ' + rows.length;
    heading.append(cell);
    body.append(heading);
    for (const row of rows) {
      body.append(importTableRow([row.label, row.before, row.after], 'td', 'row'));
    }
    return body;
  });
  table.replaceChildren(head, ...bodies);
}

const importTableColumns = ['What changes', 'On this PC now', 'From the file'];

function importTableRow(words, cellTag, firstScope) {
  const row = document.createElement('tr');
  row.append(...words.map((text, index) => {
    const cell = document.createElement(index === 0 ? 'th' : cellTag);
    if (cell.tagName === 'TH') {
      cell.scope = firstScope;
    } else {
      // A narrow dialog stacks a row's cells and names each value's column beside it.
      cell.dataset.column = importTableColumns[index];
    }
    cell.textContent = text;
    return cell;
  }));
  return row;
}

function importChangeCount(count) {
  return count === 1 ? '1 thing changes' : count + ' things change';
}

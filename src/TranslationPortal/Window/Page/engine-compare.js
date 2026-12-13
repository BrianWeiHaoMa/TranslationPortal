'use strict';

// Engines' Compare all: pressed, the list and the detail give way to one table with a row for every engine the host
// registered (its name and kind, cost, what leaves this PC, speed, languages and readiness, in its description's words and the
// page's one home of its state); pressed again, they return as they were, the focus staying on the button. Long words
// wrap; a table wider than the pane scrolls inside its own region, by keys as well as the pointer, so the page itself
// never scrolls sideways.
function makeEngineComparison(button, region, browser) {
  let shown = false;
  let view = null;
  let rendered = null;

  function element(tag, className, text) {
    const made = document.createElement(tag);
    if (className) made.className = className;
    if (text !== undefined) made.textContent = text;
    return made;
  }

  function render() {
    if (!shown || view === null) {
      return;
    }
    const rows = engineStates.list().map((engine) => [engine.name, engine.label, engine.isLocal, engine.rows?.cost ?? '',
      engine.rows?.privacy ?? '', engine.rows?.speed ?? '',
      engineLanguageList(view.profiles.languages, engine.languages), ...engineStates.word(engine.name)]);
    // Drawn again only when what it says changed, so a message keeps the table's scroll place.
    const key = JSON.stringify(rows);
    if (key === rendered) {
      return;
    }
    rendered = key;
    const table = element('table', 'engine-compare-table');
    const head = element('tr');
    for (const words of ['Engine', 'Cost', 'What leaves this PC', 'Speed', 'Languages', 'Readiness']) {
      const cell = element('th', '', words);
      cell.scope = 'col';
      head.append(cell);
    }
    table.append(element('thead'), element('tbody'));
    table.tHead.append(head);
    for (const [name, label, isLocal, cost, privacy, speed, languages, word, look] of rows) {
      const row = element('tr');
      row.id = name + '-engine-compared';
      const engine = element('th', 'engine-compare-name');
      engine.scope = 'row';
      engine.append(element('span', '', label), element('span', 'tag ' + (isLocal ? 'tag-local' : 'tag-cloud'), isLocal ? 'Local' : 'Cloud'));
      row.append(engine, ...[cost, privacy, speed, languages].map((words) => element('td', '', words)));
      const readiness = element('td');
      readiness.append(element('span', 'state ' + look, word));
      row.append(readiness);
      table.tBodies[0].append(row);
    }
    region.replaceChildren(table);
  }

  function show(next) {
    shown = next;
    button.setAttribute('aria-pressed', String(shown));
    browser.hidden = shown;
    region.hidden = !shown;
    render();
  }

  button.addEventListener('click', () => show(!shown));

  return {
    refresh(next) {
      view = next;
      render();
    },
    // A lead landing on `element` in the list or a detail leaves the table for it; gives back the table, for when the
    // lead cannot land there after all.
    leaveFor(element) {
      if (!shown || !browser.contains(element)) {
        return () => {};
      }
      show(false);
      return () => show(true);
    },
  };
}

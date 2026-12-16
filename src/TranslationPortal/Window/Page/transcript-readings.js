'use strict';

// Readings over the transcript's Japanese and Mandarin Chinese lines: hiragana over kanji and tone-marked pinyin over
// hanzi, shown as ruby while the user has Readings on (off at every load). The header's switch is offered only while a
// governing profile or a shown line uses either language. The host reads each text (read-transcript) and answers with
// its pieces (transcript-readings); the page asks only once a row is shown and acknowledged, since rows are watched
// after page.js builds, reveals and acknowledges them (G18). Display alone: a line's text is its row's text with the
// readings left out, and transcript-text.js, which says what Copy copies, reads entries, never the page. A reading that
// arrives for text no line shows any more (a revision, a removal, Readings turned off) is only kept for that text.
function makeTranscriptReadings({ transcript, postIntent, transcriptScroll }) {
  const readable = ['ja', 'zh'];
  const lineSelector = readable.map((code) => '.line[lang="' + code + '"]').join(', ');
  const button = document.createElement('button');
  button.type = 'button';
  button.className = 'btn btn-small btn-ghost transcript-readings';
  button.id = 'transcript-readings';
  button.setAttribute('role', 'switch');
  button.setAttribute('aria-checked', 'false');
  button.setAttribute('aria-label', 'Readings');
  button.title = 'Readings: furigana over Japanese, pinyin over Mandarin';
  const mark = document.createElement('span');
  mark.setAttribute('aria-hidden', 'true');
  mark.textContent = 'あ';
  button.append(mark);
  button.hidden = true;
  document.getElementById('copy-transcript').before(button);

  const pinnedRow = transcript.parentElement.querySelector('.transcript-pinned-row');
  let on = false;
  let profilesRead = false;
  // Pieces by language and text, the oldest let go past a bound; requests by intent id until answered, and the texts
  // whose readings are still to come.
  const known = new Map();
  const asked = new Map();
  const waiting = new Set();
  const waitingLines = new Map();
  // Texts the host refused since Readings last came on, so none is asked again in a loop.
  const refused = new Set();
  const keptTexts = 400;

  function key(language, text) {
    return language + '\n' + text;
  }

  // The line's own text: its text nodes and each ruby's base, never a reading.
  function lineText(line) {
    let text = '';
    for (const node of line.childNodes) {
      if (node.nodeName === 'RUBY') {
        for (const part of node.childNodes) if (part.nodeName !== 'RT') text += part.textContent;
      } else {
        text += node.textContent;
      }
    }
    return text;
  }

  function lines() {
    return [...transcript.querySelectorAll(lineSelector), ...(pinnedRow ? pinnedRow.querySelectorAll(lineSelector) : [])];
  }

  function show(line, text, pieces) {
    const parts = pieces.map(([piece, reading]) => {
      if (reading === null) return document.createTextNode(piece);
      const ruby = document.createElement('ruby');
      const rt = document.createElement('rt');
      rt.textContent = reading;
      ruby.append(piece, rt);
      return ruby;
    });
    line.replaceChildren(...parts);
    line.dataset.readings = key(line.lang, text);
  }

  // A selection over a line keeps its text until it is let go, so a delayed answer never takes away what the user holds.
  let heldBySelection = false;

  function selected(line) {
    const selection = document.getSelection();
    return Boolean(selection && !selection.isCollapsed && selection.rangeCount > 0 && selection.getRangeAt(0).intersectsNode(line));
  }

  function plain(line) {
    if (line.dataset.readings === undefined) return false;
    line.textContent = lineText(line);
    delete line.dataset.readings;
    return true;
  }

  // The line shows the readings known for its text, when any are and it does not already; true when that changed it.
  function showKnown(line) {
    const text = lineText(line);
    const lineKey = key(line.lang, text);
    const pieces = known.get(lineKey);
    // Text without a kanji or hanzi run keeps its line as it is.
    if (line.dataset.readings === lineKey || !pieces || !pieces.some(([, reading]) => reading !== null)) return false;
    if (selected(line)) {
      heldBySelection = true;
      return false;
    }
    show(line, text, pieces);
    return true;
  }

  function trackWaitingLine(lineKey, line) {
    let set = waitingLines.get(lineKey);
    if (!set) {
      set = new Set();
      waitingLines.set(lineKey, set);
    }
    set.add(line);
  }

  function refreshLines(targetLines) {
    let changed = false;
    for (const line of targetLines) {
      if (!on) {
        changed = plain(line) || changed;
        continue;
      }
      if (showKnown(line)) {
        changed = true;
        continue;
      }
      const text = lineText(line);
      const lineKey = key(line.lang, text);
      if (line.dataset.readings !== lineKey && text !== '' && !known.has(lineKey) && !refused.has(lineKey)) {
        trackWaitingLine(lineKey, line);
        if (!waiting.has(lineKey)) {
          waiting.add(lineKey);
          asked.set(postIntent('read-transcript', { language: line.lang, text }), lineKey);
        }
      }
    }
    // Rows grew or shrank in place: the list keeps the reader's passage, or its newest line (transcript-scroll.js).
    if (changed) transcriptScroll.rowsResized();
  }

  // Each readable line shows what is known for its text now, or its text alone while the host is asked.
  function refresh() {
    refreshLines(lines());
  }

  function addedReadableLines(records) {
    const found = [];
    for (const record of records) {
      for (const node of record.addedNodes) {
        if (node.nodeType !== 1) continue;
        if (node.matches?.(lineSelector)) found.push(node);
        else for (const line of node.querySelectorAll(lineSelector)) found.push(line);
      }
    }
    return found;
  }

  function offer() {
    const present = profilesRead || transcript.querySelector(lineSelector) !== null;
    if (button.hidden === present) button.hidden = !present;
  }

  function setOn(value) {
    on = value;
    button.setAttribute('aria-checked', String(on));
    refused.clear();
    refresh();
  }

  button.addEventListener('click', () => setOn(!on));
  // A revision's row is built without readings: a line whose text its previous row showed with readings takes them
  // back before the list measures the row, so the list stands as it would with Readings off. Any other line waits for
  // the observer, and asking for readings still waits for the row's acknowledgment (G18).
  transcriptScroll.decorateRows((row, previousRow) => {
    if (!on) return;
    for (const line of row.querySelectorAll(lineSelector)) {
      if (previousRow.querySelector('#' + line.id)?.dataset.readings === key(line.lang, lineText(line))) showKnown(line);
    }
  });
  document.addEventListener('selectionchange', () => {
    if (!heldBySelection) return;
    heldBySelection = false;
    if (on) refresh();
  });

  function pruneDetachedWaitingLines() {
    for (const [lineKey, set] of waitingLines) {
      for (const line of set) {
        if (!line.isConnected) set.delete(line);
      }
      if (set.size === 0) waitingLines.delete(lineKey);
    }
  }

  // Rows are added, replaced on a revision and removed directly under the list; the strip's copy is replaced whole.
  const watch = new MutationObserver((records) => {
    const hasRemoval = records.some((record) => record.removedNodes.length > 0);
    const added = addedReadableLines(records);
    if (hasRemoval) {
      pruneDetachedWaitingLines();
      offer();
    } else if (button.hidden && (profilesRead || added.length > 0)) {
      button.hidden = false;
    }
    if (on && added.length > 0) refreshLines(added);
  });
  watch.observe(transcript, { childList: true });
  if (pinnedRow) watch.observe(pinnedRow, { childList: true });

  function governingLanguages(profiles) {
    const ids = [profiles.selectedId, profiles.incomingId];
    return profiles.items.filter((item) => ids.includes(item.id)).flatMap((item) => [item.userLanguage, item.callLanguage]);
  }

  function received(message) {
    if (message.type === 'view') {
      profilesRead = governingLanguages(message.profiles).some((code) => readable.includes(code));
      offer();
    } else if (message.type === 'transcript-readings') {
      const lineKey = asked.get(message.id);
      if (lineKey === undefined) return;
      waiting.delete(lineKey);
      known.delete(lineKey);
      known.set(lineKey, message.pieces);
      if (known.size > keptTexts) known.delete(known.keys().next().value);
      const pending = waitingLines.get(lineKey);
      waitingLines.delete(lineKey);
      if (on && pending) {
        let changed = false;
        for (const line of pending) {
          if (line.isConnected && showKnown(line)) changed = true;
        }
        if (changed) transcriptScroll.rowsResized();
      }
    }
  }

  // Claims this module's answers, so neither a refusal nor an acceptance reaches the page's general note.
  function answered(answer) {
    const lineKey = asked.get(answer.id);
    if (lineKey === undefined) return false;
    // An accepted answer follows its readings message.
    asked.delete(answer.id);
    if (!answer.accepted) {
      waiting.delete(lineKey);
      waitingLines.delete(lineKey);
      refused.add(lineKey);
    }
    return true;
  }

  return { received, answered };
}

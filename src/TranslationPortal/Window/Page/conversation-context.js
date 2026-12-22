'use strict';

// Session's Translation context (G24): what the next translations are given and where they go. It names the engine in
// effect, not one still preparing (the G5 entry: "until then the window shows the engine ... as it was"), each
// direction's governing profile and its context (G16, G17), and the remembered utterances as the host holds them,
// oldest first, each with the languages its utterance was stamped with, never the profile's current ones. Forget
// removes one utterance from memory by its entry's number; its transcript entry stays (G18). Like a profile dialog, it
// covers only the view's content and page.js docks the transcript beside or below it, so speech stays visible (G18).
function makeConversationContext(postIntent, layoutChanged) {
  const viewContent = document.querySelector('.view-content');
  const heading = document.querySelector('.recent-row h2');

  const trigger = document.createElement('button');
  trigger.type = 'button';
  trigger.id = 'conversation-context-open';
  trigger.className = 'recent-inspect';
  trigger.setAttribute('aria-haspopup', 'dialog');
  trigger.title = 'Show the translation context';
  trigger.textContent = heading.textContent;
  heading.replaceChildren(trigger);

  const scrim = document.createElement('div');
  scrim.className = 'scrim';
  scrim.id = 'conversation-context-scrim';
  scrim.hidden = true;
  const dialog = document.createElement('section');
  dialog.className = 'dialog wide conversation-context';
  dialog.id = 'conversation-context';
  dialog.setAttribute('role', 'dialog');
  dialog.setAttribute('aria-labelledby', 'conversation-context-title');
  dialog.hidden = true;
  const title = document.createElement('h2');
  title.id = 'conversation-context-title';
  title.tabIndex = -1;
  title.textContent = 'Translation context';
  const body = document.createElement('div');
  body.className = 'dialog-body';
  const engineLine = paragraph('context-engine');
  const profilesBox = document.createElement('div');
  profilesBox.className = 'context-profiles';
  const memorySection = document.createElement('section');
  memorySection.className = 'context-memory';
  memorySection.setAttribute('aria-labelledby', 'context-memory-title');
  const memoryHeading = document.createElement('h3');
  memoryHeading.className = 'context-memory-title';
  const list = document.createElement('ol');
  list.className = 'context-turns';
  list.setAttribute('aria-labelledby', 'context-memory-title');
  memoryHeading.id = 'context-memory-title';
  const empty = paragraph('context-empty');
  empty.textContent = 'No remembered utterances.';
  memorySection.append(memoryHeading, list, empty);
  body.append(profilesBox, memorySection);
  // Close shares the header row beside the title and engine privacy note, keeping the body tall under a docked transcript.
  const head = document.createElement('div');
  head.className = 'context-head';
  const headText = document.createElement('div');
  headText.className = 'context-head-text';
  headText.append(title, engineLine);
  const close = document.createElement('button');
  close.type = 'button';
  close.className = 'btn btn-small';
  close.id = 'conversation-context-close';
  close.textContent = 'Close';
  head.append(headText, close);
  const feedback = paragraph('context-feedback');
  feedback.setAttribute('role', 'status');
  feedback.hidden = true;
  dialog.append(head, feedback, body);
  scrim.append(dialog);
  viewContent.append(scrim);

  // The view's own content goes inert beneath the dialog; the transcript pane, wherever it stands, never does.
  const covered = () => Array.from(viewContent.children).filter((each) => !each.classList.contains('scrim') && each.id !== 'session-view');
  const panel = window.tpOverlays.bindPanelDialog(scrim, dialog, covered, () => end(true));

  let view = null;
  let items = [];
  const rows = new Map();
  // The entry whose Forget was pressed: once the host's context leaves it out, focus goes to the next row's Forget.
  let forgetting = null;
  const forgets = new Map();

  function paragraph(className) {
    const element = document.createElement('p');
    element.className = className;
    return element;
  }

  function open() {
    if (!dialog.hidden) return;
    feedback.textContent = '';
    feedback.classList.remove('is-error');
    feedback.hidden = true;
    render();
    panel.open(title, trigger.id);
    dialog.scrollTop = 0;
    layoutChanged();
  }

  function end(restoreFocus) {
    if (dialog.hidden) return;
    forgetting = null;
    panel.close(restoreFocus, trigger, layoutChanged);
  }

  function languageName(code) {
    return languageWords(view?.profiles?.languages, code);
  }

  function engineWords() {
    const engines = view.engines ?? [];
    const inEffect = engines.find((engine) => engine.name === view.engine.name);
    const label = view.engine.label || inEffect?.label || view.engine.name;
    const where = view.engine.isLocal
      ? `Translations use ${label}, on this PC: this context and memory never leave it.`
      : `Translations use ${label}: this context and memory are sent to ${label} with each translation.`;
    if (view.engine.savedName && view.engine.savedName !== view.engine.name) {
      const saved = engines.find((engine) => engine.name === view.engine.savedName)?.label ?? view.engine.savedName;
      return `${where} ${saved} takes over once its preparation ends.`;
    }
    return where;
  }

  // One profile's block: whom it governs, its name and languages, and the context it gives, or why it gives none.
  function profileBlock(directionWords, profile, direction) {
    const block = document.createElement('section');
    block.className = direction === 'outgoing' ? 'context-profile is-out'
      : direction === 'incoming' ? 'context-profile is-in' : 'context-profile';
    const head = document.createElement('h3');
    head.textContent = directionWords;
    block.append(head);
    if (!profile) {
      block.append(Object.assign(paragraph('context-note'), { textContent: 'No profile governs this direction.' }));
      return block;
    }
    const user = languageName(profile.userLanguage);
    const call = languageName(profile.callLanguage);
    const pair = isSameLanguageProfile(profile) ? user
      : direction === 'both' ? `${user} ⇄ ${call}` : direction === 'outgoing' ? `${user} → ${call}` : `${call} → ${user}`;
    block.append(Object.assign(paragraph('context-profile-name'), { textContent: `${profile.name} · ${pair}` }));
    if (isSameLanguageProfile(profile)) {
      // Outgoing speech is voiced as recognized; incoming speech is shown and never voiced (G13, G17).
      const effect = { both: 'Outgoing re-voices, Incoming is shown only.', outgoing: 'it only re-voices.', incoming: 'speech is shown, not voiced.' }[direction];
      block.append(Object.assign(paragraph('context-note'), { textContent: `No translation for this direction: ${effect}` }));
    } else if (profile.context === '') {
      block.append(Object.assign(paragraph('context-note'), { textContent: 'No profile context.' }));
    } else {
      block.append(Object.assign(paragraph('context-text'), { textContent: profile.context }));
    }
    return block;
  }

  function renderProfiles() {
    const state = view.profiles;
    const find = (id) => state?.items.find((item) => item.id === id) ?? null;
    const outgoing = find(state?.selectedId);
    const incoming = state?.incomingId ? find(state.incomingId) : outgoing;
    if (!state?.incomingId) {
      profilesBox.replaceChildren(profileBlock('Both directions', outgoing, 'both'));
    } else {
      // Outgoing translates from the user's language into the call's; Incoming the other way (G16).
      profilesBox.replaceChildren(profileBlock('Outgoing', outgoing, 'outgoing'), profileBlock('Incoming', incoming, 'incoming'));
    }
  }

  function turnRow(item) {
    const row = document.createElement('li');
    row.className = 'context-turn';
    row.dataset.number = String(item.number);
    const meta = document.createElement('span');
    meta.className = 'context-turn-meta';
    const recognized = paragraph('context-turn-text');
    recognized.id = `context-turn-${item.number}-text`;
    const translated = paragraph('context-turn-text is-translated');
    const forget = document.createElement('button');
    forget.type = 'button';
    forget.className = 'btn btn-small context-forget';
    forget.id = `context-forget-${item.number}`;
    forget.textContent = 'Forget';
    forget.setAttribute('aria-describedby', recognized.id);
    forget.addEventListener('click', () => {
      forgetting = item.number;
      forget.disabled = true;
      forgets.set(postIntent('forget-conversation-entry', { number: String(item.number) }), item.number);
    });
    const texts = document.createElement('div');
    texts.className = 'context-turn-texts';
    texts.append(meta, recognized, translated);
    row.append(texts, forget);
    return row;
  }

  function fillRow(row, item) {
    const [meta, recognized, translated] = row.firstChild.children;
    const outgoing = item.direction === 'outgoing';
    row.classList.toggle('is-out', outgoing);
    row.classList.toggle('is-in', !outgoing);
    const words = outgoing ? 'You' : 'Call';
    const same = isSameLanguageEntry(item);
    meta.textContent = same || item.translatedText == null
      ? `${words} · ${languageName(item.recognizedLanguage)}`
      : `${words} · ${languageName(item.recognizedLanguage)} → ${languageName(item.translatedLanguage)}`;
    recognized.textContent = item.recognizedText;
    const shown = !same && item.translatedText != null;
    row.classList.toggle('is-recognized-only', !shown);
    translated.textContent = shown ? item.translatedText : 'Recognized only';
    translated.classList.toggle('is-missing', !shown);
  }

  // Rows are kept by number, so a live update keeps the list's scroll and the focused Forget where they are.
  function renderTurns() {
    const focused = document.activeElement;
    const focusedRow = focused && list.contains(focused) ? Number(focused.closest('li')?.dataset.number) : null;
    const numbers = new Set(items.map((item) => item.number));
    for (const [number, row] of rows) {
      if (!numbers.has(number)) {
        row.remove();
        rows.delete(number);
      }
    }
    let before = null;
    for (const item of items) {
      let row = rows.get(item.number);
      if (!row) {
        row = turnRow(item);
        rows.set(item.number, row);
      }
      fillRow(row, item);
      const expected = before ? before.nextSibling : list.firstChild;
      if (expected !== row) list.insertBefore(row, expected);
      before = row;
    }
    memoryHeading.textContent = `Remembered utterances · ${items.length}`;
    list.hidden = items.length === 0;
    empty.hidden = items.length > 0;
    // A row that left took focus with it: the next remembered utterance's Forget, else the dialog's title. Focus the user
    // has since moved elsewhere stays where they put it. Rows above the reader leave under the browser's scroll anchoring.
    const lost = forgetting ?? (focusedRow !== null && !numbers.has(focusedRow) ? focusedRow : null);
    const stranded = !document.activeElement || document.activeElement === document.body;
    if (lost !== null && !numbers.has(lost)) forgetting = null;
    if (lost !== null && !numbers.has(lost) && stranded) {
      const next = items.find((item) => item.number > lost) ?? items[items.length - 1];
      (next ? rows.get(next.number).querySelector('.context-forget') : title).focus({ preventScroll: false });
    }
  }

  function render() {
    if (!view?.engine) return;
    engineLine.textContent = engineWords();
    renderProfiles();
    renderTurns();
  }

  trigger.addEventListener('click', open);
  close.addEventListener('click', () => end(true));

  return {
    inspectorOpen: () => !dialog.hidden,
    close: () => end(false),
    // Forget's answer is said in the dialog, which is where the press was made.
    answered(answer) {
      const number = forgets.get(answer.id);
      if (number === undefined) return false;
      forgets.delete(answer.id);
      feedback.textContent = answer.reason ?? '';
      feedback.classList.toggle('is-error', !answer.accepted);
      feedback.hidden = feedback.textContent === '';
      // A refused Forget leaves its utterance: re-enable its button and return stranded focus to it.
      if (!answer.accepted) {
        const button = rows.get(number)?.querySelector('.context-forget');
        if (button) button.disabled = false;
        if (forgetting === number) forgetting = null;
        const stranded = !document.activeElement || document.activeElement === document.body;
        if (!dialog.hidden && button) {
          if (stranded) button.focus({ preventScroll: false });
          if (document.activeElement === button) button.scrollIntoView({ block: 'nearest' });
        }
      }
      return true;
    },
    received(message) {
      if (message.type === 'view') {
        view = message;
      } else if (message.type === 'conversation-context') {
        items = message.items;
      } else {
        return;
      }
      if (!dialog.hidden) render();
    },
  };
}

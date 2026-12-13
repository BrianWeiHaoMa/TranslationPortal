'use strict';

function makeProfilesView(postIntent, layoutChanged) {
  const profilesView = document.getElementById('profiles-view');
  const list = document.getElementById('profile-list');
  const empty = document.getElementById('profiles-empty');
  const createFirst = document.getElementById('create-first-profile');
  const showCatalogueNote = makeFeedback('profile-catalogue-note', 'profile languages notice');
  const separateToggle = document.getElementById('separate-incoming-toggle');
  const add = document.getElementById('new-profile');
  const profileChip = document.getElementById('profile-chip');
  let state = null;
  // Each engine's languages and which is selected: the editor says which engine offers a language the selected one lacks.
  let engines = { list: [], selected: null };
  let stateKey = null;
  let pending = null;
  let pendingFromForm = false;
  let pendingOperation = null;
  let outgoingMode = 'off';
  let separateModeRequested = false;
  let pendingRowFocus = null;
  // Set by a pick that makes one profile govern both: the switch holds itself on through the view that shows it, which
  // the saved form cannot tell from the tray's "same as outgoing".
  let holdThroughCollapse = false;
  // Each row's ⋯ button and its menu, kept by profile across the list's rebuilds so an open menu and focus stay.
  const rowMenus = new Map();

  function isImportLocked() {
    return Boolean(window.tpShell && window.tpShell.isImportInFlight());
  }

  // Offered while a second profile could take Incoming from one that governs. With none governing, the first pick
  // governs both (the saved form has no Outgoing-only profile), so the switch waits for it.
  function canUseSeparate(items, selected, incoming) {
    return Boolean(incoming) || (items.length >= 2 && Boolean(selected));
  }

  // The rows' Incoming actions, the switch and the chip's Incoming choices show while this holds.
  function isSeparateActive(incoming) {
    return Boolean(incoming) || separateModeRequested;
  }

  // A pick names one direction and moves only it (G16). With the switch off one profile governs both, so the pick is
  // the plain selection; with it on, an Outgoing pick leaves Incoming with the profile governing it now.
  // `separate` is given for a pick that waited on a save, which may have ended the separate profile before its view.
  function pickProfile(direction, id, separate = isSeparateActive(state.items.find((profile) => profile.id === state.incomingId))) {
    holdThroughCollapse = separate && id === (direction === 'incoming' ? state.selectedId : state.incomingId);
    pendingRowFocus = null;
    if (direction === 'incoming') {
      ask('select-incoming-profile', { id });
    } else {
      ask(separate ? 'select-outgoing-profile' : 'select-profile', { id });
    }
  }

  // Turning the separate profile on selects nothing: one profile governs both until the user picks the Incoming one.
  function toggleSeparateMode() {
    if (!state) {
      return;
    }
    const incoming = state.items.find((profile) => profile.id === state.incomingId);
    if (incoming) {
      separateModeRequested = false;
      ask('clear-incoming-profile', {});
    } else if (separateModeRequested) {
      separateModeRequested = false;
      showList();
    } else if (canUseSeparate(state.items, state.items.find((profile) => profile.id === state.selectedId), null)) {
      separateModeRequested = true;
      showList();
    }
  }

  const langCode = languageChipCode;
  const langLabel = (id) => languageWords(state?.languages, id);

  const editor = makeProfileEditor({
    getState: () => state,
    getEngines: () => engines,
    isTranslating: () => outgoingMode === 'translating',
    ask,
    isPending: () => pending !== null,
    isImportLocked,
    changed() {
      showList();
      layoutChanged();
    },
    // Back to the control that opened it; when that is gone, to New profile on Profiles or the chip elsewhere.
    fallbackFocus: () => (profilesView.hidden ? profileChip : add),
  });

  function iconEl(className) {
    const icon = document.createElement('i');
    icon.className = 'icon ' + className;
    icon.setAttribute('aria-hidden', 'true');
    return icon;
  }

  function action(id, label, iconClass, profile, invoke, disabled) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'btn';
    button.id = id;
    if (iconClass) {
      button.append(iconEl(iconClass));
    }
    button.append(document.createTextNode(label));
    button.setAttribute('aria-label', label + ' · ' + profile.name);
    button.disabled = disabled;
    button.addEventListener('click', invoke);
    return button;
  }

  const chip = makeProfileChip({
    getState: () => state,
    isBusy: () => pending !== null || isImportLocked(),
    isSeparateActive,
    canUseSeparate,
    pick: pickProfile,
    toggleSeparateMode,
    canEdit: () => editor.canOpenOverView(),
    // Over the current view: the user stays where they were (G16).
    editProfile(profile) {
      pendingRowFocus = null;
      editor.openEdit(profile, profileChip);
    },
    langCode,
    langLabel,
  });

  const card = makeActiveProfilesCard({
    getState: () => state,
    isPending: () => pending !== null,
    isLocked: () => editor.isOpen() || isImportLocked(),
    canUseSeparate,
    pick: pickProfile,
    langCode,
  });

  // What a profile governs, in words: a same-language profile voices outgoing again and only shows incoming (G13, G17).
  function governsBadge(isOutgoing, incoming, sameLanguage) {
    const badge = document.createElement('span');
    if (isOutgoing && incoming) {
      badge.className = 'governs out';
      badge.append(iconEl('i-out'), document.createTextNode('Outgoing'));
    } else if (isOutgoing) {
      badge.className = 'governs both';
      badge.textContent = sameLanguage ? 'Outgoing re-voiced · Incoming shown only' : 'Both directions';
    } else {
      badge.className = 'governs in';
      badge.append(iconEl('i-in'), document.createTextNode(sameLanguage ? 'Incoming · shown only' : 'Incoming'));
    }
    return badge;
  }

  function rowMenu(profile, index, choices, busy) {
    let entry = rowMenus.get(profile.id);
    if (!entry) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'btn btn-ghost btn-icon profile-more';
      button.textContent = '⋯';
      button.title = 'More actions';
      button.setAttribute('aria-haspopup', 'menu');
      button.setAttribute('aria-expanded', 'false');
      const menu = document.createElement('div');
      menu.className = 'chip-menu profile-row-menu';
      menu.setAttribute('role', 'menu');
      menu.hidden = true;
      // In the body, outside the scrolling page that would clip it.
      document.body.append(menu);
      entry = { button, menu, choices: [] };
      entry.control = window.tpOverlays.bindChipMenu(button, menu, () => renderRowMenu(entry));
      rowMenus.set(profile.id, entry);
    }
    entry.button.id = 'profile-more-' + index;
    entry.menu.id = entry.button.id + '-menu';
    entry.menu.setAttribute('aria-label', 'More actions · ' + profile.name);
    entry.button.setAttribute('aria-controls', entry.menu.id);
    entry.button.setAttribute('aria-label', 'More actions · ' + profile.name);
    entry.button.disabled = busy;
    entry.choices = choices;
    entry.name = profile.name;
    // Drawn closed too, so each action keeps its own control and name; an open menu is redrawn by its refresh.
    if (entry.menu.hidden) {
      renderRowMenu(entry);
    }
    return entry.button;
  }

  function renderRowMenu(entry) {
    const items = document.createElement('div');
    items.className = 'menu';
    for (const choice of entry.choices) {
      const item = document.createElement('button');
      item.type = 'button';
      item.className = 'menu-item' + (choice.danger ? ' is-danger' : '');
      item.id = choice.id;
      item.dataset.focusKey = choice.key;
      item.setAttribute('role', 'menuitem');
      item.setAttribute('aria-label', choice.label + ' · ' + entry.name);
      item.disabled = choice.disabled;
      if (choice.icon) {
        item.append(iconEl(choice.icon));
      }
      const label = document.createElement('span');
      label.className = 'menu-item-name';
      label.textContent = choice.label;
      item.append(label);
      item.addEventListener('click', () => choice.invoke(entry));
      items.append(item);
    }
    entry.menu.replaceChildren(items);
  }

  // After a rebuild: menus of profiles that are gone go with them; an open one follows its button or closes when busy.
  function syncRowMenus(busy) {
    for (const [id, entry] of rowMenus) {
      if (!state.items.some((profile) => profile.id === id)) {
        entry.control.close(false);
        entry.menu.remove();
        rowMenus.delete(id);
      } else if (busy || profilesView.hidden) {
        entry.control.close(entry.menu.contains(document.activeElement));
      } else {
        entry.control.refresh();
      }
    }
  }

  function buildProfileRow(profile, index, selected, incoming, separateActive, busy, hasCatalogue) {
    const isOutgoing = profile === selected;
    const isIncoming = profile === incoming;
    const governsIncoming = profile === (incoming ?? selected);
    const row = document.createElement('li');
    row.className = 'list-row' + (isOutgoing ? ' is-selected' : '') + (isIncoming ? ' is-incoming' : '');
    row.dataset.profileId = profile.id;
    const main = document.createElement('div');
    main.className = 'main';
    const titleRow = document.createElement('div');
    titleRow.className = 'title';
    const title = document.createElement('h2');
    title.id = 'profile-title-' + index;
    title.textContent = profile.name;
    titleRow.append(title);
    if (isOutgoing || isIncoming) {
      titleRow.append(governsBadge(isOutgoing, incoming, isSameLanguageProfile(profile)));
    }
    const sub = document.createElement('div');
    sub.className = 'sub';
    // A same-language profile names its one language and the mark, never what the call or the user would hear.
    sub.textContent = isSameLanguageProfile(profile)
      ? (incoming && isOutgoing ? 'You speak ' : isIncoming ? 'The call speaks ' : '') + langLabel(profile.userLanguage) + ' · ' + sameLanguageMark
      : isIncoming && !isOutgoing
        ? 'The call speaks ' + langLabel(profile.callLanguage) + ' → you hear ' + langLabel(profile.userLanguage)
        : 'You speak ' + langLabel(profile.userLanguage) + ' → the call hears ' + langLabel(profile.callLanguage);
    main.append(titleRow, sub);
    if (profile.context) {
      const preview = document.createElement('div');
      preview.className = 'preview';
      preview.textContent = profile.context;
      preview.title = profile.context;
      main.append(preview);
    }
    if (profile.voiceStyle) {
      const style = document.createElement('div');
      style.className = 'preview';
      style.textContent = style.title = 'Voice style: ' + profile.voiceStyle;
      main.append(style);
    }

    // Choosing is the plain button and chosen is words in its slot (one way across Engines, Profiles and Voices); only
    // these buttons select, never a click on the row, which mid-call would empty the conversation memory (G24). With a
    // separate Incoming profile the card above chooses, and the row is the library's: Edit and ⋯.
    const actions = document.createElement('div');
    actions.className = 'end';
    if (separateActive) {
      // Nothing in the main slot: a row's button there would claim one direction while the card holds both.
    } else if (isOutgoing) {
      const chosen = document.createElement('span');
      chosen.className = 'is-selected-badge';
      chosen.textContent = 'Selected';
      actions.append(chosen);
    } else {
      const outgoingId = 'select-profile-' + index;
      actions.append(action(outgoingId, 'Select', '', profile, () => {
        pendingRowFocus = { profileId: profile.id, buttonId: outgoingId };
        ask('select-profile', { id: profile.id });
      }, busy));
    }
    const choices = [
      { key: 'duplicate', id: 'duplicate-profile-' + index, label: 'Duplicate', icon: 'i-duplicate', disabled: busy || !hasCatalogue,
        invoke: (entry) => openFromMenu(editor.openDuplicate, profile, entry) },
    ];
    if (separateActive && !isOutgoing) {
      choices.push({ key: 'outgoing', id: 'select-profile-' + index, label: 'Use for Outgoing', icon: 'i-out', disabled: busy, invoke: (entry) => {
        entry.control.close(false);
        pickProfile('outgoing', profile.id);
        pendingRowFocus = { profileId: profile.id, buttonId: entry.button.id };
      } });
    }
    if (separateActive && !governsIncoming) {
      choices.push({ key: 'incoming', id: 'select-incoming-profile-' + index, label: 'Use for Incoming', icon: 'i-in', disabled: busy, invoke: (entry) => {
        entry.control.close(false);
        pickProfile('incoming', profile.id);
        pendingRowFocus = { profileId: profile.id, buttonId: entry.button.id };
      } });
    }
    choices.push({ key: 'delete', id: 'delete-profile-' + index, label: 'Delete…', icon: 'i-trash', danger: true, disabled: busy,
      invoke: (entry) => openFromMenu(editor.openDelete, profile, entry) });
    actions.append(
      action('edit-profile-' + index, 'Edit', 'i-edit', profile, (event) => openFrom(editor.openEdit, profile, event), busy || !hasCatalogue),
      rowMenu(profile, index, choices, busy),
    );
    row.append(iconEl('i-profile row-icon'), main, actions);
    return row;
  }

  function showList() {
    if (!state) {
      return;
    }
    const busy = pending !== null || editor.isOpen() || isImportLocked();
    const hasCatalogue = state.languages.length > 0;
    add.disabled = createFirst.disabled = busy || !hasCatalogue;
    // With no profile yet, the empty card's button is the view's one main act.
    add.classList.toggle('btn-primary', state.items.length > 0);
    empty.hidden = state.items.length > 0;
    list.hidden = state.items.length === 0;
    showCatalogueNote(hasCatalogue ? '' : 'Choose an available engine in Engines to choose profile languages.');
    const selected = state.items.find((profile) => profile.id === state.selectedId);
    const incoming = state.items.find((profile) => profile.id === state.incomingId);
    const separateActive = isSeparateActive(incoming);
    card.show(selected, incoming, separateActive, busy);
    chip.renderHeader(selected, incoming);

    const activeEl = document.activeElement;
    const liveFocus = activeEl && list.contains(activeEl)
      ? { profileId: activeEl.closest('.list-row')?.dataset.profileId ?? null, buttonId: activeEl.id || '' }
      : null;

    const rows = document.createDocumentFragment();
    for (const [index, profile] of state.items.entries()) {
      rows.append(buildProfileRow(profile, index, selected, incoming, separateActive, busy, hasCatalogue));
    }
    list.replaceChildren(rows);
    syncRowMenus(busy);

    // Judged before the rebuild: a focused row control is replaced by its new copy, which takes the focus back.
    const focusAway = activeEl && activeEl !== document.body && !liveFocus;
    if (!busy && pendingRowFocus && focusAway) {
      pendingRowFocus = null;
    }
    const focusTarget = !busy && !profilesView.hidden && !focusAway ? (pendingRowFocus || liveFocus) : null;
    if (focusTarget) {
      pendingRowFocus = null;
      const preferred = focusTarget.buttonId ? document.getElementById(focusTarget.buttonId) : null;
      const rowEl = focusTarget.profileId
        ? Array.from(list.children).find((item) => item.dataset.profileId === focusTarget.profileId)
        : null;
      const nextFocus = preferred && (list.contains(preferred) || preferred === separateToggle) && !preferred.disabled
        ? preferred
        : rowEl?.querySelector('.end button:not(:disabled)') ?? null;
      nextFocus?.focus();
    }
    chip.refresh();
  }

  function openFrom(open, profile, event) {
    pendingRowFocus = null;
    open(profile, event.currentTarget);
  }

  // The dialog gives focus back to the row's ⋯ button, which survives the list's rebuilds.
  function openFromMenu(open, profile, entry) {
    entry.control.close(false);
    pendingRowFocus = null;
    open(profile, entry.button);
  }

  // Opening Profiles brings the selected row into view, however long the list. The page scrolls, not the list, which
  // clips its rounded corners and so would be the nearest scroll container.
  function revealSelected() {
    const row = state && Array.from(list.children).find((item) => item.dataset.profileId === state.selectedId);
    const page = list.closest('.page');
    if (!row || !page) {
      return;
    }
    const rowBox = row.getBoundingClientRect();
    const pageBox = page.getBoundingClientRect();
    if (rowBox.bottom > pageBox.bottom) {
      page.scrollTop += Math.min(rowBox.bottom - pageBox.bottom, rowBox.top - pageBox.top);
    } else if (rowBox.top < pageBox.top) {
      page.scrollTop -= pageBox.top - rowBox.top;
    }
  }

  function ask(operation, arguments_) {
    pending = postIntent(operation, arguments_);
    pendingOperation = operation;
    // Only the dialog's own save ends it; a selection made from the chip's menu leaves an open dialog and its draft.
    pendingFromForm = ['create-profile', 'edit-profile', 'delete-profile'].includes(operation);
    showList();
    editor.update();
  }

  separateToggle.addEventListener('click', () => {
    // Ending a separate profile disables the switch until the host answers; then focus comes back to it.
    pendingRowFocus = { profileId: null, buttonId: separateToggle.id };
    toggleSeparateMode();
  });
  for (const button of [add, createFirst]) {
    button.addEventListener('click', () => {
      pendingRowFocus = null;
      editor.openNew(button);
    });
  }

  return {
    languageCode: langCode,
    languageLabel: langLabel,
    leave: () => editor.close(false),
    whenDraftLetGo: editor.whenDraftLetGo,
    entered: revealSelected,
    dialogOpen: () => editor.isOpen(),
    show(view) {
      const prevIncomingId = state?.incomingId ?? null;
      outgoingMode = view.outgoing.mode;
      state = view.profiles;
      engines = { list: view.engines ?? [], selected: view.engine?.name ?? null };
      const key = JSON.stringify([state, engines]);
      if (stateKey === key) {
        return;
      }
      stateKey = key;
      const hasIncoming = Boolean(state.items.find((profile) => profile.id === state.incomingId));
      // The switch holds itself on through a pick that makes one profile govern both (the saved form cannot say so); it
      // goes off when the user turns it off, the Incoming profile is deleted, no profile governs, or fewer than two remain.
      const incomingDeleted = prevIncomingId !== null && !state.items.some((profile) => profile.id === prevIncomingId);
      const collapsed = prevIncomingId !== null && !hasIncoming;
      if (hasIncoming) {
        separateModeRequested = true;
      } else if (incomingDeleted || !state.selectedId || state.items.length < 2 || (collapsed && !holdThroughCollapse)) {
        separateModeRequested = false;
      }
      if (collapsed) {
        holdThroughCollapse = false;
      }
      // Invalidate both edit and delete dialogs whenever the target profile was removed or modified (e.g. by an import).
      editor.show(state, pending !== null && pendingFromForm);
      showList();
      editor.update();
    },
    syncImportLock() {
      if (isImportLocked()) {
        separateModeRequested = false;
      }
      showList();
      editor.update();
    },
    answer(answer) {
      if (pending !== answer.id) {
        return false;
      }
      pending = null;
      if (!answer.accepted) {
        holdThroughCollapse = false;
      }
      const incoming = state.items.find((profile) => profile.id === state.incomingId);
      const cleared = answer.accepted && pendingOperation === 'clear-incoming-profile';
      if (card.sendWaiting(!cleared && isSeparateActive(incoming))) {
        return true;
      }
      showList();
      editor.update();
      // Last: the list rebuilt after focus went back to a row's control would drop it.
      if (answer.accepted && pendingFromForm) {
        editor.close(true);
      }
      return true;
    },
  };
}

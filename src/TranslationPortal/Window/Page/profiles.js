'use strict';

function makeProfilesView(postIntent, layoutChanged) {
  const profilesView = document.getElementById('profiles-view');
  const list = document.getElementById('profile-list');
  const empty = document.getElementById('profiles-empty');
  const createFirst = document.getElementById('create-first-profile');
  const separateCard = document.getElementById('separate-profile-card');
  const showCatalogueNote = makeFeedback('profile-catalogue-note', 'profile languages notice');
  const separateToggle = document.getElementById('separate-incoming-toggle');
  const add = document.getElementById('new-profile');
  const profileChip = document.getElementById('profile-chip');
  const shortLang = { en: 'EN', ja: 'JA', zh: 'ZH' };
  let state = null;
  let stateKey = null;
  let pending = null;
  let pendingFromForm = false;
  let outgoingMode = 'off';
  let separateModeRequested = false;
  let pendingRowFocus = null;
  // Each row's ⋯ button and its menu, kept by profile across the list's rebuilds so an open menu and focus stay.
  const rowMenus = new Map();

  function isImportLocked() {
    return Boolean(window.tpShell && window.tpShell.isImportInFlight());
  }

  function canUseSeparate(items, incoming) {
    return Boolean(incoming) || items.length >= 2;
  }

  // The rows' Incoming actions, the switch and the chip's Incoming choices show while this holds.
  function isSeparateActive(incoming) {
    return Boolean(incoming) || separateModeRequested;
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
    } else if (state.items.length >= 2) {
      separateModeRequested = true;
      showList();
    }
  }

  function langCode(id) {
    return shortLang[id] || String(id || '').toUpperCase();
  }

  function langLabel(id) {
    const found = state?.languages?.find((item) => item.id === id);
    if (found) {
      return found.label;
    }
    return id === 'ja' ? 'Japanese' : id === 'zh' ? 'Mandarin Chinese' : id === 'en' ? 'English' : id;
  }

  const editor = makeProfileEditor({
    getState: () => state,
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
    ask,
    toggleSeparateMode,
    canEdit: () => editor.canOpenOverView(),
    // Over the current view: the user stays where they were (G16).
    editSelected(selected) {
      pendingRowFocus = null;
      editor.openEdit(selected, profileChip);
    },
    langCode,
    langLabel,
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
      main.append(preview);
    }

    // Choosing is the plain button and chosen is words in its slot (one way across Engines, Profiles and Voices); only
    // these buttons select, never a click on the row, which mid-call would empty the conversation memory (G24).
    const actions = document.createElement('div');
    actions.className = 'end';
    if (isOutgoing) {
      const chosen = document.createElement('span');
      chosen.className = 'is-selected-badge';
      chosen.textContent = 'Selected';
      actions.append(chosen);
    } else {
      const outgoingId = 'select-profile-' + index;
      actions.append(action(outgoingId, separateActive ? 'Use for Outgoing' : 'Select', '', profile, () => {
        pendingRowFocus = { profileId: profile.id, buttonId: outgoingId };
        ask('select-profile', { id: profile.id });
      }, busy));
    }
    const choices = [
      { key: 'duplicate', id: 'duplicate-profile-' + index, label: 'Duplicate', icon: 'i-duplicate', disabled: busy || !hasCatalogue,
        invoke: (entry) => openFromMenu(editor.openDuplicate, profile, entry) },
    ];
    if (separateActive && !isIncoming && !isOutgoing) {
      choices.push({ key: 'incoming', id: 'select-incoming-profile-' + index, label: 'Use for Incoming', icon: 'i-in', disabled: busy, invoke: (entry) => {
        entry.control.close(false);
        pendingRowFocus = { profileId: profile.id, buttonId: entry.button.id };
        ask('select-incoming-profile', { id: profile.id });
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
    separateToggle.disabled = busy || !canUseSeparate(state.items, incoming);
    separateCard.hidden = !canUseSeparate(state.items, incoming);
    separateToggle.setAttribute('aria-checked', String(separateActive));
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
      const key = JSON.stringify(state);
      if (stateKey === key) {
        return;
      }
      stateKey = key;
      const hasIncoming = Boolean(state.items.find((profile) => profile.id === state.incomingId));
      if (hasIncoming || prevIncomingId || state.items.length < 2) {
        separateModeRequested = false;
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

'use strict';

function makeProfilesView(postIntent, layoutChanged) {
  const profilesView = document.getElementById('profiles-view');
  const list = document.getElementById('profile-list');
  const empty = document.getElementById('profiles-empty');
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

  function action(id, label, iconClass, extraClass, profile, invoke, disabled, iconOnly = false) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'btn' + (extraClass ? ' ' + extraClass : '');
    button.id = id;
    if (iconClass) {
      button.append(iconEl(iconClass));
    }
    if (!iconOnly) {
      button.append(document.createTextNode(label));
    }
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
    if (isOutgoing) {
      const badge = document.createElement('span');
      badge.className = 'governs ' + (incoming ? 'out' : 'both');
      if (incoming) {
        badge.append(iconEl('i-out'), document.createTextNode('Outgoing'));
      } else {
        badge.textContent = 'Both directions';
      }
      titleRow.append(badge);
    }
    if (isIncoming) {
      const badge = document.createElement('span');
      badge.className = 'governs in';
      badge.append(iconEl('i-in'), document.createTextNode('Incoming'));
      titleRow.append(badge);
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

    const actions = document.createElement('div');
    actions.className = 'end';
    if (!isOutgoing) {
      const outgoingId = 'select-profile-' + index;
      actions.append(action(outgoingId, separateActive ? 'Use for Outgoing' : 'Select', '', '', profile, () => {
        pendingRowFocus = { profileId: profile.id, buttonId: outgoingId };
        ask('select-profile', { id: profile.id });
      }, busy));
    }
    if (separateActive && !isIncoming && !isOutgoing) {
      const incomingId = 'select-incoming-profile-' + index;
      actions.append(action(incomingId, 'Use for Incoming', '', '', profile, () => {
        pendingRowFocus = { profileId: profile.id, buttonId: incomingId };
        ask('select-incoming-profile', { id: profile.id });
      }, busy));
    }
    actions.append(
      action('edit-profile-' + index, 'Edit', 'i-edit', '', profile, (event) => openFrom(editor.openEdit, profile, event), busy || !hasCatalogue),
      action('duplicate-profile-' + index, 'Duplicate', 'i-duplicate', '', profile, (event) => openFrom(editor.openDuplicate, profile, event), busy || !hasCatalogue),
      action('delete-profile-' + index, 'Delete', 'i-trash', 'btn-ghost btn-icon', profile, (event) => openFrom(editor.openDelete, profile, event), busy, true),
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
    add.disabled = busy || !hasCatalogue;
    empty.hidden = state.items.length > 0;
    list.hidden = state.items.length === 0;
    showCatalogueNote(hasCatalogue ? '' : 'Choose an available engine in Engines to choose profile languages.');
    const selected = state.items.find((profile) => profile.id === state.selectedId);
    const incoming = state.items.find((profile) => profile.id === state.incomingId);
    const separateActive = isSeparateActive(incoming);
    separateToggle.disabled = busy || !canUseSeparate(state.items, incoming);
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

    const focusAway = activeEl && activeEl !== document.body && !list.contains(activeEl);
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
  add.addEventListener('click', () => {
    pendingRowFocus = null;
    editor.openNew(add);
  });

  return {
    languageLabel: langLabel,
    leave: () => editor.close(false),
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

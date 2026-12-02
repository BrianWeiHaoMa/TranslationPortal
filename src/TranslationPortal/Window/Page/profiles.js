'use strict';

function makeProfilesView(postIntent) {
  const active = document.getElementById('active-profile');
  const activePair = document.getElementById('active-profile-pair');
  const statusLabel = document.getElementById('profile-status-label');
  const profileChip = document.getElementById('profile-chip');
  const profileMenu = document.getElementById('profile-menu');
  const profilesView = document.getElementById('profiles-view');
  const profilesPage = document.getElementById('profiles-page');
  const list = document.getElementById('profile-list');
  const empty = document.getElementById('profiles-empty');
  const catalogueNote = document.getElementById('profile-catalogue-note');
  const clearIncoming = document.getElementById('clear-incoming-profile');
  const separateToggle = document.getElementById('separate-incoming-toggle');
  const add = document.getElementById('new-profile');
  const editorScrim = document.getElementById('profile-editor-scrim');
  const editor = document.getElementById('profile-editor');
  const editorTitle = document.getElementById('profile-editor-title');
  const editorLede = document.getElementById('profile-editor-lede');
  const name = document.getElementById('profile-name');
  const userLanguage = document.getElementById('profile-user-language');
  const callLanguage = document.getElementById('profile-call-language');
  const context = document.getElementById('profile-context');
  const contextLimit = document.getElementById('profile-context-limit');
  const save = document.getElementById('save-profile');
  const cancelEdit = document.getElementById('cancel-profile-edit');
  const deletionScrim = document.getElementById('profile-delete-scrim');
  const deletion = document.getElementById('profile-delete');
  const deletionTitle = document.getElementById('profile-delete-title');
  const deletionName = document.getElementById('delete-profile-name');
  const confirmDeletion = document.getElementById('confirm-profile-deletion');
  const cancelDeletion = document.getElementById('cancel-profile-deletion');

  const shortLang = { en: 'EN', ja: 'JA', zh: 'ZH' };
  let state = null;
  let stateKey = null;
  let catalogueKey = null;
  let pending = null;
  let editing = null;
  let deleting = null;
  let separateModeRequested = false;
  let pendingRowFocus = null;

  const editorDialog = window.tpOverlays.bindPanelDialog(editorScrim, editor, profilesPage, () => {
    if (pending === null) {
      closeForms(true);
    }
  });
  const deleteDialog = window.tpOverlays.bindPanelDialog(deletionScrim, deletion, profilesPage, () => {
    if (pending === null) {
      closeForms(true);
    }
  });

  function isImportLocked() {
    return Boolean(window.tpShell && window.tpShell.isImportInFlight());
  }

  function canUseSeparate(items, incoming) {
    return Boolean(incoming) || items.length >= 2;
  }

  function toggleSeparateMode(fromMenu) {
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
      if (fromMenu) {
        window.tpShell.openView('profiles-view');
      }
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

  function fillLanguages(select, chosen) {
    const prompt = new Option('Choose a language', '');
    prompt.disabled = true;
    select.replaceChildren(prompt, ...state.languages.map((language) => new Option(language.label, language.id)));
    select.value = state.languages.some((language) => language.id === chosen) ? chosen : '';
  }

  // The controls normalize line breaks. Preserve saved text that the user did not edit.
  function draftContext() {
    return editing && context.value === editing.shownContext ? editing.profile.context : context.value;
  }

  function updateEditor() {
    if (!state) {
      return;
    }
    const length = draftContext().length;
    const atLimit = length >= state.contextLimit;
    contextLimit.textContent = length.toLocaleString('en-US') + ' / ' + state.contextLimit.toLocaleString('en-US') + ' characters';
    contextLimit.classList.toggle('is-full', atLimit);
    context.classList.toggle('is-full', atLimit);
    const saving = pending !== null || isImportLocked();
    name.disabled = context.disabled = saving;
    userLanguage.disabled = callLanguage.disabled = saving || state.languages.length === 0;
    save.disabled = saving || !name.value.trim() || !userLanguage.value || !callLanguage.value || length > state.contextLimit;
    cancelEdit.disabled = pending !== null;
    confirmDeletion.disabled = saving;
    cancelDeletion.disabled = pending !== null;
  }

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

  function menuButton(id, iconClass, labelText, endContent, selected, disabled, onClick) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'menu-item' + (selected ? ' is-selected' : '');
    if (id) {
      btn.id = id;
    }
    btn.setAttribute('role', 'menuitem');
    btn.disabled = disabled;
    if (iconClass) {
      btn.append(iconEl(iconClass));
    }
    const nameSpan = document.createElement('span');
    nameSpan.className = 'menu-item-name';
    nameSpan.textContent = labelText;
    btn.append(nameSpan);
    if (endContent) {
      const end = document.createElement('span');
      end.className = 'end';
      end.append(endContent);
      btn.append(end);
    }
    btn.addEventListener('click', onClick);
    return btn;
  }

  function renderProfileMenu() {
    const box = document.createElement('div');
    box.className = 'menu';
    const label = document.createElement('div');
    label.className = 'menu-label';
    label.textContent = 'Profiles';
    box.append(label);

    const items = state?.items ?? [];
    const selected = items.find((profile) => profile.id === state.selectedId);
    const incoming = items.find((profile) => profile.id === state.incomingId);
    const busy = pending !== null || isImportLocked();

    if (items.length === 0) {
      const none = document.createElement('p');
      none.className = 'menu-note';
      none.textContent = 'No profiles saved.';
      box.append(none);
    } else {
      for (const [index, profile] of items.entries()) {
        const isSelected = profile === selected;
        const pair = document.createTextNode(langCode(profile.userLanguage) + ' ⇄ ' + langCode(profile.callLanguage));
        box.append(menuButton('profile-menu-item-' + index, isSelected ? 'i-check' : 'i-profile', profile.name, pair, isSelected, busy || isSelected, () => {
          menuControl.close(false);
          ask('select-profile', { id: profile.id });
        }));
      }
    }

    const rule1 = document.createElement('div');
    rule1.className = 'menu-rule';
    const separateActive = Boolean(incoming) || separateModeRequested;
    const dot = document.createElement('span');
    dot.className = 'menu-switch-dot' + (separateActive ? ' is-on' : '');
    const separateBtn = menuButton('profile-menu-separate', '', 'Separate profile for incoming', dot, false, busy || !canUseSeparate(items, incoming), () => {
      menuControl.close(false);
      toggleSeparateMode(true);
    });
    separateBtn.setAttribute('role', 'menuitemcheckbox');
    separateBtn.setAttribute('aria-checked', String(separateActive));
    box.append(rule1, separateBtn);

    const rule2 = document.createElement('div');
    rule2.className = 'menu-rule';
    box.append(rule2);
    if (selected && state.languages.length > 0) {
      box.append(menuButton('profile-menu-edit', 'i-edit', 'Edit ' + selected.name + '…', null, false, busy, () => {
        menuControl.close(false);
        window.tpShell.openView('profiles-view');
        if (!editor.hidden && editing && editing.profile.id === selected.id) {
          name.focus();
          return;
        }
        openEditor(selected, 'new-profile');
      }));
    }
    box.append(menuButton('profile-menu-manage', 'i-profile', 'Manage profiles…', null, false, false, () => {
      menuControl.close(false);
      window.tpShell.openView('profiles-view');
    }));
    const note = document.createElement('p');
    note.className = 'menu-note';
    note.textContent = 'A new selection applies from the next utterance and empties the recent conversation.';
    box.append(note);
    profileMenu.replaceChildren(box);
  }

  const menuControl = window.tpOverlays.bindChipMenu(profileChip, profileMenu, renderProfileMenu);

  function renderProfileHeader(selected, incoming) {
    statusLabel.textContent = incoming ? 'Profiles' : 'Profile';
    if (incoming) {
      active.textContent = (selected ? selected.name : 'No outgoing profile') + ' · Incoming: ' + incoming.name;
      activePair.hidden = !selected;
      activePair.textContent = selected
        ? langCode(selected.userLanguage) + ' → ' + langCode(selected.callLanguage) + ' / ' + langCode(incoming.callLanguage) + ' → ' + langCode(incoming.userLanguage)
        : '';
    } else {
      active.textContent = selected?.name ?? 'No profile selected';
      activePair.hidden = !selected;
      activePair.textContent = selected ? langCode(selected.userLanguage) + ' ⇄ ' + langCode(selected.callLanguage) : '';
    }
    active.title = active.textContent;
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
    sub.textContent = incoming && isOutgoing
      ? 'You speak ' + langLabel(profile.userLanguage) + ' → the call hears ' + langLabel(profile.callLanguage)
      : isIncoming
        ? 'The call speaks ' + langLabel(profile.callLanguage) + ' → you hear ' + langLabel(profile.userLanguage)
        : langLabel(profile.userLanguage) + ' ⇄ ' + langLabel(profile.callLanguage);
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
      action('edit-profile-' + index, 'Edit', 'i-edit', '', profile, () => openEditor(profile, 'edit-profile-' + index), busy || !hasCatalogue),
      action('duplicate-profile-' + index, 'Duplicate', 'i-duplicate', '', profile, () => openDuplicate(profile, 'duplicate-profile-' + index), busy || !hasCatalogue),
      action('delete-profile-' + index, 'Delete', 'i-trash', 'btn-ghost btn-icon', profile, () => confirmProfile(profile, 'delete-profile-' + index), busy, true),
    );
    row.append(iconEl('i-profile row-icon'), main, actions);
    return row;
  }

  function showList() {
    if (!state) {
      return;
    }
    const busy = pending !== null || !editor.hidden || !deletion.hidden || isImportLocked();
    const hasCatalogue = state.languages.length > 0;
    add.disabled = busy || !hasCatalogue;
    empty.hidden = state.items.length > 0;
    list.hidden = state.items.length === 0;
    catalogueNote.hidden = hasCatalogue;
    catalogueNote.textContent = hasCatalogue ? '' : 'Choose an available engine in Engines to choose profile languages.';
    const selected = state.items.find((profile) => profile.id === state.selectedId);
    const incoming = state.items.find((profile) => profile.id === state.incomingId);
    const separateActive = Boolean(incoming) || separateModeRequested;
    clearIncoming.hidden = !incoming;
    clearIncoming.disabled = busy || !incoming;
    separateToggle.disabled = busy || !canUseSeparate(state.items, incoming);
    separateToggle.setAttribute('aria-checked', String(separateActive));
    renderProfileHeader(selected, incoming);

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
      const nextFocus = preferred && list.contains(preferred) && !preferred.disabled
        ? preferred
        : rowEl?.querySelector('.end button:not(:disabled)') ?? null;
      nextFocus?.focus();
    }
    if (!profileMenu.hidden) {
      renderProfileMenu();
    }
  }

  function openEditor(profile, triggerId) {
    pendingRowFocus = null;
    if (!deletion.hidden) {
      closeForms(false);
    }
    name.value = profile?.name ?? '';
    context.value = profile?.context ?? '';
    editing = profile ? { profile, shownName: name.value, shownContext: context.value } : null;
    fillLanguages(userLanguage, profile?.userLanguage);
    fillLanguages(callLanguage, profile?.callLanguage);
    editorTitle.textContent = profile ? 'Edit profile' : 'New profile';
    if (profile && state) {
      const isOut = profile.id === state.selectedId;
      const isIn = profile.id === state.incomingId;
      const role = isOut && !state.incomingId ? 'Selected for both directions · ' : isOut ? 'Selected for Outgoing · ' : isIn ? 'Selected for Incoming · ' : '';
      editorLede.textContent = role + 'saved changes apply from the next utterance.';
    } else {
      editorLede.textContent = 'Choose your language, the call’s language, and context for translations.';
    }
    editorDialog.open(name, triggerId);
    showList();
    updateEditor();
  }

  function openDuplicate(profile, triggerId) {
    pendingRowFocus = null;
    if (!deletion.hidden) {
      closeForms(false);
    }
    name.value = profile.name + ' (copy)';
    context.value = profile.context ?? '';
    editing = null;
    fillLanguages(userLanguage, profile.userLanguage);
    fillLanguages(callLanguage, profile.callLanguage);
    editorTitle.textContent = 'New profile';
    editorLede.textContent = 'Duplicated from ' + profile.name + '.';
    editorDialog.open(name, triggerId);
    showList();
    updateEditor();
  }

  function confirmProfile(profile, triggerId) {
    pendingRowFocus = null;
    if (!editor.hidden) {
      closeForms(false);
    }
    deleting = profile;
    deletionTitle.textContent = 'Delete ' + profile.name + '?';
    deletionName.textContent = 'This removes “' + profile.name + '”, including its languages and context.';
    deleteDialog.open(cancelDeletion, triggerId);
    showList();
    updateEditor();
  }

  function closeForms(restoreFocus = false) {
    const hadEditor = !editor.hidden;
    const hadDelete = !deletion.hidden;
    editing = deleting = null;
    if (hadEditor) {
      editorDialog.close(restoreFocus, add, showList);
    }
    if (hadDelete) {
      deleteDialog.close(restoreFocus, add, showList);
    }
  }

  function ask(operation, arguments_) {
    pending = postIntent(operation, arguments_);
    showList();
    updateEditor();
  }

  clearIncoming.addEventListener('click', () => {
    separateModeRequested = false;
    ask('clear-incoming-profile', {});
  });
  separateToggle.addEventListener('click', () => toggleSeparateMode(false));
  add.addEventListener('click', () => openEditor(null, 'new-profile'));
  for (const input of [name, context, userLanguage, callLanguage]) {
    input.addEventListener('input', updateEditor);
    input.addEventListener('change', updateEditor);
  }
  for (const cancel of [cancelEdit, cancelDeletion]) {
    cancel.addEventListener('click', () => closeForms(true));
  }
  confirmDeletion.addEventListener('click', () => {
    if (!deleting || isImportLocked()) {
      return;
    }
    ask('delete-profile', { id: deleting.id });
  });
  editor.addEventListener('submit', (event) => {
    event.preventDefault();
    if (save.disabled || isImportLocked()) {
      return;
    }
    const fields = {
      name: editing && name.value === editing.shownName ? editing.profile.name : name.value,
      userLanguage: userLanguage.value,
      callLanguage: callLanguage.value,
      context: draftContext(),
    };
    if (editing) {
      fields.id = editing.profile.id;
    }
    ask(editing ? 'edit-profile' : 'create-profile', fields);
  });

  return {
    show(view) {
      const prevIncomingId = state?.incomingId ?? null;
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
      const now = (profile) => state.items.find((item) => item.id === profile.id);
      if ((editing && JSON.stringify(now(editing.profile)) !== JSON.stringify(editing.profile)) ||
          (deleting && JSON.stringify(now(deleting)) !== JSON.stringify(deleting))) {
        closeForms(false);
      }
      const nextCatalogue = JSON.stringify(state.languages);
      if (catalogueKey !== nextCatalogue) {
        catalogueKey = nextCatalogue;
        fillLanguages(userLanguage, userLanguage.value);
        fillLanguages(callLanguage, callLanguage.value);
      }
      context.maxLength = state.contextLimit;
      showList();
      updateEditor();
    },
    syncImportLock() {
      if (isImportLocked()) {
        separateModeRequested = false;
      }
      showList();
      updateEditor();
    },
    answer(answer) {
      if (pending !== answer.id) {
        return false;
      }
      pending = null;
      if (answer.accepted) {
        closeForms(true);
      }
      showList();
      updateEditor();
      return true;
    },
  };
}

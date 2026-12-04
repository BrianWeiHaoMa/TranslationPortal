'use strict';

function makeProfilesView(postIntent) {
  const profilesView = document.getElementById('profiles-view');
  const profilesPage = document.getElementById('profiles-page');
  const list = document.getElementById('profile-list');
  const empty = document.getElementById('profiles-empty');
  const showCatalogueNote = makeFeedback('profile-catalogue-note', 'profile languages notice');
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
  const contextHint = document.getElementById('profile-context-hint');
  const languageNote = document.getElementById('profile-language-note');
  const save = document.getElementById('save-profile');
  const cancelEdit = document.getElementById('cancel-profile-edit');
  const deletionScrim = document.getElementById('profile-delete-scrim');
  const deletion = document.getElementById('profile-delete');
  const deletionName = document.getElementById('delete-profile-name');
  const confirmDeletion = document.getElementById('confirm-profile-deletion');
  const cancelDeletion = document.getElementById('cancel-profile-deletion');

  const shortLang = { en: 'EN', ja: 'JA', zh: 'ZH' };
  let state = null;
  let stateKey = null;
  let catalogueKey = null;
  let pending = null;
  let pendingFromForm = false;
  let editing = null;
  let deleting = null;
  let separateModeRequested = false;
  let pendingRowFocus = null;

  const editorDialog = window.tpOverlays.bindPanelDialog(editorScrim, editor, profilesPage, () => closeForms(true));
  const deleteDialog = window.tpOverlays.bindPanelDialog(deletionScrim, deletion, profilesPage, () => closeForms(true));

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
    // Said as soon as both languages match, before saving (G17); with nothing translated, the context's hint is not true.
    const revoices = isSameLanguageProfile({ userLanguage: userLanguage.value, callLanguage: callLanguage.value });
    languageNote.textContent = revoices ? sameLanguageEditorWords : '';
    contextHint.classList.toggle('is-untrue', revoices);
    context.setAttribute('aria-describedby', (revoices ? '' : contextHint.id + ' ') + contextLimit.id);
    for (const select of [userLanguage, callLanguage]) {
      if (revoices) {
        select.setAttribute('aria-describedby', languageNote.id);
      } else {
        select.removeAttribute('aria-describedby');
      }
    }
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

  const chip = makeProfileChip({
    getState: () => state,
    isBusy: () => pending !== null || isImportLocked(),
    isSeparateActive,
    canUseSeparate,
    ask,
    toggleSeparateMode,
    editSelected(selected) {
      window.tpShell.openView('profiles-view', true);
      if (!editor.hidden && editing && editing.profile.id === selected.id) {
        name.focus();
        return;
      }
      openEditor(selected, 'new-profile');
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
      : incoming && isOutgoing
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
    // Only the dialog's own save ends it; a selection made from the chip's menu leaves an open dialog and its draft.
    pendingFromForm = ['create-profile', 'edit-profile', 'delete-profile'].includes(operation);
    showList();
    updateEditor();
  }

  separateToggle.addEventListener('click', () => {
    // Ending a separate profile disables the switch until the host answers; then focus comes back to it.
    pendingRowFocus = { profileId: null, buttonId: separateToggle.id };
    toggleSeparateMode();
  });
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
    leave: () => closeForms(false),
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
      if (answer.accepted && pendingFromForm) {
        closeForms(true);
      }
      showList();
      updateEditor();
      return true;
    },
  };
}

'use strict';

function makeProfilesView(postIntent) {
  const active = document.getElementById('active-profile');
  const list = document.getElementById('profile-list');
  const empty = document.getElementById('profiles-empty');
  const catalogueNote = document.getElementById('profile-catalogue-note');
  const clearIncoming = document.getElementById('clear-incoming-profile');
  const add = document.getElementById('new-profile');
  const editor = document.getElementById('profile-editor');
  const editorTitle = document.getElementById('profile-editor-title');
  const name = document.getElementById('profile-name');
  const userLanguage = document.getElementById('profile-user-language');
  const callLanguage = document.getElementById('profile-call-language');
  const context = document.getElementById('profile-context');
  const contextLimit = document.getElementById('profile-context-limit');
  const save = document.getElementById('save-profile');
  const cancelEdit = document.getElementById('cancel-profile-edit');
  const deletion = document.getElementById('profile-delete');
  const deletionName = document.getElementById('delete-profile-name');
  const confirmDeletion = document.getElementById('confirm-profile-deletion');
  const cancelDeletion = document.getElementById('cancel-profile-deletion');
  let state = null;
  let stateKey = null;
  let catalogueKey = null;
  let pending = null;
  let editing = null;
  let deleting = null;

  function fillLanguages(select, chosen) {
    const prompt = new Option('Choose a language', '');
    prompt.disabled = true;
    select.replaceChildren(prompt, ...state.languages.map(language => new Option(language.label, language.id)));
    select.value = state.languages.some(language => language.id === chosen) ? chosen : '';
  }

  // The controls normalize line breaks. Preserve saved text that the user did not edit.
  function draftContext() {
    return editing && context.value === editing.shownContext ? editing.profile.context : context.value;
  }

  function updateEditor() {
    const length = draftContext().length;
    contextLimit.textContent = length.toLocaleString('en-US') + ' / ' + state.contextLimit.toLocaleString('en-US') + ' characters';
    const saving = pending !== null;
    name.disabled = context.disabled = saving;
    userLanguage.disabled = callLanguage.disabled = saving || state.languages.length === 0;
    save.disabled = saving || !name.value.trim() || !userLanguage.value || !callLanguage.value || length > state.contextLimit;
    cancelEdit.disabled = saving;
    confirmDeletion.disabled = cancelDeletion.disabled = saving;
  }

  function action(id, label, profile, invoke, disabled) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'button';
    button.id = id;
    button.textContent = label;
    button.setAttribute('aria-label', label + ' · ' + profile.name);
    button.disabled = disabled;
    button.addEventListener('click', invoke);
    return button;
  }

  function showList() {
    const busy = pending !== null || !editor.hidden || !deletion.hidden;
    const hasCatalogue = state.languages.length > 0;
    add.disabled = busy || !hasCatalogue;
    empty.hidden = state.items.length > 0;
    catalogueNote.hidden = hasCatalogue;
    catalogueNote.textContent = hasCatalogue ? '' : 'Choose an available engine in Engines to choose profile languages.';
    const selected = state.items.find(profile => profile.id === state.selectedId);
    const incoming = state.items.find(profile => profile.id === state.incomingId);
    clearIncoming.hidden = !incoming;
    clearIncoming.disabled = busy || !incoming;
    if (incoming) {
      active.textContent = (selected ? selected.name : 'No outgoing profile') + ' · Incoming: ' + incoming.name;
    } else {
      active.textContent = selected?.name ?? 'No profile selected';
    }
    active.title = active.textContent;
    const rows = document.createDocumentFragment();
    for (const [index, profile] of state.items.entries()) {
      const isOutgoing = profile === selected;
      const isIncoming = profile === incoming;
      const row = document.createElement('li');
      row.className = 'profile-card' + (isOutgoing ? ' is-selected' : '') + (isIncoming ? ' is-incoming' : '');
      const header = document.createElement('div');
      header.className = 'profile-card-head';
      const title = document.createElement('h2');
      title.id = 'profile-title-' + index;
      title.textContent = profile.name;
      header.append(title);
      if (isOutgoing) {
        const badge = document.createElement('span');
        badge.className = 'profile-role is-outgoing';
        badge.textContent = incoming ? 'Outgoing' : 'Both directions';
        header.append(badge);
      }
      if (isIncoming) {
        const badge = document.createElement('span');
        badge.className = 'profile-role is-incoming';
        badge.textContent = 'Incoming';
        header.append(badge);
      }
      const pair = document.createElement('p');
      pair.className = 'profile-note';
      pair.textContent = profile.languagePair;
      const actions = document.createElement('div');
      actions.className = 'profile-actions';
      const outgoingLabel = incoming ? (isOutgoing ? 'Outgoing' : 'Use for outgoing') : (isOutgoing ? 'Selected' : 'Select');
      const incomingLabel = isIncoming ? 'Incoming' : 'Use for incoming';
      actions.append(
        action('select-profile-' + index, outgoingLabel, profile,
          () => ask('select-profile', { id: profile.id }), busy || isOutgoing),
        action('select-incoming-profile-' + index, incomingLabel, profile,
          () => ask('select-incoming-profile', { id: profile.id }), busy || isIncoming || (!incoming && isOutgoing)),
        action('edit-profile-' + index, 'Edit', profile, () => openEditor(profile), busy || !hasCatalogue),
        action('delete-profile-' + index, 'Delete', profile, () => confirmProfile(profile), busy),
      );
      row.append(header, pair, actions);
      rows.append(row);
    }
    list.replaceChildren(rows);
  }

  function openEditor(profile) {
    name.value = profile?.name ?? '';
    context.value = profile?.context ?? '';
    editing = profile ? { profile, shownName: name.value, shownContext: context.value } : null;
    fillLanguages(userLanguage, profile?.userLanguage);
    fillLanguages(callLanguage, profile?.callLanguage);
    editorTitle.textContent = profile ? 'Edit profile' : 'New profile';
    editor.hidden = false;
    showList();
    updateEditor();
    name.focus();
  }

  function confirmProfile(profile) {
    deleting = profile;
    deletionName.textContent = profile.name;
    deletion.hidden = false;
    showList();
    cancelDeletion.focus();
  }

  function closeForms() {
    editing = deleting = null;
    editor.hidden = deletion.hidden = true;
  }

  function ask(operation, arguments_) {
    pending = postIntent(operation, arguments_);
    showList();
    updateEditor();
  }

  clearIncoming.addEventListener('click', () => ask('clear-incoming-profile', {}));
  add.addEventListener('click', () => openEditor(null));
  for (const input of [name, context, userLanguage, callLanguage]) {
    input.addEventListener('input', updateEditor);
    input.addEventListener('change', updateEditor);
  }
  for (const cancel of [cancelEdit, cancelDeletion]) {
    cancel.addEventListener('click', () => {
      closeForms();
      showList();
    });
  }
  confirmDeletion.addEventListener('click', () => ask('delete-profile', { id: deleting.id }));
  editor.addEventListener('submit', (event) => {
    event.preventDefault();
    if (save.disabled) {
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
      state = view.profiles;
      const key = JSON.stringify(state);
      if (stateKey === key) {
        return;
      }
      stateKey = key;
      // A profile replaced or gone behind an open form (an import): its fields would save over what replaced it.
      const now = (profile) => state.items.find(item => item.id === profile.id);
      if ((editing && JSON.stringify(now(editing.profile)) !== JSON.stringify(editing.profile)) || (deleting && !now(deleting))) {
        closeForms();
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
    answer(answer) {
      if (pending !== answer.id) {
        return false;
      }
      pending = null;
      if (answer.accepted) {
        closeForms();
      }
      showList();
      updateEditor();
      return true;
    },
  };
}

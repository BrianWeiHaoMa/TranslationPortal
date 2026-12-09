'use strict';

// The profile editor and the delete confirmation open over whichever view is current, from the header's Profile chip as
// from Profiles' rows (G16). Their scrim covers only the view's content: the header, the rail and the live transcript,
// docked beside or below while one is open (page.js), stay uncovered and usable (G18). Each opens from a triggering
// control and gives focus back to it when it ends, by Save, Cancel or Escape, even when the host's updated view arrives
// before the save's answer. A duplicate opens from its source profile and is saved right after it in the list.
function makeProfileEditor({ getState, isTranslating, ask, isPending, isImportLocked, changed, fallbackFocus }) {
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
  const viewContent = editorScrim.parentElement;

  let editing = null;
  let duplicating = null;
  let deleting = null;
  let catalogueKey = null;

  // The view's own content goes inert beneath the dialog; the transcript pane, wherever it stands, never does.
  const covered = () => Array.from(viewContent.children).filter((each) => !each.classList.contains('scrim') && each.id !== 'session-view');
  const editorDialog = window.tpOverlays.bindPanelDialog(editorScrim, editor, covered, () => close(true));
  const deleteDialog = window.tpOverlays.bindPanelDialog(deletionScrim, deletion, covered, () => close(true));

  function fillLanguages(select, chosen) {
    const state = getState();
    const prompt = new Option('Choose a language', '');
    prompt.disabled = true;
    select.replaceChildren(prompt, ...state.languages.map((language) => new Option(language.label, language.id)));
    select.value = state.languages.some((language) => language.id === chosen) ? chosen : '';
  }

  // The controls normalize line breaks. Preserve saved text that the user did not edit.
  function draftContext() {
    return editing && context.value === editing.shownContext ? editing.profile.context : context.value;
  }

  function update() {
    const state = getState();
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
    const saving = isPending() || isImportLocked();
    name.disabled = context.disabled = saving;
    userLanguage.disabled = callLanguage.disabled = saving || state.languages.length === 0;
    save.disabled = saving || !name.value.trim() || !userLanguage.value || !callLanguage.value || length > state.contextLimit;
    cancelEdit.disabled = isPending();
    confirmDeletion.disabled = saving;
    cancelDeletion.disabled = isPending();
    // Said again on every update: a selection made from the header while the dialog is open changes the warning.
    if (deleting) {
      describeDeletion();
    }
  }

  function describeDeletion() {
    deletionName.textContent = 'This removes “' + deleting.name + '”, including its languages and context.' + inUseWarning(deleting);
  }

  // Mid-call the context is what the user came to change: its caret goes after the text already there.
  function focusField(profile, trigger) {
    const toContext = Boolean(profile) && isTranslating();
    editorDialog.open(toContext ? context : name, trigger?.id);
    changed();
    update();
    if (toContext) {
      context.setSelectionRange(context.value.length, context.value.length);
      context.scrollTop = context.scrollHeight;
      // Placed after the transcript took its place beside or below, which can shrink the dialog.
      context.scrollIntoView({ block: 'nearest', container: 'nearest' });
    }
  }

  function openForm(profile, fields, title, lede, trigger, source = null) {
    if (!deletion.hidden) {
      close(false);
    }
    duplicating = source;
    name.value = fields.name;
    context.value = fields.context;
    editing = profile ? { profile, shownName: name.value, shownContext: context.value } : null;
    fillLanguages(userLanguage, fields.userLanguage);
    fillLanguages(callLanguage, fields.callLanguage);
    editorTitle.textContent = title;
    editorLede.textContent = lede;
    focusField(profile, trigger);
  }

  function openNew(trigger) {
    openForm(null, { name: '', context: '' }, 'New profile', 'Choose your language, the call’s language, and context for translations.', trigger);
  }

  function openEdit(profile, trigger) {
    // The same profile's draft stays; the latest trigger takes the focus back.
    if (!editor.hidden && editing && editing.profile.id === profile.id) {
      focusField(profile, trigger);
      return;
    }
    const state = getState();
    const isOut = profile.id === state.selectedId;
    const isIn = profile.id === state.incomingId;
    const role = isOut && !state.incomingId ? 'Selected for both directions · ' : isOut ? 'Selected for Outgoing · ' : isIn ? 'Selected for Incoming · ' : '';
    openForm(profile, profile, 'Edit profile', role + 'saved changes apply from the next utterance.', trigger);
  }

  function openDuplicate(source, trigger) {
    openForm(null, { ...source, name: source.name + ' (copy)', context: source.context ?? '' }, 'New profile', 'Duplicated from ' + source.name + '.', trigger, source);
  }

  function openDelete(profile, trigger) {
    if (!editor.hidden) {
      close(false);
    }
    deleting = profile;
    // Before the focus moves into the dialog, which then reads this description.
    describeDeletion();
    deleteDialog.open(cancelDeletion, trigger?.id);
    changed();
    update();
  }

  // What deleting a profile in use leaves each direction it governs (G16).
  function inUseWarning(profile) {
    const state = getState();
    const incomingId = state.incomingId;
    if (profile.id === state.selectedId && !incomingId) {
      return ' It is selected for both directions: neither can translate until you select another profile.';
    }
    if (profile.id === state.selectedId) {
      return ' It is selected for Outgoing: Outgoing cannot translate until you select another profile.';
    }
    if (profile.id === incomingId) {
      const outgoing = state.items.find((item) => item.id === state.selectedId);
      return outgoing
        ? ' It is selected for Incoming: Incoming goes back to “' + outgoing.name + '”, the Outgoing profile.'
        : ' It is selected for Incoming: Incoming cannot translate until you select another profile.';
    }
    return '';
  }

  function close(restoreFocus) {
    const hadEditor = !editor.hidden;
    const hadDelete = !deletion.hidden;
    // A deleted profile's row is gone, and its control's id now names the next row's: focus goes to the fallback.
    const deleted = hadDelete && deleting && !getState()?.items.some((item) => item.id === deleting.id);
    editing = duplicating = deleting = null;
    if (hadEditor) {
      editorDialog.close(restoreFocus, fallbackFocus(), changed);
    }
    if (hadDelete) {
      deleteDialog.close(restoreFocus && !deleted, fallbackFocus(), changed);
      if (restoreFocus && deleted) {
        fallbackFocus()?.focus();
      }
    }
  }

  for (const input of [name, context, userLanguage, callLanguage]) {
    input.addEventListener('input', update);
    input.addEventListener('change', update);
  }
  for (const cancel of [cancelEdit, cancelDeletion]) {
    cancel.addEventListener('click', () => close(true));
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
    } else if (duplicating) {
      fields.afterId = duplicating.id;
    }
    ask(editing ? 'edit-profile' : 'create-profile', fields);
  });

  return {
    openNew,
    openEdit,
    openDuplicate,
    openDelete,
    close,
    update,
    isOpen: () => !editor.hidden || !deletion.hidden,
    // Another dialog over the view, an import's comparison, keeps its place until it ends.
    canOpenOverView: () => !document.querySelector('.view-workspace .scrim:not([hidden]):not(#profile-editor-scrim, #profile-delete-scrim)'),
    // A new view: a dialog whose profile the host changed or removed ends, unless the change is the dialog's own save:
    // its answer, which follows, ends it once the controls are enabled again, so focus can go back to its trigger.
    show(state, ownSave) {
      const now = (profile) => state.items.find((item) => item.id === profile.id);
      if (!ownSave && ((editing && JSON.stringify(now(editing.profile)) !== JSON.stringify(editing.profile)) ||
          (deleting && JSON.stringify(now(deleting)) !== JSON.stringify(deleting)))) {
        close(false);
      }
      const nextCatalogue = JSON.stringify(state.languages);
      if (catalogueKey !== nextCatalogue) {
        catalogueKey = nextCatalogue;
        fillLanguages(userLanguage, userLanguage.value);
        fillLanguages(callLanguage, callLanguage.value);
      }
      context.maxLength = state.contextLimit;
    },
  };
}

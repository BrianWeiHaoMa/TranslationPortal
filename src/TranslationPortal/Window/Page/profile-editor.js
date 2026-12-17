'use strict';

// The profile editor and the delete confirmation open over whichever view is current, from the header's Profile chip as
// from Profiles' rows (G16). Their scrim covers only the view's content: the header, the rail and the live transcript,
// docked beside or below while one is open (page.js), stay uncovered and usable (G18). Each opens from a triggering
// control and gives focus back to it when it ends, by Save, Cancel or Escape, even when the host's updated view arrives
// before the save's answer. A duplicate opens from its source profile and is saved right after it in the list.
// A changed draft is never dropped unasked: an act that would end the editor or replace its fields, other than its own
// Save and Cancel, waits for "Discard changes?" in the editor, Keep editing focused first.
function makeProfileEditor({ getState, getEngines, isTranslating, ask, isPending, isImportLocked, changed, fallbackFocus }) {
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
  // Under the pickers: which engine offers a chosen language the selected engine lacks (G4). While the selected engine
  // lacks any language, its line keeps its place empty, so its words coming and going move nothing under the pointer.
  const engineNote = document.createElement('p');
  engineNote.className = 'hint profile-engine-note';
  engineNote.id = 'profile-engine-note';
  engineNote.setAttribute('aria-live', 'polite');
  editor.querySelector('.profile-languages').after(engineNote);
  // Below the context, which stays first in view when the editor opens on it mid-call (G16, L6).
  const voiceStyle = document.createElement('input');
  voiceStyle.className = 'input';
  voiceStyle.type = 'text';
  voiceStyle.id = 'profile-voice-style';
  voiceStyle.placeholder = 'For example: calm and friendly, a little slow';
  voiceStyle.setAttribute('aria-describedby', 'profile-voice-style-hint profile-voice-style-limit');
  const voiceStyleLabel = document.createElement('label');
  voiceStyleLabel.className = 'field-label';
  voiceStyleLabel.htmlFor = voiceStyle.id;
  voiceStyleLabel.textContent = 'Voice style';
  const voiceStyleHint = document.createElement('span');
  voiceStyleHint.className = 'hint';
  voiceStyleHint.id = 'profile-voice-style-hint';
  voiceStyleHint.textContent = 'Optional. A cloud engine voices translations in this style; the local engine’s voice does not change.';
  const voiceStyleLimit = document.createElement('span');
  voiceStyleLimit.className = 'counter';
  voiceStyleLimit.id = 'profile-voice-style-limit';
  const voiceStyleNotes = document.createElement('div');
  voiceStyleNotes.className = 'row spread';
  voiceStyleNotes.append(voiceStyleHint, voiceStyleLimit);
  const voiceStyleField = document.createElement('div');
  voiceStyleField.className = 'field profile-voice-style';
  voiceStyleField.append(voiceStyleLabel, voiceStyle, voiceStyleNotes);
  context.closest('.field').after(voiceStyleField);
  // In a short dialog the browser shows only the focused box: its limit below comes into view with it (L6).
  voiceStyle.addEventListener('focus', () => {
    voiceStyleNotes.scrollIntoView({ block: 'nearest', container: 'nearest' });
    voiceStyle.scrollIntoView({ block: 'nearest', container: 'nearest' });
  });
  // Swap languages, the suggested name and the context's helpers; a duplicate's or a saved profile's name is never suggested.
  const helpers = makeProfileEditorHelpers({ getState, name, userLanguage, callLanguage, context, isNew: () => editing === null && duplicating === null });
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
  // The fields as the editor opened them: the saved profile's, or a new one's starting values.
  let opened = null;
  // The acts waiting on the discard question, run in order on Discard and dropped on Keep editing.
  let held = [];
  // True for the rest of the press that raised the question: every listener of one press joins its act; a later press
  // replaces it.
  let joining = false;
  // Set while the editor's own Save is with the host: those changes are being kept, not dropped.
  let submitted = false;
  let heldFocus = null;
  let lastField = name;

  const discard = document.createElement('div');
  discard.className = 'profile-discard';
  discard.id = 'profile-discard';
  discard.setAttribute('role', 'group');
  discard.setAttribute('aria-labelledby', 'profile-discard-question');
  discard.hidden = true;
  const discardWords = document.createElement('p');
  discardWords.id = 'profile-discard-question';
  discardWords.textContent = 'Discard changes?';
  const keepEditing = document.createElement('button');
  keepEditing.type = 'button';
  keepEditing.className = 'btn';
  keepEditing.id = 'keep-profile-draft';
  keepEditing.textContent = 'Keep editing';
  const discardDraft = document.createElement('button');
  discardDraft.type = 'button';
  discardDraft.className = 'btn btn-danger-solid';
  discardDraft.id = 'discard-profile-draft';
  discardDraft.textContent = 'Discard';
  const discardRow = document.createElement('div');
  discardRow.className = 'row';
  discardRow.append(keepEditing, discardDraft);
  discard.append(discardWords, discardRow);
  // Between the fields and the actions, which do not scroll, so the question shows however long the fields run.
  editor.querySelector('.dialog-actions').before(discard);

  // The view's own content goes inert beneath the dialog; the transcript pane, wherever it stands, never does.
  const covered = () => Array.from(viewContent.children).filter((each) => !each.classList.contains('scrim') && each.id !== 'session-view');
  // Escape asks first with a changed draft; on the question, Escape keeps editing.
  const editorDialog = window.tpOverlays.bindPanelDialog(editorScrim, editor, covered, () => {
    if (!discard.hidden) keepDraft();
    else whenDraftLetGo(() => close(true));
  });
  const deleteDialog = window.tpOverlays.bindPanelDialog(deletionScrim, deletion, covered, () => close(true));

  // Every language some engine offers can be chosen (G4); those the selected engine lacks stand apart under their own
  // heading, never disabled.
  function fillLanguages(select, chosen) {
    const state = getState();
    const prompt = new Option('Choose a language', '');
    prompt.disabled = true;
    const options = (offered) => state.languages.filter((language) => (language.offered !== false) === offered)
      .map((language) => new Option(language.label, language.id));
    const lacking = options(false);
    const selected = getEngines().list.find((engine) => engine.name === getEngines().selected);
    const group = (label, children) => {
      const element = document.createElement('optgroup');
      element.label = label;
      element.append(...children);
      return element;
    };
    select.replaceChildren(prompt, ...(lacking.length === 0 || !selected ? options(true).concat(lacking) : [
      group('Offered by ' + selected.label, options(true)),
      group('Not offered by ' + selected.label, lacking)]));
    select.value = state.languages.some((language) => language.id === chosen) ? chosen : '';
    window.tpSelectTitle(select);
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
    const styleLength = voiceStyle.value.length;
    voiceStyleLimit.textContent = styleLength.toLocaleString('en-US') + ' / ' + state.voiceStyleLimit.toLocaleString('en-US') + ' characters';
    voiceStyleLimit.classList.toggle('is-full', styleLength >= state.voiceStyleLimit);
    // Said as soon as both languages match, before saving (G17); with nothing translated, the context's hint is not true.
    const revoices = isSameLanguageProfile({ userLanguage: userLanguage.value, callLanguage: callLanguage.value });
    languageNote.textContent = revoices ? sameLanguageEditorWords : '';
    const engines = getEngines();
    engineNote.textContent = lackingLanguagesWords(state.languages, engines.list, engines.selected, [userLanguage.value, callLanguage.value]);
    engineNote.hidden = state.languages.every((language) => language.offered !== false);
    contextHint.classList.toggle('is-untrue', revoices);
    context.setAttribute('aria-describedby', (revoices ? '' : contextHint.id + ' ') + contextLimit.id);
    const describedBy = [revoices ? languageNote.id : '', engineNote.textContent ? engineNote.id : ''].filter(Boolean).join(' ');
    for (const select of [userLanguage, callLanguage]) {
      if (describedBy) {
        select.setAttribute('aria-describedby', describedBy);
      } else {
        select.removeAttribute('aria-describedby');
      }
    }
    context.classList.toggle('is-full', atLimit);
    if (!isPending()) {
      submitted = false;
    }
    const saving = isPending() || isImportLocked();
    name.disabled = context.disabled = voiceStyle.disabled = saving;
    helpers.update(saving);
    // A name longer than its row is cut; its title holds it whole.
    name.title = name.value;
    userLanguage.disabled = callLanguage.disabled = saving || state.languages.length === 0;
    // An edit with nothing changed would save what is already saved: Save waits for a change, and says so.
    const unchanged = editing !== null && !draftDiffers();
    save.disabled = saving || unchanged || !name.value.trim() || !userLanguage.value || !callLanguage.value || length > state.contextLimit
      || styleLength > state.voiceStyleLimit;
    if (unchanged) {
      save.title = 'Nothing changed yet.';
    } else {
      save.removeAttribute('title');
    }
    cancelEdit.disabled = isPending();
    confirmDeletion.disabled = saving;
    cancelDeletion.disabled = isPending();
    // Said again on every update: a selection made while the dialog is open changes the role and delete warning (G16).
    if (editing) {
      const nextLede = describeEditingLede(state);
      if (editorLede.textContent !== nextLede) {
        editorLede.textContent = nextLede;
      }
    }
    if (deleting) {
      describeDeletion();
    }
  }

  function describeEditingLede(state) {
    if (!state || !editing) {
      return 'Saved changes apply from the next utterance.';
    }
    const incomingId = state.incomingId && state.incomingId !== state.selectedId
      && state.items.some((item) => item.id === state.incomingId) ? state.incomingId : null;
    const isOut = editing.profile.id === state.selectedId;
    const isIn = editing.profile.id === incomingId;
    const role = isOut && !incomingId ? 'Selected for both directions · ' : isOut ? 'Selected for Outgoing · ' : isIn ? 'Selected for Incoming · ' : '';
    return role ? role + 'saved changes apply from the next utterance.' : 'Saved changes apply from the next utterance.';
  }

  function describeDeletion() {
    const parts = deleting.voiceStyle ? 'its languages, context and voice style' : 'its languages and context';
    const shownName = profileDisplayLabel(getState()?.items, deleting);
    deletionName.textContent = 'This removes “' + shownName + '”, including ' + parts + '.' + inUseWarning(deleting);
  }

  // Mid-call the context is what the user came to change: its caret goes after the text already there.
  function focusField(profile, trigger) {
    // End any waiting hotkey assignment before the dialog takes focus and typing (G11, G16).
    window.tpShell?.stopAssigningHotkey?.();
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

  function draftFields() {
    return JSON.stringify([name.value, context.value, userLanguage.value, callLanguage.value, voiceStyle.value]);
  }

  // Whether the fields differ from what the editor opened with: the one comparison for Save and the discard question.
  function draftDiffers() {
    return opened !== null && draftFields() !== opened;
  }

  function draftChanged() {
    return !editor.hidden && !submitted && draftDiffers();
  }

  // Runs `act` now, or with a changed draft open, once the user answers Discard (after the editor ends) and never on
  // Keep editing. A press that leaves the view and then does more passes all of it as one act.
  function whenDraftLetGo(act) {
    if (!draftChanged()) {
      act();
      return;
    }
    if (discard.hidden || !joining) {
      held = [];
      heldFocus = editor.contains(document.activeElement) ? null : document.activeElement;
      joining = true;
      setTimeout(() => {
        joining = false;
      });
      discard.hidden = false;
      keepEditing.focus();
    }
    held.push(act);
  }

  function endQuestion() {
    discard.hidden = true;
    held = [];
    heldFocus = null;
  }

  function keepDraft() {
    endQuestion();
    lastField.focus();
  }

  function openForm(profile, fields, title, lede, trigger, source = null) {
    if (!deletion.hidden) {
      close(false);
    }
    endQuestion();
    duplicating = source;
    name.value = fields.name;
    context.value = fields.context;
    voiceStyle.value = fields.voiceStyle ?? '';
    editing = profile ? { profile, shownName: name.value, shownContext: context.value } : null;
    fillLanguages(userLanguage, fields.userLanguage);
    fillLanguages(callLanguage, fields.callLanguage);
    editorTitle.textContent = title;
    editorLede.textContent = editing ? describeEditingLede(getState()) : lede;
    helpers.reset();
    opened = draftFields();
    lastField = profile && isTranslating() ? context : name;
    focusField(profile, trigger);
  }

  function openNew(trigger) {
    whenDraftLetGo(() => openForm(null, { name: '', context: '' }, 'New profile', 'Choose your language, the call’s language, and context for translations.', trigger));
  }

  function openEdit(profile, trigger) {
    // The same profile's draft stays; the latest trigger takes the focus back.
    if (!editor.hidden && editing && editing.profile.id === profile.id) {
      focusField(profile, trigger);
      return;
    }
    whenDraftLetGo(() => openForm(profile, profile, 'Edit profile', '', trigger));
  }

  function openDuplicate(source, trigger) {
    whenDraftLetGo(() => openForm(null, { ...source, name: source.name + ' (copy)', context: source.context ?? '' }, 'New profile', 'Duplicated from ' + source.name + '.', trigger, source));
  }

  function openDelete(profile, trigger) {
    whenDraftLetGo(() => openDeleteNow(profile, trigger));
  }

  function openDeleteNow(profile, trigger) {
    window.tpShell?.stopAssigningHotkey?.();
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

  // What deleting a profile in use leaves each direction it governs (G16): a direction's governing profile changes, which
  // empties the recent conversation (G24). A profile governing nothing changes neither.
  function inUseWarning(profile) {
    const state = getState();
    const incomingId = state.incomingId;
    const memory = ', and conversation memory is cleared.';
    if (profile.id === state.selectedId && !incomingId) {
      return ' It is selected for both directions: neither can translate until you select another profile' + memory;
    }
    if (profile.id === state.selectedId) {
      return ' It is selected for Outgoing: Outgoing cannot translate until you select another profile' + memory;
    }
    if (profile.id === incomingId) {
      const outgoing = state.items.find((item) => item.id === state.selectedId);
      return outgoing
        ? ' It is selected for Incoming: Incoming goes back to “' + profileDisplayLabel(state.items, outgoing) + '”, the Outgoing profile' + memory
        : ' It is selected for Incoming: Incoming cannot translate until you select another profile' + memory;
    }
    return '';
  }

  function close(restoreFocus) {
    const hadEditor = !editor.hidden;
    const hadDelete = !deletion.hidden;
    // A deleted profile's row is gone, and its control's id now names the next row's: focus goes to the fallback.
    const deleted = hadDelete && deleting && !getState()?.items.some((item) => item.id === deleting.id);
    editing = duplicating = deleting = opened = null;
    endQuestion();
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

  for (const input of [name, context, voiceStyle, userLanguage, callLanguage]) {
    input.addEventListener('input', update);
    input.addEventListener('change', update);
    input.addEventListener('focus', () => {
      lastField = input;
    });
  }
  keepEditing.addEventListener('click', keepDraft);
  // The editor ends (focus back to its opener), then the held press runs whole: another profile's Edit opens it again
  // with that profile, a press to another view goes there and places focus as it would have.
  discardDraft.addEventListener('click', () => {
    const acts = held;
    const presser = heldFocus;
    close(true);
    for (const act of acts) act();
    // A press that moved no focus itself leaves it on the control that was pressed, not on the ended editor.
    const focused = document.activeElement;
    if ((!focused || focused === document.body || focused.closest('[hidden]')) && presser?.isConnected && !presser.closest('[hidden]')) {
      presser.focus();
    }
  });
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
      voiceStyle: voiceStyle.value,
    };
    if (editing) {
      fields.id = editing.profile.id;
    } else if (duplicating) {
      fields.afterId = duplicating.id;
    }
    submitted = true;
    ask(editing ? 'edit-profile' : 'create-profile', fields);
  });

  return {
    openNew,
    openEdit,
    whenDraftLetGo,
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
      const nextCatalogue = JSON.stringify([state.languages, getEngines()]);
      if (catalogueKey !== nextCatalogue) {
        catalogueKey = nextCatalogue;
        fillLanguages(userLanguage, userLanguage.value);
        fillLanguages(callLanguage, callLanguage.value);
      }
      context.maxLength = state.contextLimit;
      voiceStyle.maxLength = state.voiceStyleLimit;
    },
  };
}

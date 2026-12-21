'use strict';

function makeGeneralView(postIntent) {
  const generalPage = document.getElementById('general-page');
  const length = document.getElementById('recent-conversation-length');
  const lengthHint = document.getElementById('recent-conversation-hint');
  const memoryState = document.getElementById('recent-conversation-state');
  const lengthStepButtons = Array.from(document.querySelectorAll('[data-length-step]'));
  const theme = document.getElementById('theme-choice');
  const themeCards = Array.from(document.querySelectorAll('[data-theme-choice]'));
  const exportButton = document.getElementById('export-settings');
  const importButton = document.getElementById('import-settings');
  const importScrim = document.getElementById('import-pending-scrim');
  const importPending = document.getElementById('import-pending');
  const importFilename = document.getElementById('import-filename');
  const importLede = document.getElementById('import-pending-lede');
  const importDifferences = document.getElementById('import-differences');
  const importSame = document.getElementById('import-same');
  const confirmImport = document.getElementById('confirm-import');
  const cancelImport = document.getElementById('cancel-import');

  let pendingExport = null;
  // The import intents waiting for their answers: the file being named and read, then the confirmation or the cancel.
  let pendingImportRead = null;
  let pendingImportAnswer = null;
  let pendingImportName = null;
  let abandonedRead = false;
  let fileWaiting = false;
  // What the waiting import would replace, counted, and the latest view: whether the call runs now.
  let importChanges = 0;
  let shownView = null;
  let confirmInFlight = false;
  let minLength = null;
  let maxLength = null;
  let confirmed = null;
  let pending = null;
  let confirmedTheme = null;
  let pendingTheme = null;

  // Window (exported) and On this PC come before About, so active settings stay in view before About.
  const windowCard = makeWindowCard(postIntent, generalPage);
  const onThisPc = makeOnThisPcCard(postIntent, generalPage);
  const about = makeAboutCard(postIntent, generalPage);
  const textSize = makeTextSizeChoice(postIntent);
  const importDialog = window.tpOverlays.bindPanelDialog(importScrim, importPending, generalPage, () => abandonImport(true));

  function syncImportButton() {
    importButton.disabled = fileWaiting || pendingImportRead !== null || pendingImportAnswer !== null;
  }

  function abandonImport(restoreFocus) {
    // A queued file read belongs to the General visit that asked for it, even if the user returns before it finishes.
    if (pendingImportRead !== null || fileWaiting) {
      abandonedRead = true;
    }
    if (fileWaiting && pendingImportAnswer === null) {
      answerImport('cancel-import');
    }
    importDialog.close(restoreFocus, exportButton);
  }

  function clearConfirmInFlight() {
    if (confirmInFlight) {
      confirmInFlight = false;
      if (window.tpShell) {
        window.tpShell.setImportInFlight(false);
      }
    }
  }

  // Native disabling blurs the active control. Leave it focusable during a save; the request guards reject repeats.
  function setSaveAvailability(control, unavailable, saving) {
    control.disabled = unavailable || (saving && control !== document.activeElement);
    control.setAttribute('aria-disabled', String(unavailable || saving));
  }

  function syncThemeVisuals() {
    const disabled = confirmedTheme === null || pendingTheme !== null;
    theme.disabled = disabled;
    for (const card of themeCards) {
      const selected = confirmedTheme !== null && card.dataset.themeChoice === confirmedTheme;
      card.classList.toggle('is-selected', selected);
      card.setAttribute('aria-checked', String(selected));
      const radio = card.querySelector('.radio');
      if (radio) {
        radio.classList.toggle('is-on', selected);
      }
      setSaveAvailability(card, confirmedTheme === null, pendingTheme !== null);
    }
  }

  function syncLengthVisuals() {
    const numeric = Number(confirmed);
    for (const button of lengthStepButtons) {
      const dir = Number(button.dataset.lengthStep);
      const atLimit = dir < 0 ? numeric <= minLength : numeric >= maxLength;
      if (confirmed !== null && atLimit && button === document.activeElement) {
        length.disabled = false;
        length.focus({ preventScroll: true });
      }
      setSaveAvailability(button, confirmed === null || atLimit, pending !== null);
    }
    setSaveAvailability(length, confirmed === null, pending !== null);
  }

  function requestLength(proposed) {
    if (confirmed === null) {
      return;
    }
    // A refused save may send no view. Keep the report of the saved value visible while waiting.
    length.value = confirmed;
    if (pending !== null) {
      return;
    }
    pending = postIntent('set-recent-conversation-length', { value: String(proposed) });
    syncLengthVisuals();
  }

  function requestTheme(proposed) {
    if (confirmedTheme === null || pendingTheme !== null || proposed === confirmedTheme) {
      return;
    }
    // The saved choice stays shown until a view carries the new one: a refused save changes nothing (State Settings).
    theme.value = confirmedTheme;
    pendingTheme = postIntent('choose-theme', { theme: proposed });
    syncThemeVisuals();
  }

  // A popup opened while saving could commit its stale selection after the host replies.
  length.addEventListener('keydown', (event) => {
    const opensPopup = event.key === ' ' || event.key === 'Enter' || event.key === 'F4'
      || (event.altKey && (event.key === 'ArrowUp' || event.key === 'ArrowDown'));
    if (pending !== null && opensPopup) {
      event.preventDefault();
    }
  });
  length.addEventListener('mousedown', (event) => {
    if (pending !== null) {
      event.preventDefault();
    }
  });
  length.addEventListener('change', () => requestLength(length.value));

  for (const button of lengthStepButtons) {
    // Prevent blurring the select before the step click runs so blur + click never fires two saves.
    button.addEventListener('mousedown', (event) => event.preventDefault());
    button.addEventListener('click', () => {
      if (confirmed === null || pending !== null) {
        return;
      }
      const next = Math.min(maxLength, Math.max(minLength, Number(confirmed) + Number(button.dataset.lengthStep)));
      if (String(next) !== confirmed) {
        requestLength(String(next));
      }
    });
  }

  theme.addEventListener('change', () => requestTheme(theme.value));

  for (const [index, card] of themeCards.entries()) {
    card.addEventListener('click', () => requestTheme(card.dataset.themeChoice));
    card.addEventListener('keydown', (event) => {
      const step = event.key === 'ArrowRight' || event.key === 'ArrowDown' ? 1
        : event.key === 'ArrowLeft' || event.key === 'ArrowUp' ? -1 : 0;
      if (step === 0) {
        return;
      }
      event.preventDefault();
      if (pendingTheme !== null) {
        return;
      }
      const target = themeCards[(index + step + themeCards.length) % themeCards.length];
      target.focus();
      requestTheme(target.dataset.themeChoice);
    });
  }

  // One line in the card for the latest export or import that went wrong; what went right is a toast.
  let lastFileButton = exportButton;
  const showFileFeedback = makeFeedback('file-feedback', 'export and import feedback', { focusReturn: () => lastFileButton });
  const importLacks = makeImportLacks(() => lastFileButton);

  function sayFileAnswer(answer, button) {
    lastFileButton = button;
    if (answer.accepted) {
      showFileFeedback('');
      if (answer.subject) {
        window.tpSelectionConfirmations.confirmed(answer.subject, answer.reason);
      } else {
        window.tpToasts.show('settings-file', answer.reason);
      }
    } else {
      showFileFeedback(answer.coveredBySetback === true ? '' : answer.reason, { error: true, occurrence: answer.id });
    }
  }

  exportButton.addEventListener('click', () => {
    // The host asks Windows for the file; the page sends no path and is sent none.
    exportButton.disabled = true;
    showFileFeedback('');
    importLacks.end();
    pendingExport = postIntent('export-settings', {});
  });

  importButton.addEventListener('click', () => {
    // The host asks Windows for the file and reads it; the page is sent only its name and what it would replace.
    importButton.disabled = true;
    abandonedRead = false;
    showFileFeedback('');
    importLacks.end();
    pendingImportRead = postIntent('import-settings', {});
  });

  function answerImport(name) {
    confirmImport.disabled = true;
    cancelImport.disabled = true;
    if (name === 'confirm-import') {
      confirmInFlight = true;
      if (window.tpShell) {
        window.tpShell.setImportInFlight(true);
      }
    }
    pendingImportName = name;
    pendingImportAnswer = postIntent(name, {});
  }

  confirmImport.addEventListener('click', () => answerImport('confirm-import'));
  cancelImport.addEventListener('click', () => abandonImport(true));

  // The cloud key and downloaded models are no part of a settings file (G31), and stay. Mid-call the import takes effect
  // as the same choices made by hand would (G16, G21, G24), so the question says so while anything runs.
  function sayImportLede() {
    importLede.textContent = 'Importing replaces your profiles and settings with the file\'s. '
      + (callIsLive(shownView) ? 'The call\'s translation may stop or change, and conversation memory may be cleared. ' : '')
      + importChangeCount(importChanges) + ':';
  }

  return {
    leave: () => abandonImport(false),
    // The import's state: the file waiting for an answer with what it would replace, or none, and why one ended unanswered.
    showImport(state) {
      const waiting = state.pending;
      fileWaiting = Boolean(waiting);
      syncImportButton();
      if (waiting) {
        if (abandonedRead || generalPage.closest('[data-panel]').hidden) {
          abandonImport(false);
          return;
        }
        const wasClosed = importPending.hidden;
        importFilename.textContent = waiting.file;
        renderImportTable(importDifferences, waiting.differences);
        importChanges = waiting.differences.length;
        sayImportLede();
        const hasDifferences = waiting.differences.length > 0;
        importLede.hidden = !hasDifferences;
        importDifferences.hidden = !hasDifferences;
        importSame.hidden = hasDifferences;
        confirmImport.disabled = pendingImportAnswer !== null;
        cancelImport.disabled = pendingImportAnswer !== null;
        showFileFeedback('');
        if (wasClosed) {
          importDialog.open(cancelImport, 'import-settings');
        }
      } else {
        importDialog.close(true, importButton.disabled ? exportButton : importButton);
        if (state.notice) {
          sayFileAnswer({ accepted: false, reason: state.notice }, importButton);
        }
      }
    },
    // The import's own answers: a refusal of the file, or what came of the confirmation or the cancel.
    importAnswered(answer) {
      if (answer.id === pendingImportRead) {
        pendingImportRead = null;
        syncImportButton();
        if (!answer.accepted) {
          sayFileAnswer(answer, importButton);
        }
        return true;
      }
      if (answer.id !== pendingImportAnswer) {
        return false;
      }
      pendingImportAnswer = null;
      syncImportButton();
      confirmImport.disabled = false;
      cancelImport.disabled = false;
      // The host drains Directions and publishes any resulting view before answering confirm-import,
      // and unchanged or sound-only imports emit no new view, so the reply itself ends the lock.
      clearConfirmInFlight();
      sayFileAnswer(answer, importButton);
      // The view the import brought arrived before this answer; the lines follow every view from here.
      if (answer.accepted && pendingImportName === 'confirm-import') {
        importLacks.start();
      }
      return true;
    },
    // The About card's own answers.
    aboutAnswered: about.answer,
    // The export's own answer: the file written, why nothing was, or nothing after a cancel.
    exportAnswered(answer) {
      if (answer.id !== pendingExport) {
        return false;
      }
      pendingExport = null;
      exportButton.disabled = false;
      sayFileAnswer(answer, exportButton);
      return true;
    },
    show(view) {
      shownView = view;
      if (fileWaiting) {
        sayImportLede();
      }
      importLacks.show(view);
      about.show(view);
      windowCard.show(view);
      onThisPc.show(view);
      textSize.show(view);
      if (view.theme) {
        confirmedTheme = view.theme.choice;
        theme.value = confirmedTheme;
        syncThemeVisuals();
      }
      const conversation = view.recentConversation;
      if (!conversation) {
        return;
      }
      if (confirmed === null) {
        minLength = conversation.minLength;
        maxLength = conversation.maxLength;
        for (let count = minLength; count <= maxLength; count++) {
          length.add(new Option(String(count), String(count)));
        }
        if (lengthHint) {
          lengthHint.textContent = `${minLength} to ${maxLength} utterances from both sides, given to the engine with every translation. Choose ${minLength} to keep conversation memory empty. Default: ${conversation.defaultLength}.`;
        }
      }
      confirmed = String(conversation.length);
      length.value = confirmed;
      syncLengthVisuals();
      if (memoryState) {
        const words = generalMemoryStateWords(view);
        memoryState.textContent = words;
        memoryState.hidden = words === '';
      }
    },
    answer(answer) {
      if (textSize.answer(answer) || windowCard.answer(answer) || onThisPc.answer(answer)) {
        return true;
      }
      if (answer.id === pendingTheme) {
        pendingTheme = null;
        syncThemeVisuals();
        return true;
      }
      if (answer.id !== pending) {
        return false;
      }
      pending = null;
      syncLengthVisuals();
      return true;
    },
  };
}

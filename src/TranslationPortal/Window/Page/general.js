'use strict';

function makeGeneralView(postIntent) {
  const generalPage = document.getElementById('general-page');
  const length = document.getElementById('recent-conversation-length');
  const lengthHint = document.getElementById('recent-conversation-hint');
  const lengthStepButtons = Array.from(document.querySelectorAll('[data-length-step]'));
  const theme = document.getElementById('theme-choice');
  const themeCards = Array.from(document.querySelectorAll('[data-theme-choice]'));
  const exportButton = document.getElementById('export-settings');
  const exportFeedback = document.getElementById('export-feedback');
  const importButton = document.getElementById('import-settings');
  const importFeedback = document.getElementById('import-feedback');
  const importScrim = document.getElementById('import-pending-scrim');
  const importPending = document.getElementById('import-pending');
  const importTitle = document.getElementById('import-pending-title');
  const importLede = document.getElementById('import-pending-lede');
  const importDifferences = document.getElementById('import-differences');
  const importSame = document.getElementById('import-same');
  const confirmImport = document.getElementById('confirm-import');
  const cancelImport = document.getElementById('cancel-import');

  let pendingExport = null;
  // The import intents waiting for their answers: the file being named and read, then the confirmation or the cancel.
  let pendingImportRead = null;
  let pendingImportAnswer = null;
  let confirmInFlight = false;
  let minLength = null;
  let maxLength = null;
  let confirmed = null;
  let pending = null;
  let confirmedTheme = null;
  let pendingTheme = null;

  const importDialog = window.tpOverlays.bindPanelDialog(importScrim, importPending, generalPage, () => {
    if (pendingImportAnswer === null && !importPending.hidden) {
      answerImport('cancel-import');
    }
  });

  function clearConfirmInFlight() {
    if (confirmInFlight) {
      confirmInFlight = false;
      if (window.tpShell) {
        window.tpShell.setImportInFlight(false);
      }
    }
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
      card.disabled = disabled;
    }
  }

  function syncLengthVisuals() {
    const busy = confirmed === null || pending !== null;
    const numeric = Number(confirmed);
    length.disabled = busy;
    for (const button of lengthStepButtons) {
      const dir = Number(button.dataset.lengthStep);
      button.disabled = busy || (dir < 0 ? numeric <= minLength : numeric >= maxLength);
    }
  }

  function requestLength(proposed) {
    if (confirmed === null || pending !== null) {
      return;
    }
    // A refused save may send no view. Keep the report of the saved value visible while waiting.
    length.value = confirmed;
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
      const target = themeCards[(index + step + themeCards.length) % themeCards.length];
      target.focus();
      requestTheme(target.dataset.themeChoice);
    });
  }

  exportButton.addEventListener('click', () => {
    // The host asks Windows for the file; the page sends no path and is sent none.
    exportButton.disabled = true;
    exportFeedback.hidden = true;
    exportFeedback.textContent = '';
    pendingExport = postIntent('export-settings', {});
  });

  function sayImport(answer) {
    importFeedback.hidden = !answer.reason;
    importFeedback.textContent = answer.reason ?? '';
    importFeedback.classList.toggle('is-error', !answer.accepted);
  }

  importButton.addEventListener('click', () => {
    // The host asks Windows for the file and reads it; the page is sent only its name and what it would replace.
    importButton.disabled = true;
    importFeedback.hidden = true;
    importFeedback.textContent = '';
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
    pendingImportAnswer = postIntent(name, {});
  }

  confirmImport.addEventListener('click', () => answerImport('confirm-import'));
  cancelImport.addEventListener('click', () => answerImport('cancel-import'));

  return {
    // The import's state: the file waiting for an answer with what it would replace, or none, and why one ended unanswered.
    showImport(state) {
      const waiting = state.pending;
      importButton.disabled = Boolean(waiting) || pendingImportRead !== null;
      if (waiting) {
        const wasClosed = importPending.hidden;
        importTitle.textContent = `Import ${waiting.file}?`;
        importTitle.title = importTitle.textContent;
        importDifferences.replaceChildren(...waiting.differences.map((line) => {
          const item = document.createElement('li');
          item.textContent = line;
          return item;
        }));
        const hasDifferences = waiting.differences.length > 0;
        importLede.hidden = !hasDifferences;
        importDifferences.hidden = !hasDifferences;
        importSame.hidden = hasDifferences;
        confirmImport.disabled = pendingImportAnswer !== null;
        cancelImport.disabled = pendingImportAnswer !== null;
        importFeedback.hidden = true;
        if (wasClosed) {
          importDialog.open(cancelImport, 'import-settings');
        }
      } else {
        importDialog.close(true, importButton);
        if (state.notice) {
          sayImport({ accepted: false, reason: state.notice });
        }
      }
    },
    // The import's own answers: a refusal of the file, or what came of the confirmation or the cancel.
    importAnswered(answer) {
      if (answer.id === pendingImportRead) {
        pendingImportRead = null;
        importButton.disabled = !importPending.hidden;
        if (!answer.accepted) {
          sayImport(answer);
        }
        return true;
      }
      if (answer.id !== pendingImportAnswer) {
        return false;
      }
      pendingImportAnswer = null;
      confirmImport.disabled = false;
      cancelImport.disabled = false;
      // The host drains Directions and publishes any resulting view before answering confirm-import,
      // and unchanged or sound-only imports emit no new view, so the reply itself ends the lock.
      clearConfirmInFlight();
      sayImport(answer);
      return true;
    },
    // The export's own answer: the file written, why nothing was, or nothing after a cancel.
    exportAnswered(answer) {
      if (answer.id !== pendingExport) {
        return false;
      }
      pendingExport = null;
      exportButton.disabled = false;
      exportFeedback.hidden = !answer.reason;
      exportFeedback.textContent = answer.reason ?? '';
      exportFeedback.classList.toggle('is-error', !answer.accepted);
      return true;
    },
    show(view) {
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
          lengthHint.textContent = `${minLength} to ${maxLength} utterances from both sides, given to the engine with every translation. Choose ${minLength} to keep the conversation empty.`;
        }
      }
      confirmed = String(conversation.length);
      length.value = confirmed;
      syncLengthVisuals();
    },
    answer(answer) {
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

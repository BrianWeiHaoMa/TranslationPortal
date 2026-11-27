'use strict';

function makeGeneralView(postIntent) {
  const length = document.getElementById('recent-conversation-length');
  const theme = document.getElementById('theme-choice');
  const exportButton = document.getElementById('export-settings');
  const exportFeedback = document.getElementById('export-feedback');
  const importButton = document.getElementById('import-settings');
  const importFeedback = document.getElementById('import-feedback');
  const importPending = document.getElementById('import-pending');
  const importTitle = document.getElementById('import-pending-title');
  const importDifferences = document.getElementById('import-differences');
  const importSame = document.getElementById('import-same');
  const confirmImport = document.getElementById('confirm-import');
  const cancelImport = document.getElementById('cancel-import');
  let pendingExport = null;
  // The import intents waiting for their answers: the file being named and read, then the confirmation or the cancel.
  let pendingImportRead = null;
  let pendingImportAnswer = null;
  let confirmed = null;
  let pending = null;
  let confirmedTheme = null;
  let pendingTheme = null;

  length.addEventListener('change', () => {
    const proposed = length.value;
    // A refused save may send no view. Keep the report of the saved value visible while waiting.
    length.value = confirmed;
    length.disabled = true;
    pending = postIntent('set-recent-conversation-length', { value: proposed });
  });

  theme.addEventListener('change', () => {
    const proposed = theme.value;
    // The saved choice stays shown until a view carries the new one: a refused save changes nothing (State Settings).
    theme.value = confirmedTheme;
    theme.disabled = true;
    pendingTheme = postIntent('choose-theme', { theme: proposed });
  });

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

  for (const [button, name] of [[confirmImport, 'confirm-import'], [cancelImport, 'cancel-import']]) {
    button.addEventListener('click', () => {
      confirmImport.disabled = true;
      cancelImport.disabled = true;
      pendingImportAnswer = postIntent(name, {});
    });
  }

  return {
    // The import's state: the file waiting for an answer with what it would replace, or none, and why one ended unanswered.
    showImport(state) {
      const waiting = state.pending;
      importPending.hidden = !waiting;
      importButton.disabled = Boolean(waiting) || pendingImportRead !== null;
      if (waiting) {
        importTitle.textContent = `Import ${waiting.file}?`;
        importDifferences.replaceChildren(...waiting.differences.map((line) => {
          const item = document.createElement('li');
          item.textContent = line;
          return item;
        }));
        importDifferences.hidden = waiting.differences.length === 0;
        importSame.hidden = waiting.differences.length > 0;
        confirmImport.disabled = pendingImportAnswer !== null;
        cancelImport.disabled = pendingImportAnswer !== null;
        importFeedback.hidden = true;
      } else if (state.notice) {
        sayImport({ accepted: false, reason: state.notice });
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
        theme.disabled = pendingTheme !== null;
      }
      const conversation = view.recentConversation;
      if (!conversation) {
        return;
      }
      if (confirmed === null) {
        for (let count = conversation.minLength; count <= conversation.maxLength; count++) {
          length.add(new Option(String(count), String(count)));
        }
        length.disabled = false;
      }
      confirmed = String(conversation.length);
      length.value = confirmed;
    },
    answer(answer) {
      if (answer.id === pendingTheme) {
        pendingTheme = null;
        theme.disabled = false;
        return true;
      }
      if (answer.id !== pending) {
        return false;
      }
      pending = null;
      length.disabled = false;
      return true;
    },
  };
}

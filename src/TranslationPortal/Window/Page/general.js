'use strict';

function makeGeneralView(postIntent) {
  const length = document.getElementById('recent-conversation-length');
  const theme = document.getElementById('theme-choice');
  const exportButton = document.getElementById('export-settings');
  const exportFeedback = document.getElementById('export-feedback');
  let pendingExport = null;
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

  return {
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

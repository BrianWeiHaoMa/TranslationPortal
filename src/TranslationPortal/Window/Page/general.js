'use strict';

function makeGeneralView(postIntent) {
  const length = document.getElementById('recent-conversation-length');
  const theme = document.getElementById('theme-choice');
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

  return {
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

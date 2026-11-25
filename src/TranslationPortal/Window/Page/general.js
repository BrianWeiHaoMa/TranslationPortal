'use strict';

function makeGeneralView(postIntent) {
  const length = document.getElementById('recent-conversation-length');
  let confirmed = null;
  let pending = null;

  length.addEventListener('change', () => {
    const proposed = length.value;
    // A refused save may send no view. Keep the report of the saved value visible while waiting.
    length.value = confirmed;
    length.disabled = true;
    pending = postIntent('set-recent-conversation-length', { value: proposed });
  });

  return {
    show(view) {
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
      if (answer.id !== pending) {
        return false;
      }
      pending = null;
      length.disabled = false;
      return true;
    },
  };
}

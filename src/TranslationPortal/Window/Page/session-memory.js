'use strict';

// Session's Conversation memory card (G24, P7): how many utterances it holds, the limit chosen inline, and why the
// 4,000-character budget let utterances go. The limit saves through the same set-recent-conversation-length intent as
// General's control: the list shows only the saved value, so a refused save leaves it as it was and the host's
// save-feedback says why (State: Settings). Zero shows as "Off" and stays choosable, so the user can turn it back on.
// The fullest Session column has no room for another line, so a budget eviction marks the count, which becomes a
// button opening the explanation anchored to it.
function makeSessionMemory(postIntent) {
  const row = document.querySelector('.recent-row');
  const count = document.getElementById('recent-conversation-count');
  const clear = document.getElementById('empty-conversation');

  const capButton = document.createElement('button');
  capButton.type = 'button';
  capButton.id = 'conversation-cap-info';
  capButton.className = 'recent-cap-count';
  capButton.setAttribute('aria-expanded', 'false');
  capButton.setAttribute('aria-controls', 'conversation-cap');
  capButton.hidden = true;
  const cap = document.createElement('span');
  cap.id = 'conversation-cap';
  cap.className = 'info-popover';
  cap.hidden = true;
  count.after(capButton, cap);
  const capPopover = window.tpOverlays.bindPopover(capButton, cap);

  const limit = document.createElement('select');
  limit.id = 'session-conversation-length';
  limit.className = 'select recent-limit';
  limit.setAttribute('aria-label', 'Conversation memory limit');
  limit.disabled = true;
  // The list draws its own chevron so it takes no more room than its value: the row keeps one line (conversation-memory.css).
  const limitBox = document.createElement('span');
  limitBox.className = 'recent-limit-box';
  const chevron = document.createElement('i');
  chevron.className = 'icon i-chevron';
  chevron.setAttribute('aria-hidden', 'true');
  limitBox.append(limit, chevron);
  row.insertBefore(limitBox, clear);

  let confirmed = null;
  const saves = makePendingSelect(limit, () => confirmed,
    (value) => postIntent('set-recent-conversation-length', { value }));

  function capWords(reason, budget) {
    const characters = Number(budget).toLocaleString('en-US');
    if (reason === 'oldest-dropped') {
      return `Earlier utterances were dropped to keep conversation memory within ${characters} characters.`;
    }
    if (reason === 'latest-too-long') {
      return `An utterance over ${characters} characters was too long for conversation memory, so it was dropped.`;
    }
    return '';
  }

  return {
    show(view) {
      const memory = view.recentConversation;
      if (!memory) {
        return;
      }
      if (confirmed === null) {
        for (let value = memory.minLength; value <= memory.maxLength; value++) {
          limit.add(new Option(value === 0 ? 'Off' : String(value), String(value)));
        }
        limit.disabled = false;
      }
      confirmed = String(memory.length);
      limit.value = confirmed;
      window.tpSelectTitle?.(limit);
      const words = capWords(memory.capEviction, memory.maxTextLength);
      const told = words !== '' && memory.length > 0;
      count.textContent = memory.count + ' of';
      count.hidden = memory.length === 0 || told;
      capButton.textContent = memory.count + ' of';
      capButton.setAttribute('aria-label', `${memory.count} remembered. Why some were dropped`);
      cap.textContent = words;
      if (!told) {
        // A cleared reason takes its explanation with it, and focus moves to the list beside the count it marked.
        capPopover.close(false);
        if (capButton === document.activeElement) {
          limit.focus({ preventScroll: true });
        }
      }
      capButton.hidden = !told;
    },
    // The clear-memory hotkey, when assigned, is named in Clear's tooltip rather than as a chip: the card has no room (G11).
    showHotkey(words) {
      clear.title = words ? `Clear conversation memory (${words})` : 'Clear conversation memory';
    },
    answer: (answer) => saves.answer(answer),
  };
}

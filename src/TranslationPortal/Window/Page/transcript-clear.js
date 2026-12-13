'use strict';

// Whether the main window can empty the recent conversation (G24): the one rule for Session's Clear and for the
// transcript clear's "Also clear conversation memory". The host says so whenever emptying would change anything,
// an utterance in flight that could still enter included.
function canEmptyConversation(view) {
  return Boolean(view?.recentConversation?.canEmpty);
}

// Clear transcript (G18): the transcript head's Clear asks first in a popover anchored to it, saying how many finished
// entries go, that any still in progress stay, and that conversation memory stays unless the user ticks its box, which
// starts unticked on every open. Confirming sends one clear-transcript intent; the host removes the entries and says
// which (transcript-cleared), and the page removes them only then (transcript-withdrawal.js), so a reloaded page never
// shows a cleared entry again. The counts follow entries arriving and finishing while the popover is open.
function makeTranscriptClear({ shown, postIntent, element, focusAfterRemoval }) {
  const button = document.getElementById('clear-transcript');
  const popover = element('div', 'info-popover clear-popover');
  popover.id = 'clear-transcript-confirm';
  popover.setAttribute('role', 'group');
  popover.setAttribute('aria-label', 'Clear transcript');
  popover.hidden = true;
  const question = element('p', 'clear-question');
  question.id = 'clear-transcript-question';
  const stays = element('p', 'clear-note');
  stays.id = 'clear-transcript-stays';
  const memory = element('label', 'clear-memory');
  const memoryBox = element('input');
  memoryBox.type = 'checkbox';
  memoryBox.id = 'clear-transcript-memory';
  memory.append(memoryBox, element('span', null, 'Also clear conversation memory'));
  const actions = element('div', 'clear-actions');
  const cancel = element('button', 'btn btn-small', 'Cancel');
  cancel.type = 'button';
  cancel.id = 'clear-transcript-cancel';
  const confirm = element('button', 'btn btn-small btn-danger-solid', 'Clear');
  confirm.type = 'button';
  confirm.id = 'clear-transcript-confirm-button';
  actions.append(cancel, confirm);
  popover.append(question, stays, memory, actions);
  document.body.append(popover);
  button.setAttribute('aria-expanded', 'false');
  button.setAttribute('aria-controls', popover.id);
  let memoryHeld = false;

  const control = window.tpOverlays.bindPopover(button, popover, () => {
    memoryBox.checked = false;
    render();
    cancel.focus();
  });

  function counts() {
    let finished = 0;
    for (const each of shown.values()) if (each.entry.outcome !== null && each.entry.outcome !== undefined) finished++;
    return { finished, active: shown.size - finished };
  }

  function render() {
    const { finished, active } = counts();
    question.textContent = finished === 1 ? 'Clear 1 finished entry?' : 'Clear ' + finished + ' finished entries?';
    stays.textContent = (active === 0 ? '' : active === 1 ? '1 entry still in progress stays. ' : active + ' entries still in progress stay. ')
      + 'Conversation memory stays unless you clear it too.';
    // Focus on the box as it is disabled would close the confirmation (focus leaving it): it moves to Cancel first.
    if (!memoryHeld && document.activeElement === memoryBox) cancel.focus();
    memoryBox.disabled = !memoryHeld;
    if (!memoryHeld) memoryBox.checked = false;
    confirm.disabled = finished === 0;
  }

  // After every message, once the entries it brought or removed are on the page.
  function sync() {
    const { finished } = counts();
    if (!popover.hidden) {
      render();
      return;
    }
    const focused = document.activeElement === button;
    button.disabled = finished === 0;
    // A keyboard user on Clear when nothing is left to clear keeps focus on a control still shown.
    if (focused && button.disabled) focusAfterRemoval();
  }

  cancel.addEventListener('click', () => control.close(true));
  confirm.addEventListener('click', () => {
    postIntent('clear-transcript', memoryBox.checked ? { emptyConversation: 'true' } : {});
    control.close(true);
  });

  return {
    received(message) {
      if (message.type === 'view') memoryHeld = canEmptyConversation(message);
      sync();
    },
  };
}

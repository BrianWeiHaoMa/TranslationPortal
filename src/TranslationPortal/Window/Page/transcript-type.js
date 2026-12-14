'use strict';

// Type to speak (G7, G29): at the bottom of the transcript pane, on Session and in the dock beside a view, while
// translating or in a headphone test, a bar opens a one-line field whose line the host speaks as an outgoing utterance. Sending waits for
// the host's outgoing.canSayText, so a test still being prepared shows the field but sends nothing. One line is in
// flight at a time; its answer, matched by the intent's id, clears the field only if it still holds that line, and a
// refusal keeps it with the reason beside it. Enter during an input method's composition commits the composition,
// never sends. Escape or the close button folds the field back to the bar.
function makeTranscriptType({ transcriptPane, postIntent }) {
  const bar = document.createElement('div');
  bar.className = 'transcript-type';
  bar.id = 'transcript-type';
  bar.hidden = true;

  const open = document.createElement('button');
  open.type = 'button';
  open.className = 'btn btn-small btn-ghost transcript-type-open';
  open.id = 'transcript-type-open';
  open.setAttribute('aria-expanded', 'false');
  open.setAttribute('aria-controls', 'transcript-type-field');
  open.append(icon('i-keyboard'), text('Type to speak'));

  const field = document.createElement('div');
  field.className = 'transcript-type-field';
  field.id = 'transcript-type-field';
  field.hidden = true;
  const input = document.createElement('input');
  input.type = 'text';
  input.className = 'input transcript-type-input';
  input.id = 'transcript-type-input';
  // No length cap here: a pasted line too long reaches the host whole and is refused with its reason, never cut short.
  input.autocomplete = 'off';
  input.setAttribute('aria-label', 'Line to speak');
  input.setAttribute('aria-describedby', 'transcript-type-feedback');
  const send = document.createElement('button');
  send.type = 'button';
  send.className = 'btn btn-small btn-primary transcript-type-send';
  send.id = 'transcript-type-send';
  send.textContent = 'Send';
  const close = document.createElement('button');
  close.type = 'button';
  close.className = 'btn btn-small btn-ghost btn-icon transcript-type-close';
  close.id = 'transcript-type-close';
  close.setAttribute('aria-label', 'Close Type to speak');
  close.title = 'Close (Esc)';
  close.append(icon('i-close'));
  field.append(input, send, close);

  const feedback = document.createElement('p');
  feedback.className = 'transcript-type-feedback';
  feedback.id = 'transcript-type-feedback';
  feedback.setAttribute('role', 'status');
  feedback.hidden = true;

  bar.append(open, field, feedback);
  transcriptPane.append(bar);
  new ResizeObserver(leftLayout).observe(bar);

  let shown = false;
  let ready = false;
  let testing = false;
  let translating = false;
  let expanded = false;
  // The id and text of the line awaiting its answer, or null.
  let pending = null;

  function icon(name) {
    const made = document.createElement('i');
    made.className = 'icon ' + name;
    made.setAttribute('aria-hidden', 'true');
    return made;
  }

  function text(words) {
    const made = document.createElement('span');
    made.textContent = words;
    return made;
  }

  function canSend() {
    return shown && ready && pending === null && input.value.trim() !== '';
  }

  function sync() {
    const hadFocus = bar.contains(document.activeElement);
    bar.hidden = !shown;
    open.hidden = expanded;
    open.setAttribute('aria-expanded', String(expanded));
    field.hidden = !expanded;
    send.disabled = !canSend();
    feedback.hidden = !expanded || feedback.textContent === '';
    input.placeholder = ready ? 'Type a line to speak' : testing ? 'Ready once the headphone test starts' : 'Not ready to speak';
    // A bar leaving while in use hands focus to the mode now on, never to the page itself.
    if (hadFocus && !shown) handFocusOn();
  }

  // A bar in use that the layout put away (the dock below a view keeps none: transcript-type.css) hands focus on too.
  function leftLayout() {
    if (!bar.hidden && bar.offsetHeight === 0 && bar.contains(document.activeElement)) handFocusOn();
  }

  function handFocusOn() {
    document.querySelector('.mode [aria-pressed="true"]')?.focus({ preventScroll: true });
  }

  function say(words) {
    feedback.textContent = words;
  }

  function submit() {
    if (!canSend()) return;
    const line = input.value;
    say('');
    // A line from a test says so: should translating have begun meanwhile, the host refuses it rather than voice it to the call.
    pending = { id: postIntent('say-text', testing && !translating ? { text: line, test: 'true' } : { text: line }), line };
    sync();
    input.focus({ preventScroll: true });
  }

  function expand() {
    expanded = true;
    sync();
    input.focus({ preventScroll: true });
  }

  function collapse() {
    expanded = false;
    sync();
    open.focus({ preventScroll: true });
  }

  open.addEventListener('click', expand);
  close.addEventListener('click', collapse);
  send.addEventListener('click', submit);
  input.addEventListener('input', () => {
    say('');
    sync();
  });
  input.addEventListener('keydown', (event) => {
    // An input method's Enter commits its composition (keyCode 229 where isComposing is not reported): left to it.
    if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    submit();
  });
  field.addEventListener('keydown', (event) => {
    if (event.key !== 'Escape' || event.isComposing) return;
    event.preventDefault();
    event.stopPropagation();
    collapse();
  });

  return {
    received(message) {
      if (message.type !== 'view') return;
      testing = message.headphoneTest.active;
      translating = message.outgoing.mode === 'translating';
      shown = translating || testing;
      ready = message.outgoing.canSayText === true;
      sync();
    },
    // Whether the answer was this bar's, which then says nothing elsewhere.
    answered(answer) {
      if (pending === null || answer.id !== pending.id) return false;
      const { line } = pending;
      pending = null;
      if (answer.accepted) {
        if (input.value === line) input.value = '';
      } else {
        say(answer.reason || 'The line was not spoken.');
      }
      sync();
      return true;
    },
  };
}

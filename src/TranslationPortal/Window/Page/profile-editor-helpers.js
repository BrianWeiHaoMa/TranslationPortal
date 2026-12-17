'use strict';

// The profile editor's quick ways to fill its fields (G16, G17, L6): Swap languages between the two pickers; a new
// profile's name suggested from its pair while the user has not written their own; starter examples for an empty
// context; and Names & terms, which writes one line per name into the context. None is a field of the profile: only
// what reaches the name, the pickers or the context is part of the draft, so text left in the term boxes is never saved
// and never asks "Discard changes?".
const profileContextStarters = [
  ['gaming', 'Gaming call', 'We are playing an online game together. Keep callouts short, quick and casual.'],
  ['work', 'Work meeting', 'A work meeting with colleagues. Use a polite, professional tone.'],
  ['casual', 'Casual chat', 'A relaxed chat between friends. Keep it casual and natural.'],
  ['practice', 'Practice', 'I am practising this language with a friend. Keep the wording simple and natural.'],
];

// The heading the term lines gather under in the context; one heading however many names are added.
const profileTermsHeading = 'Names & terms:';

function profileTermLine(heard, sayAs) {
  return sayAs ? '- ' + heard + ' → ' + sayAs : '- ' + heard + ' (keep exact name)';
}

// The context with the line added at the end of its Names & terms section, or under a new heading at its end.
function contextWithTerm(text, line) {
  const lines = text.split('\n');
  const at = lines.findIndex((each) => each.trim() === profileTermsHeading);
  if (at < 0) {
    return text + (text === '' || text.endsWith('\n') ? '' : '\n') + profileTermsHeading + '\n' + line;
  }
  let end = at + 1;
  while (end < lines.length && lines[end].startsWith('- ')) end++;
  lines.splice(end, 0, line);
  return lines.join('\n');
}

function makeProfileEditorHelpers({ getState, name, userLanguage, callLanguage, context, isNew }) {
  const make = (tag, className, id) => {
    const element = document.createElement(tag);
    if (className) element.className = className;
    if (id) element.id = id;
    return element;
  };

  const swap = make('button', 'btn btn-icon profile-swap', 'swap-profile-languages');
  swap.type = 'button';
  swap.textContent = '⇄';
  swap.title = 'Swap languages';
  swap.setAttribute('aria-label', 'Swap languages');
  userLanguage.closest('.field').after(swap);

  const starters = make('div', 'profile-context-starters', 'profile-context-starters');
  starters.setAttribute('role', 'group');
  starters.setAttribute('aria-labelledby', 'profile-context-starters-label');
  const startersLabel = make('span', 'hint', 'profile-context-starters-label');
  startersLabel.textContent = 'Examples:';
  starters.append(startersLabel);
  const starterButtons = profileContextStarters.map(([key, label, text]) => {
    const button = make('button', 'btn btn-small', 'profile-starter-' + key);
    button.type = 'button';
    button.textContent = label;
    button.title = text;
    button.addEventListener('click', () => {
      context.value = text;
      context.dispatchEvent(new Event('input', { bubbles: true }));
      context.focus();
      context.setSelectionRange(text.length, text.length);
    });
    starters.append(button);
    return button;
  });

  const terms = make('div', 'profile-terms', 'profile-terms');
  terms.setAttribute('role', 'group');
  terms.setAttribute('aria-labelledby', 'profile-terms-label');
  const termsLabel = make('span', 'field-label', 'profile-terms-label');
  termsLabel.textContent = 'Names & terms';
  const heard = make('input', 'input', 'profile-term-heard');
  heard.type = 'text';
  heard.placeholder = 'Name or term';
  heard.setAttribute('aria-label', 'Name or term');
  const arrow = make('span', 'profile-term-arrow');
  arrow.textContent = '→';
  arrow.setAttribute('aria-hidden', 'true');
  const sayAs = make('input', 'input', 'profile-term-as');
  sayAs.type = 'text';
  sayAs.placeholder = 'Say as (optional)';
  sayAs.setAttribute('aria-label', 'Say it as, or leave empty to keep the exact name');
  const add = make('button', 'btn', 'add-profile-term');
  add.type = 'button';
  const plus = make('i', 'icon i-plus');
  plus.setAttribute('aria-hidden', 'true');
  add.append(plus, 'Add');
  // The counter under the context says how much room is left when the line would not fit.
  add.setAttribute('aria-describedby', 'profile-context-limit');
  terms.append(termsLabel, heard, arrow, sayAs, add);

  // The examples share the context label's row and Names & terms has one row under the context. Both keep their place
  // while hidden, so their coming and going moves neither the fields below nor Save.
  const field = context.closest('.field');
  const head = make('div', 'profile-context-head');
  field.querySelector('.field-label').before(head);
  head.append(field.querySelector('.field-label'), starters);
  field.append(terms);

  // Whether the name holds what the user typed, rather than nothing or the suggestion.
  let written = false;
  let busy = false;

  // A new profile's name follows its pair until the user types one of their own, and again once they empty it.
  function suggestName() {
    if (!isNew() || written) {
      return;
    }
    const state = getState();
    const languages = state?.languages ?? [];
    const base = userLanguage.value && callLanguage.value
      ? languageWords(languages, userLanguage.value) + ' → ' + languageWords(languages, callLanguage.value) : '';
    name.value = suggestDistinctProfileName(state?.items, base);
  }

  // The context the term would leave, or null when there is no term to add.
  function contextAfterTerm() {
    const term = heard.value.trim();
    return term ? contextWithTerm(context.value, profileTermLine(term, sayAs.value.trim())) : null;
  }

  function update(saving) {
    busy = saving;
    const state = getState();
    const revoices = isSameLanguageProfile({ userLanguage: userLanguage.value, callLanguage: callLanguage.value });
    swap.disabled = saving || !state || state.languages.length === 0 || userLanguage.value === callLanguage.value;
    // Examples suit a context still to be written for a pair that translates.
    const translates = Boolean(userLanguage.value && callLanguage.value) && !revoices;
    starters.classList.toggle('is-unsaid', !translates || context.value !== '');
    terms.classList.toggle('is-unsaid', revoices);
    for (const button of starterButtons) button.disabled = saving;
    heard.disabled = sayAs.disabled = saving;
    const after = contextAfterTerm();
    const tooLong = after !== null && state && after.length > state.contextLimit;
    add.disabled = saving || revoices || after === null || Boolean(tooLong);
    if (tooLong) {
      add.title = 'This line would take the context past its ' + state.contextLimit.toLocaleString('en-US') + ' characters.';
    } else {
      add.removeAttribute('title');
    }
  }

  function addTerm() {
    update(busy);
    if (add.disabled) {
      return;
    }
    const before = context.value;
    const after = contextAfterTerm();
    heard.value = sayAs.value = '';
    context.value = after;
    context.dispatchEvent(new Event('input', { bubbles: true }));
    // Toward the added line, which may stand in a Names & terms section above later paragraphs.
    let at = 0;
    while (at < before.length && before[at] === after[at]) at++;
    const share = (after.length - before.length + at) / after.length;
    context.scrollTop = Math.max(0, share * context.scrollHeight - context.clientHeight / 2);
    heard.focus();
  }

  swap.addEventListener('click', () => {
    if (swap.disabled) {
      return;
    }
    [userLanguage.value, callLanguage.value] = [callLanguage.value, userLanguage.value];
    window.tpSelectTitle(userLanguage);
    window.tpSelectTitle(callLanguage);
    // One change for the pair, as a pick makes: the name, the notes and Save follow it.
    callLanguage.dispatchEvent(new Event('change', { bubbles: true }));
  });
  name.addEventListener('input', () => {
    written = name.value !== '';
  });
  for (const select of [userLanguage, callLanguage]) {
    select.addEventListener('change', suggestName);
  }
  for (const box of [heard, sayAs]) {
    box.addEventListener('input', () => update(busy));
    // Enter adds the line; it never submits the editor's form, which would save and close it. An input method's Enter
    // commits its composition (keyCode 229 where isComposing is not reported): left to it.
    box.addEventListener('keydown', (event) => {
      if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
      event.preventDefault();
      addTerm();
    });
  }
  add.addEventListener('click', addTerm);

  return {
    update,
    // Each opening starts with empty term boxes and no suggestion yet.
    reset() {
      written = false;
      heard.value = sayAs.value = '';
    },
  };
}

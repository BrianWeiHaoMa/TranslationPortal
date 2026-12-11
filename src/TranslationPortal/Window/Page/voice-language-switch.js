'use strict';

// Voices' language switcher (G7, G29), in voiceLanguageOrder's order. While the engine offers few languages, each is a
// button. Beyond that, the buttons are the languages playing a role (or the first, with none), and every other language
// is one choice in a list after them, the governing profiles' first, so the switcher stays one row however many
// languages the engine offers.
const VOICE_LANGUAGE_BUTTONS_UP_TO = 5;

function makeVoiceLanguageSwitch(makeEl, pick) {
  const element = makeEl('div', 'voice-language-switch');
  element.setAttribute('role', 'group');
  element.setAttribute('aria-label', 'Voice language');
  const others = makeEl('select', 'select voice-language-others');
  others.id = 'voice-language-others';
  others.setAttribute('aria-label', 'More voice languages');
  others.addEventListener('change', () => pick(others.value));
  // Map of language code -> its button; and the codes the list holds.
  const buttons = new Map();
  let listed = [];
  let shownOrder = '';
  // The language whose card shows; until the user picks one, the first in the switcher's order.
  let shown = null;
  let picked = false;

  function button(language, role, cut) {
    const choice = makeEl('button', 'voice-language-choice');
    choice.type = 'button';
    choice.id = 'voice-language-' + language.language;
    choice.dataset.language = language.language;
    choice.append(makeEl('span', 'voice-language-name', language.label));
    if (role) {
      choice.append(makeEl('span', 'voice-language-role', '· ' + role));
    }
    if (cut) {
      // Beside the list a button can be cut; its title keeps it whole.
      choice.title = choice.textContent;
    }
    choice.addEventListener('click', () => pick(language.language));
    return choice;
  }

  function render(catalogue, profiles) {
    const order = voiceLanguageOrder(catalogue, profiles);
    const few = order.length <= VOICE_LANGUAGE_BUTTONS_UP_TO;
    const roles = order.filter(({ role }) => role);
    const first = few ? order : roles.length > 0 ? roles : order.slice(0, 1);
    const rest = order.filter((each) => !first.includes(each));
    const key = JSON.stringify([first, rest].map((part) => part.map(({ language, role }) => [language.language, language.label, role])));
    if (key !== shownOrder) {
      shownOrder = key;
      const focused = element.contains(document.activeElement) ? document.activeElement : null;
      const focusedCode = focused === others ? 'others' : focused?.dataset.language;
      buttons.clear();
      const children = first.map(({ language, role }) => {
        const choice = button(language, role, !few);
        buttons.set(language.language, choice);
        return choice;
      });
      listed = rest.map(({ language }) => language.language);
      if (rest.length > 0) {
        const prompt = new Option(rest.length + ' more languages', '');
        prompt.disabled = true;
        others.replaceChildren(prompt, ...rest.map(({ language }) => new Option(language.label, language.language)));
        children.push(others);
      }
      element.replaceChildren(...children);
      (focusedCode === 'others' && rest.length > 0 ? others : buttons.get(focusedCode))?.focus({ preventScroll: true });
    }
    if (!picked || !has(shown)) {
      shown = order[0]?.language.language ?? null;
    }
  }

  function has(code) {
    return buttons.has(code) || listed.includes(code);
  }

  // The switcher as the shown language stands: its button pressed, or the list showing it.
  function show() {
    for (const [code, choice] of buttons) {
      choice.setAttribute('aria-pressed', String(code === shown));
    }
    const inList = listed.includes(shown);
    others.value = inList ? shown : '';
    others.classList.toggle('is-active', inList);
    window.tpSelectTitle?.(others);
  }

  return {
    element,
    render,
    show,
    shown: () => shown,
    // Shows the language when the switcher offers it; says whether it did.
    set(code) {
      if (!has(code)) {
        return false;
      }
      picked = true;
      shown = code;
      return true;
    },
    // The control that reaches a language: its button, or the list.
    control: (code) => buttons.get(code) ?? (listed.includes(code) ? others : null),
  };
}

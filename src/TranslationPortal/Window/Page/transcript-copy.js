'use strict';

// The transcript's copy controls (G18). An entry's Copy opens a menu naming its languages, Both lines and one item per
// text, each with a one-line preview; an entry with one text copies it at once. The transcript's Copy opens Whole run,
// one item per language the run holds, and As shown. Every choice but As shown puts plain text on the clipboard, each
// text matched to a language by the language its utterance was stamped with, never by which of its texts it is, so an
// incoming entry's translation is the user's language. The words come from transcript-text.js; the result shows on the
// button that was used. The menus are shell-overlays.js popovers, which any arriving entry closes (page.js).
function makeTranscriptCopy({ element, copyToClipboard, languageName, entries }) {
  const transcriptButton = document.getElementById('copy-transcript');
  // Until the run's first entry there is nothing to copy; the button says so by hover and to a screen reader (G18).
  const nothingYet = 'Nothing to copy: the transcript holds nothing yet.';
  transcriptButton.title = nothingYet;
  const latestCopies = new WeakMap();
  // Each entry's Copy, by button: the entry revision it copies and its menu's control.
  const rows = new WeakMap();
  let profiles = null;

  function makeIcon(name) {
    const icon = element('i', 'icon ' + name);
    icon.setAttribute('aria-hidden', 'true');
    return icon;
  }

  // A labelled button says the result in its label; an icon button (an entry's) swaps its icon and keeps its name in its title.
  function copyText(button, text) {
    const label = button.querySelector('span');
    const action = button.dataset.copyAction;
    function restoreAction() {
      if (label) {
        label.textContent = 'Copy';
        button.removeAttribute('title');
      } else {
        button.title = action;
      }
      button.setAttribute('aria-label', action);
      button.classList.remove('is-error', 'is-copied');
    }
    restoreAction();
    const write = Symbol();
    latestCopies.set(button, write);
    copyToClipboard(text, 'Copied', (words, failed, reason) => {
      if (latestCopies.get(button) !== write) {
        return;
      }
      if (label) {
        label.textContent = words;
      }
      button.setAttribute('aria-label', action + '. ' + words + (failed ? ' ' + reason : ''));
      if (failed) {
        latestCopies.delete(button);
        button.title = reason;
        button.classList.add('is-error');
      } else {
        if (!label) {
          button.title = words;
        }
        button.classList.add('is-copied');
        setTimeout(() => {
          if (latestCopies.get(button) === write) {
            latestCopies.delete(button);
            restoreAction();
          }
        }, 1500);
      }
    });
  }

  // The governing profiles' languages, outgoing then incoming, each user's language before its call's: the order the
  // menus name languages in, any other language a run holds (an earlier profile's) following in the order first met.
  function orderLanguages(languages) {
    const selected = profiles?.items.find((profile) => profile.id === profiles.selectedId);
    const incoming = profiles?.items.find((profile) => profile.id === profiles.incomingId);
    const order = [selected?.userLanguage, selected?.callLanguage, incoming?.userLanguage, incoming?.callLanguage].filter(Boolean);
    const rank = (language) => (order.includes(language) ? order.indexOf(language) : order.length);
    return [...new Set(languages)].sort((one, other) => rank(one) - rank(other));
  }

  // An entry's menu choices, or null when Copy copies at once: fewer than two plain lines, or no text with a language.
  function rowChoices(entry) {
    const plain = transcriptPlainLines(entry);
    const lines = transcriptLanguageLines(entry).filter((line) => line.language);
    if (plain.length < 2 || lines.length === 0) {
      return null;
    }
    const languages = orderLanguages(lines.map((line) => line.language));
    return [
      { key: 'both', label: 'Both lines', detail: plain.join(' · '), text: () => plain.join('\n') },
      ...languages.map((language) => {
        const text = lines.find((line) => line.language === language).text;
        return { key: language, label: languageName(language), detail: text, lang: language, text: () => text };
      }),
    ];
  }

  // What an entry's Copy copies at once: its one plain line, or with none (still being recognized, or discarded before
  // any text) the entry as shown, its direction and stage.
  function directText(entry) {
    const plain = transcriptPlainLines(entry);
    return plain.length > 0 ? plain.join('\n') : transcriptEntryText(entry);
  }

  function transcriptChoices() {
    const all = entries();
    const languages = orderLanguages(all.flatMap((entry) => transcriptLanguageLines(entry).map((line) => line.language).filter(Boolean)));
    const withText = all.filter((entry) => transcriptPlainLines(entry).length > 0).length;
    const spread = languages.length === 2 ? 'Both languages, ' : languages.length > 2 ? 'Every language, ' : '';
    const whole = withText === 0 ? [] : [{
      key: 'whole', label: 'Whole run', detail: spread + withText + (withText === 1 ? ' entry' : ' entries'),
      text: () => transcriptPlainText(entries()),
    }];
    return [
      ...whole,
      ...languages.map((language) => ({
        key: 'only-' + language, label: languageName(language) + ' only', detail: 'One line per entry',
        text: () => transcriptLanguageText(entries(), language),
      })),
      { key: 'as-shown', label: 'As shown', detail: 'With direction, outcome and delay', text: () => transcriptText(entries()), rule: true },
    ];
  }

  function renderMenu(menu, button, choices, close) {
    const list = element('div', 'menu');
    for (const choice of choices) {
      if (choice.rule && list.children.length > 0) {
        list.append(element('div', 'menu-rule'));
      }
      const item = element('button', 'menu-item');
      item.type = 'button';
      item.id = button.id + '-' + choice.key;
      item.setAttribute('role', 'menuitem');
      const detail = element('span', 'end', choice.detail);
      detail.title = choice.detail;
      // A preview in its own language takes that language's glyph shapes, as the row's text does (G4).
      if (choice.lang) {
        detail.lang = choice.lang;
      }
      item.append(element('span', 'menu-item-name', choice.label), detail);
      item.addEventListener('click', () => {
        const text = choice.text();
        close(true);
        copyText(button, text);
      });
      list.append(item);
    }
    menu.replaceChildren(list);
  }

  // Menus sit in the body, outside the transcript pane, which clips and contains what is inside it.
  function makeMenu(button, label) {
    const menu = element('div', 'chip-menu copy-menu');
    menu.id = button.id + '-menu';
    menu.setAttribute('role', 'menu');
    menu.setAttribute('aria-label', label);
    menu.hidden = true;
    document.body.append(menu);
    button.setAttribute('aria-controls', menu.id);
    return menu;
  }

  const transcriptMenu = makeMenu(transcriptButton, 'Copy transcript');
  transcriptButton.setAttribute('aria-haspopup', 'menu');
  transcriptButton.setAttribute('aria-expanded', 'false');
  const transcriptControl = window.tpOverlays.bindChipMenu(transcriptButton, transcriptMenu,
    () => renderMenu(transcriptMenu, transcriptButton, transcriptChoices(), transcriptControl.close));

  // The entry's Copy, made on its first revision and kept through later ones so a pending result and keyboard focus
  // stay on it; whether it opens a menu follows the revision it now copies.
  function rowCopy(entry, existing) {
    let button = existing;
    if (!button) {
      button = element('button', 'btn btn-small btn-ghost entry-copy');
      button.type = 'button';
      button.id = 'entry-' + entry.number + '-copy';
      button.dataset.copyAction = 'Copy this entry';
      button.setAttribute('aria-label', button.dataset.copyAction);
      button.title = button.dataset.copyAction;
      button.append(makeIcon('i-copy'));
      const menu = makeMenu(button, 'Copy this entry');
      const row = { entry, control: null };
      rows.set(button, row);
      row.control = window.tpOverlays.bindChipMenu(button, menu,
        () => renderMenu(menu, button, rowChoices(row.entry) ?? [], row.control.close),
        { canOpen: () => rowChoices(row.entry) !== null });
      button.addEventListener('click', () => {
        if (rowChoices(row.entry) === null) {
          copyText(button, directText(row.entry));
        }
      });
    }
    rows.get(button).entry = entry;
    if (rowChoices(entry) === null) {
      button.removeAttribute('aria-haspopup');
      button.removeAttribute('aria-expanded');
    } else if (!button.hasAttribute('aria-haspopup')) {
      button.setAttribute('aria-haspopup', 'menu');
      button.setAttribute('aria-expanded', 'false');
    }
    return button;
  }

  // A row that left the list (G18) takes its menu out of the body with it.
  function rowGone(row) {
    const button = row.querySelector('.entry-copy');
    if (!rows.has(button)) return;
    rows.get(button).control.close();
    rows.delete(button);
    document.getElementById(button.getAttribute('aria-controls'))?.remove();
  }

  return {
    rowCopy,
    rowGone,
    show(view) {
      profiles = view.profiles;
    },
    // The run's first entry arrived: the transcript's Copy is offered, without the words saying why it was not.
    offer() {
      if (transcriptButton.disabled) {
        transcriptButton.disabled = false;
        transcriptButton.removeAttribute('title');
      }
    },
  };
}

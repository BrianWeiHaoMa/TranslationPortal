'use strict';

// The header's Engine chip and its menu (G1): the selected engine and whether it is local or cloud are always shown, and
// an engine that is not ready says its short cause after that kind on the same line, so the kind tag means only the kind.

// Leads to an engine's readying control in Engines (its key entry, check/replace button, model download, or row),
// shared by the header Engine menu and the tray menu's Engine submenu.
function openEngineToReady(engineName) {
  if (typeof engineName !== 'string' || !engineStates.list().some((item) => item.name === engineName)) {
    return;
  }
  openViewAtControl('engines-view', ['#' + engineName + '-key', '#retry-' + engineName + '-key', '#check-' + engineName + '-key',
    '#replace-' + engineName + '-key', '#download-' + engineName + '-models', '#' + engineName + '-engine-row'], undefined, 'engine');
}

// `choose(name)` selects an engine; `show(state)` takes { engine: the view's engine, effective, saved, choosing }. Each
// engine's readiness, cause and caution come from engineStates, in the host's order.
function makeEngineChip(choose) {
  const chip = document.getElementById('engine-chip');
  const menu = document.getElementById('engine-menu');
  const icon = document.getElementById('engine-icon');
  const name = document.getElementById('engine-name');
  const kind = document.getElementById('engine-kind');
  const readiness = document.getElementById('engine-readiness');
  let state = null;
  let renderedMenuState = null;
  const setWords = () => engineStates.modelSetName() ? engineStates.modelSetName() + ' model set' : '';
  // A narrow menu cuts a row's cause and set words with a sign so its end tag shows whole; its title keeps them whole.
  const rowTitle = (text, cause, detail) => [text, cause, detail].filter(Boolean).join(' · ');

  // `cause`: an unready engine's cause or a ready one's caution; `detail`: neutral words, the ready local set in use.
  // `waiting`: a choice's save is running; the item stays focusable but does nothing (tpOverlays.bindChipMenu's rule).
  function menuButton(id, iconClass, text, cause, detail, endText, endTagClass, selected, disabled, onClick, waiting = false) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'menu-item' + (selected ? ' is-selected' : '');
    btn.setAttribute('role', 'menuitem');
    btn.id = id;
    btn.disabled = disabled && !waiting;
    if (waiting) {
      btn.setAttribute('aria-disabled', 'true');
    }
    const glyph = document.createElement('i');
    glyph.className = 'icon ' + iconClass;
    glyph.setAttribute('aria-hidden', 'true');
    const label = document.createElement('span');
    label.className = 'menu-item-name';
    label.textContent = text;
    btn.append(glyph, label);
    for (const [className, words] of [['menu-cause', cause], ['menu-detail', detail]]) {
      if (words) {
        const span = document.createElement('span');
        span.className = className;
        span.textContent = words;
        btn.append(span);
      }
    }
    if (cause || detail) {
      btn.title = rowTitle(text, cause, detail);
    }
    if (endText) {
      const end = document.createElement('span');
      end.className = 'end';
      const tag = document.createElement('span');
      tag.className = 'tag ' + endTagClass;
      tag.textContent = endText;
      end.append(tag);
      btn.append(end);
    }
    btn.addEventListener('click', onClick);
    return btn;
  }

  function renderMenu() {
    if (state === null) {
      return;
    }
    const { effective, saved, choosing } = state;
    const engines = engineStates.list();
    const causeOf = name => engineStates.isReady(name) ? engineStates.caution(name) : engineStates.cause(name) || 'Not ready';
    // A ready local engine names its model set in use here, never on the chip's resting line (G1).
    const detailOf = name => engineStates.isReady(name) && engineStates.find(name)?.isLocal ? setWords() : '';
    // Progress reports must leave a pressed button in place until the user's click or Space release, so a cause alone
    // rewords its row in place; anything else the rows show rebuilds them.
    const menuState = JSON.stringify([effective, saved, choosing,
      engines.map(item => [item.name, item.label, item.isLocal, engineStates.isReady(item.name), engineStates.caution(item.name)]), setWords()]);
    if (menuState === renderedMenuState) {
      for (const item of engines) {
        const cause = menu.querySelector('#engine-menu-' + item.name + ' .menu-cause');
        const words = causeOf(item.name);
        if (cause && cause.textContent !== words) {
          cause.textContent = words;
          cause.parentElement.title = rowTitle(item.label, words, detailOf(item.name));
        }
      }
      return;
    }
    renderedMenuState = menuState;
    const box = document.createElement('div');
    box.className = 'menu';
    const label = document.createElement('div');
    label.className = 'menu-label';
    label.textContent = 'Engines';
    box.append(label);

    for (const item of engines) {
      const isReady = engineStates.isReady(item.name);
      const selected = item.name === effective;
      const pending = item.name === saved && !selected;
      const keepSelected = selected && item.name !== saved;
      const tagText = pending ? 'Preparing…' : keepSelected ? 'Keep selected' : item.isLocal ? 'Local' : 'Cloud';
      const tagClass = pending ? 'tag-warn' : keepSelected ? 'tag-ready' : item.isLocal ? 'tag-local' : 'tag-cloud';
      const disabled = effective === null || (isReady && item.name === saved);
      box.append(menuButton(
        'engine-menu-' + item.name,
        selected ? 'i-check' : item.isLocal ? 'i-engine' : 'i-cloud',
        item.label,
        causeOf(item.name),
        detailOf(item.name),
        tagText,
        tagClass,
        selected,
        disabled,
        () => {
          // A choice keeps the menu open; an unready engine goes to what readies it in its detail in Engines, the
          // comparison closed if it shows.
          if (isReady || keepSelected) {
            choose(item.name);
            return;
          }
          menuControl.close(false);
          openEngineToReady(item.name);
        },
        choosing && !disabled,
      ));
    }

    const rule = document.createElement('div');
    rule.className = 'menu-rule';
    box.append(rule);
    box.append(menuButton('engine-menu-manage', 'i-engine', 'Manage engines…', '', '', '', '', false, false, () => {
      menuControl.close(false);
      window.tpShell.leaveView(() => window.tpShell.openView('engines-view', true));
    }));
    const note = document.createElement('p');
    note.className = 'menu-note';
    note.textContent = 'Applies from the next utterance and clears conversation memory.';
    box.append(note);
    menu.replaceChildren(box);
  }

  const menuControl = window.tpOverlays.bindChipMenu(chip, menu, renderMenu);

  return {
    show(next) {
      state = next;
      const engine = next.engine;
      if (engine) {
        icon.className = 'icon ' + (engine.isLocal ? 'i-engine' : 'i-cloud');
        name.textContent = engine.label;
        kind.textContent = engine.isLocal ? 'Local' : 'Cloud';
        kind.className = 'tag ' + (engine.isLocal ? 'is-local' : 'is-cloud');
        // The chip says the selected engine's caution only: another engine's unchecked key is not this one's.
        const words = engineStates.isReady(engine.name) ? engineStates.caution(engine.name) : engineStates.cause(engine.name) || 'Not ready';
        readiness.hidden = !words;
        readiness.textContent = words;
        // A narrow header cuts the cause, then a long name, with a sign: the words stay whole on hover and in the text read.
        chip.title = [engine.label, kind.textContent, words, engine.isLocal ? setWords() : ''].filter(Boolean).join(' · ');
      }
      menuControl.refresh();
    },
  };
}

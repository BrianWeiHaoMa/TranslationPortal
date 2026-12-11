'use strict';

// The header's Engine chip and its menu (G1): the selected engine and whether it is local or cloud are always shown, and
// an engine that is not ready says its short cause beside that kind, so the kind tag means only the kind.

// The one home of an engine's short unready cause (G21: local models downloaded, or a cloud key stored); empty when
// ready or not yet known.
function engineUnreadyCause(name, models, key) {
  if (name === 'gemini') {
    return key === null || key.stored ? '' : 'No key';
  }
  if (models === null || models.ready) {
    return '';
  }
  if (models.removing) {
    return 'Removing…';
  }
  if (models.arrivedBytes !== null) {
    return Math.floor(localModelsPercentValue(models)) + '%';
  }
  return models.failure !== null ? 'Failed' : 'Not downloaded';
}

// The one home of the word a ready engine carries as a caution (G3): a stored cloud key that could not be checked.
// Empty otherwise, and once the key is checked or removed.
function engineCaution(name, key) {
  return name === 'gemini' && key?.stored && key.checked === false ? 'Unchecked' : '';
}

// The engines the page offers, in the menu's order, each with what the window calls it.
const engineChoices = [
  { name: 'local', label: 'Local engine', icon: 'i-engine', kind: 'Local', kindClass: 'tag-local' },
  { name: 'gemini', label: 'Gemini', icon: 'i-cloud', kind: 'Cloud', kindClass: 'tag-cloud' },
];

// `choose(name)` selects an engine; `show(state)` takes { engine: the view's engine, effective, saved, choosing,
// ready: { local, gemini }, causes: { local, gemini }, cautions: { local, gemini } }.
function makeEngineChip(choose) {
  const chip = document.getElementById('engine-chip');
  const menu = document.getElementById('engine-menu');
  const icon = document.getElementById('engine-icon');
  const name = document.getElementById('engine-name');
  const kind = document.getElementById('engine-kind');
  const readiness = document.getElementById('engine-readiness');
  let state = null;
  let renderedMenuState = null;

  // `waiting`: a choice's save is running; the item stays focusable but does nothing (tpOverlays.bindChipMenu's rule).
  function menuButton(id, iconClass, text, detail, endText, endTagClass, selected, disabled, onClick, waiting = false) {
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
    btn.append(glyph, document.createTextNode(text));
    if (detail) {
      const cause = document.createElement('span');
      cause.className = 'menu-cause';
      cause.textContent = detail;
      btn.append(cause);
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
    const { effective, saved, choosing, ready, causes, cautions } = state;
    const detailOf = name => ready[name] ? cautions[name] : causes[name] || 'Not ready';
    // Progress reports must leave a pressed button in place until the user's click or Space release, so a cause alone
    // rewords its row in place; anything else the rows show rebuilds them.
    const menuState = JSON.stringify([effective, saved, choosing, ready, cautions]);
    if (menuState === renderedMenuState) {
      for (const item of engineChoices) {
        const cause = menu.querySelector('#engine-menu-' + item.name + ' .menu-cause');
        const words = detailOf(item.name);
        if (cause && cause.textContent !== words) {
          cause.textContent = words;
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

    for (const item of engineChoices) {
      const isReady = ready[item.name];
      const selected = item.name === effective;
      const pending = item.name === saved && !selected;
      const keepSelected = selected && item.name !== saved;
      const tagText = pending ? 'Preparing…' : keepSelected ? 'Keep selected' : item.kind;
      const tagClass = pending ? 'tag-warn' : keepSelected ? 'tag-ready' : item.kindClass;
      const cause = detailOf(item.name);
      const disabled = effective === null || (isReady && item.name === saved);
      box.append(menuButton(
        'engine-menu-' + item.name,
        selected ? 'i-check' : item.icon,
        item.label,
        cause,
        tagText,
        tagClass,
        selected,
        disabled,
        () => {
          // A choice keeps the menu open; an unready engine goes to Engines, where it is readied.
          if (isReady || keepSelected) {
            choose(item.name);
            return;
          }
          menuControl.close(false);
          window.tpShell.leaveView(() => window.tpShell.openView('engines-view', true));
        },
        choosing && !disabled,
      ));
    }

    const rule = document.createElement('div');
    rule.className = 'menu-rule';
    box.append(rule);
    box.append(menuButton('engine-menu-manage', 'i-engine', 'Manage engines…', '', '', '', false, false, () => {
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
        const words = engine.ready ? next.cautions[engine.name] : next.causes[engine.name] || 'Not ready';
        readiness.hidden = !words;
        readiness.textContent = words;
      }
      menuControl.refresh();
    },
  };
}

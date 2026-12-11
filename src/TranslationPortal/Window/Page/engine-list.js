'use strict';

// Engines' list: every engine the host registered, On this PC and Cloud providers, each row with its kind, a line of
// summary, its readiness in a word, and the Selected mark on the engine in effect (G1). Choosing a row only shows that
// engine's detail: it sends nothing and moves no mark. Rows are made once per engine and then only rewritten, so a
// message leaves the focus, the chosen row and the scroll place where they were.
function makeEngineList(list, onChoose) {
  const groups = {
    local: makeGroup('engine-group-local', 'On this PC'),
    cloud: makeGroup('engine-group-cloud', 'Cloud providers'),
  };
  const rows = new Map();
  let chosen = null;

  function makeGroup(id, words) {
    const group = document.createElement('div');
    group.className = 'engine-group';
    group.setAttribute('role', 'group');
    group.setAttribute('aria-labelledby', id + '-title');
    const title = document.createElement('h2');
    title.className = 'engine-group-title';
    title.id = id + '-title';
    title.textContent = words;
    const items = document.createElement('div');
    items.className = 'engine-group-rows';
    group.append(title, items);
    group.hidden = true;
    list.append(group);
    return { group, items };
  }

  function makeRow(engine) {
    const row = document.createElement('button');
    row.type = 'button';
    row.className = 'choice engine-row';
    row.id = engine.name + '-engine-row';
    row.dataset.engine = engine.name;
    row.setAttribute('aria-controls', engine.name + '-engine-card');
    row.innerHTML = '<span class="engine-row-line"><i class="icon" aria-hidden="true"></i><span class="engine-row-name"></span>'
      + '<span class="engine-row-mark is-selected-badge" hidden>Selected</span></span>'
      + '<span class="engine-row-line"><span class="tag"></span><span class="state engine-row-readiness"></span></span>'
      + '<span class="engine-row-summary"></span>';
    row.addEventListener('click', () => onChoose(engine.name));
    const group = engine.isLocal ? groups.local : groups.cloud;
    group.items.append(row);
    group.group.hidden = false;
    return row;
  }

  // The readiness in a word: Ready, Unchecked, or what the engine lacks (No key, Not downloaded, a percentage).
  function readinessOf(name) {
    if (engineStates.isReady(name)) {
      const caution = engineStates.caution(name);
      return [caution || 'Ready', caution ? 'caution' : 'ok'];
    }
    return [engineStates.cause(name) || 'Not ready', 'warn'];
  }

  // A word the row's width cuts keeps its whole text on hover; measured or not, as the view may be hidden.
  function setText(element, text) {
    element.textContent = text;
    element.title = text;
  }

  return {
    get chosen() {
      return chosen;
    },
    choose(name) {
      chosen = name;
      for (const [rowName, row] of rows) {
        row.setAttribute('aria-current', String(rowName === chosen));
      }
    },
    // `selected` is the engine the view says is in effect; `count` names a number of languages.
    show(selected) {
      for (const engine of engineStates.list()) {
        const row = rows.get(engine.name) ?? makeRow(engine);
        rows.set(engine.name, row);
        row.querySelector('.icon').className = 'icon ' + (engine.isLocal ? 'i-engine' : 'i-cloud');
        const tag = row.querySelector('.tag');
        tag.className = 'tag ' + (engine.isLocal ? 'tag-local' : 'tag-cloud');
        tag.textContent = engine.isLocal ? 'Local' : 'Cloud';
        const [word, look] = readinessOf(engine.name);
        const readiness = row.querySelector('.engine-row-readiness');
        readiness.className = 'state engine-row-readiness ' + look;
        const isSelected = engine.name === selected;
        row.querySelector('.engine-row-mark').hidden = !isSelected;
        row.setAttribute('aria-current', String(engine.name === chosen));
        const count = engine.languages.length;
        const summary = [engine.rows?.costInBrief, count + (count === 1 ? ' language' : ' languages')].filter(Boolean).join(' · ');
        setText(row.querySelector('.engine-row-name'), engine.label);
        setText(readiness, word);
        setText(row.querySelector('.engine-row-summary'), summary);
        row.setAttribute('aria-label', [engine.label, engine.isLocal ? 'Local' : 'Cloud', isSelected ? 'Selected' : '', word, summary].filter(Boolean).join(' · '));
      }
    },
  };
}

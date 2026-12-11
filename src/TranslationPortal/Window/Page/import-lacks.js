'use strict';

// General's lines after a confirmed import: what this PC still lacks of what the file chose, each with a button to the
// view that fixes it (G31, G21). They follow every view, so a line leaves once its lack is fixed, and the block ends when
// none is left, when the next export or import starts, or on dismissal. The page keeps them only while it stays loaded.
function makeImportLacks(focusReturn) {
  const panel = document.getElementById('import-lacks');
  const list = document.getElementById('import-lacks-list');
  const message = makeMessage(panel, 'what this PC still lacks', { focusReturn, onDismiss: () => { active = false; } });
  let active = false;
  let latestView = null;
  let rendered = '';

  function linesFor(view) {
    return [...setupLines(view), callAppSetupLine(view)].filter(line => line && !line.ready);
  }

  function lineRow(line) {
    const [, name] = fixingView(line.lack, line.offeredBy);
    const row = document.createElement('li');
    row.dataset.line = line.id;
    const words = document.createElement('span');
    words.className = 'import-lack-words';
    const label = document.createElement('strong');
    label.textContent = line.label;
    const detail = document.createElement('span');
    detail.className = 'import-lack-detail';
    detail.textContent = line.detail;
    words.append(label, detail);
    const fix = messageButton(name);
    fix.id = 'import-lack-' + line.id;
    fix.setAttribute('aria-label', 'Open ' + name + ' · ' + line.label);
    fix.addEventListener('click', () => openFix(line.lack, line.offeredBy));
    row.append(words, fix);
    return row;
  }

  function render() {
    const lines = active && latestView ? linesFor(latestView) : [];
    if (active && lines.length === 0) {
      active = false;
    }
    const signature = JSON.stringify(lines);
    if (signature !== rendered) {
      const focusedLine = list.contains(document.activeElement) ? document.activeElement.closest('li')?.dataset.line : null;
      list.replaceChildren(...lines.map(lineRow));
      rendered = signature;
      if (focusedLine && lines.length) {
        (list.querySelector(`[data-line="${focusedLine}"] button`) ?? panel.querySelector('.message-close')).focus({ preventScroll: true });
      } else if (focusedLine) {
        focusMessageReturn(focusReturn);
      }
    }
    message.show(lines.length > 0, false);
  }

  return {
    // An import was confirmed: name what this PC lacks from now on.
    start() {
      active = true;
      message.show(false, true);
      render();
    },
    // Another export or import began: what the earlier import lacked is no longer the question.
    end() {
      active = false;
      render();
    },
    show(view) {
      latestView = view;
      render();
    },
  };
}

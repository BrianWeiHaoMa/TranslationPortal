'use strict';

// When utterances on the engine in effect keep failing for the engine's own reasons while the other engine is ready, a
// calm banner offers the other engine; only the user's click selects it (G1, G19). And when a download this page saw
// running finishes while the user is elsewhere, a toast says the local engine is ready.

// The failures that switching engines can cure; "no speech" is the speaker's, not the engine's.
const engineFailureCauses = new Set(['provider unreachable', 'key rejected', 'engine error']);
const engineWords = { local: 'Local engine', gemini: 'Gemini' };

// The failed utterances on `engine` since its latest voiced or heard one, counted from the transcript as shown, each
// entry by its stamped engine (never the current selection) and once whatever its revisions: a page shown the whole
// transcript again after recovering counts what it counted before (G18). An entry on another engine, or one at or
// below `after`, ends any earlier streak.
function engineFailureStreak(shown, engine, after) {
  let count = 0;
  let latest = 0;
  let cause = null;
  const entries = [...shown.values()].map((item) => item.entry).sort((a, b) => a.number - b.number);
  for (const entry of entries) {
    if (entry.number <= after || entry.engine !== engine) {
      count = 0;
    } else if (entry.outcome === 'voiced' || entry.outcome === 'heard') {
      count = 0;
    } else if (entry.outcome === 'failed' && engineFailureCauses.has(entry.failure?.cause)) {
      count += 1;
      latest = entry.number;
      cause = entry.failure.cause;
    }
  }
  return { count, latest, cause };
}

function engineFailureTitle(engine, cause, count) {
  const name = engineWords[engine] ?? engine;
  const what = cause === 'provider unreachable'
    ? name + ' could not be reached'
    : cause === 'key rejected' ? 'Google rejected the Gemini key' : name + ' failed';
  return what + ' · ' + (count === 1 ? 'the last utterance was' : 'the last ' + count + ' utterances were') + ' not voiced';
}

// `choose(name)` selects an engine as the Engines cards do; `shown` is the page's map of entries shown; `isReady(name)`
// the engines' readiness (G21); `activeView()` the view open.
function makeEngineFallback(choose, shown, isReady, activeView, syncSetbacks) {
  const panel = document.createElement('section');
  panel.className = 'banner engine-fallback';
  panel.id = 'engine-fallback';
  panel.setAttribute('role', 'status');
  panel.hidden = true;
  const icon = document.createElement('i');
  icon.className = 'icon i-info';
  icon.setAttribute('aria-hidden', 'true');
  const body = document.createElement('div');
  body.className = 'banner-body';
  const title = document.createElement('p');
  title.className = 'banner-title';
  title.id = 'engine-fallback-title';
  const note = document.createElement('p');
  note.className = 'banner-text';
  note.textContent = 'Switching clears conversation memory.';
  const action = messageButton('');
  action.id = 'engine-fallback-switch';
  action.classList.add('message-retry');
  body.append(title, note, action);
  panel.append(icon, body);
  document.getElementById('setbacks').append(panel);
  const message = makeMessage(panel, 'offer of the other engine', { onDismiss: () => { dismissedAt = offered; syncSetbacks(); } });
  panel.querySelector('.message-close').id = 'engine-fallback-dismiss';

  let effective = null;
  let saved = null;
  // The highest entry number when the engine last changed: failures before it are another selection's.
  let changedAt = 0;
  let offered = 0;
  let dismissedAt = 0;
  let other = null;
  let downloadSeen = false;

  action.addEventListener('click', () => {
    dismissedAt = offered;
    message.show(false);
    syncSetbacks();
    choose(other);
  });

  function refresh() {
    other = effective === 'local' ? 'gemini' : effective === 'gemini' ? 'local' : null;
    const streak = effective === null ? { count: 0 } : engineFailureStreak(shown, effective, changedAt);
    const offer = other !== null && streak.count > 0 && saved === effective && isReady(other);
    offered = offer ? streak.latest : 0;
    if (offer) {
      const words = engineFailureTitle(effective, streak.cause, streak.count);
      if (title.textContent !== words) {
        title.textContent = words;
      }
      const label = other === 'local' ? 'Switch to Local engine' : 'Switch to Gemini';
      if (action.textContent !== label) {
        action.textContent = label;
      }
    }
    // A dismissal holds until a later failure on this engine.
    message.show(offer && streak.latest > dismissedAt, true);
    syncSetbacks();
  }

  return {
    refresh,
    show(view) {
      if (effective !== null && view.engine.name !== effective) {
        changedAt = Math.max(0, ...shown.keys());
      }
      effective = view.engine.name;
      saved = view.engine.savedName;
      refresh();
    },
    showModels(models) {
      if (models.arrivedBytes !== null) {
        downloadSeen = true;
      } else if (models.ready && downloadSeen) {
        downloadSeen = false;
        if (activeView() !== 'engines-view') {
          window.tpToasts.show('local-models', 'Local models downloaded · Local engine is ready.');
        }
      }
      refresh();
    },
  };
}

'use strict';

// The page shows only what the host sends it and keeps nothing between runs. It tells the host once it listens, sends
// each switch the user asks for as an intent, and shows the mode only as a view from the host says it is.
(() => {
  const webview = window.chrome && window.chrome.webview;
  const modeButtons = Array.from(document.querySelectorAll('.mode [data-mode]'));
  const outgoingNow = document.getElementById('outgoing-now');
  const engineName = document.getElementById('engine-name');
  const engineKind = document.getElementById('engine-kind');
  const refusal = document.getElementById('refusal');
  const waiting = document.getElementById('waiting');

  const nowWords = {
    'off': 'call hears nothing',
    'pass-through': 'call hears your own voice',
    'translating': 'call hears the translation',
  };

  let nextIntent = 1;

  function showView(view) {
    const mode = view.outgoing.mode;
    for (const button of modeButtons) {
      button.disabled = false;
      button.setAttribute('aria-pressed', String(button.dataset.mode === mode));
    }
    const ownVoice = mode === 'pass-through' || (mode === 'translating' && view.outgoing.carriesOwnVoice);
    outgoingNow.textContent = '· ' + (mode === 'translating' && ownVoice ? 'call hears your own voice and the translation' : nowWords[mode]);
    outgoingNow.className = 'now' + (mode === 'translating' ? ' is-translating' : '') + (ownVoice ? ' is-own-voice' : '');
    engineName.textContent = view.engine.label;
    engineKind.textContent = view.engine.isLocal ? 'Local' : 'Cloud';
    engineKind.className = 'tag ' + (view.engine.isLocal ? 'is-local' : 'is-cloud');
    waiting.hidden = true;
  }

  function showAnswer(answer) {
    refusal.hidden = answer.accepted;
    refusal.textContent = answer.accepted ? '' : answer.reason;
  }

  if (!webview) {
    waiting.textContent = 'This page runs inside TranslationPortal.';
    return;
  }

  webview.addEventListener('message', (event) => {
    const message = event.data;
    if (message.type === 'view') {
      showView(message);
    } else if (message.type === 'answer') {
      showAnswer(message);
    }
  });

  for (const button of modeButtons) {
    button.addEventListener('click', () => {
      webview.postMessage({ type: 'intent', id: nextIntent++, name: 'outgoing-mode', arguments: { mode: button.dataset.mode } });
    });
  }

  webview.postMessage({ type: 'loaded' });
})();

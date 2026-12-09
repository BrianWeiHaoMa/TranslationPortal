'use strict';

// Settings → General's About card: the version the host sends, where TranslationPortal keeps its files with the promise
// that nothing said in a call is kept (N3), and four ways in. The host opens README.txt, the third-party notices and the
// data folder by their fixed names, outside the app's job; the page names a target, never a path.
function makeAboutCard(postIntent, generalPage) {
  const card = document.createElement('section');
  card.className = 'card general-card about-card';
  card.setAttribute('aria-labelledby', 'about-title');
  card.innerHTML = '<div class="card-head"><i class="icon i-info" aria-hidden="true"></i><h2 id="about-title">About TranslationPortal</h2>'
    + '<span class="dim about-version" id="about-version"></span></div>'
    + '<p class="dim about-storage" id="about-storage">Your settings, cloud key and downloaded models are kept in '
    + '%LOCALAPPDATA%\\TranslationPortal. Nothing said in a call is ever written to a file.</p>'
    + '<div class="row general-actions">'
    + '<button type="button" class="btn" id="about-how-it-works" data-about-target="how-it-works">How it works</button>'
    + '<button type="button" class="btn" id="about-call-app">Set up a call app</button>'
    + '<button type="button" class="btn" id="about-data-folder" data-about-target="data-folder">Open data folder</button>'
    + '<button type="button" class="btn" id="about-notices" data-about-target="third-party-notices">Third-party notices</button>'
    + '</div><p class="note general-feedback" id="about-feedback" role="status" hidden></p>';
  generalPage.append(card);

  const version = card.querySelector('#about-version');
  const showFeedback = makeFeedback('about-feedback', 'about feedback');
  // Each open waiting for its answer, by intent id; what went wrong stays on the card beside the buttons.
  const pending = new Map();

  for (const button of card.querySelectorAll('[data-about-target]')) {
    button.addEventListener('click', () => {
      showFeedback('');
      pending.set(postIntent('open-about', { target: button.dataset.aboutTarget }), button);
    });
  }
  card.querySelector('#about-call-app').addEventListener('click', () => openMessageView('audio-devices-view', 'call-app-title'));

  return {
    // Every view carries the version the project stamps.
    show(view) {
      version.textContent = view.version ? 'Version ' + view.version : '';
    },
    answer(answer) {
      if (!pending.delete(answer.id)) {
        return false;
      }
      showFeedback(answer.accepted ? '' : answer.reason, { error: !answer.accepted, occurrence: answer.id });
      return true;
    },
  };
}

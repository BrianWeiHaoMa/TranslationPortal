'use strict';

// Session's Engine setup row while the local engine is selected and its chosen model set is not downloaded: what each
// engine means in a line of the host's own words (G1, G2, G3), that set's name, size, the free space and its reference
// hardware before any download or resume starts there (G2, L5, P5), the start itself, and the running download's
// progress, beside which setup goes on; beside them the way to Engines' model set choice (G1), and the way to a cloud
// provider instead (G3).
function makeEngineSetupRow(words, state, button) {
  const refusal = document.createElement('p');
  refusal.className = 'hint is-error';
  refusal.id = 'setup-engine-refusal';
  refusal.setAttribute('role', 'status');
  refusal.hidden = true;
  const progress = document.createElement('progress');
  progress.className = 'local-model-progress';
  progress.id = 'setup-engine-progress';
  progress.max = 100;
  progress.setAttribute('aria-label', 'Local model download');
  progress.hidden = true;
  const note = document.createElement('p');
  note.className = 'hint';
  note.id = 'setup-engine-note';
  note.hidden = true;
  const choice = document.createElement('ul');
  choice.className = 'setup-engine-choice';
  choice.id = 'setup-engine-choice';
  choice.setAttribute('aria-label', 'What each engine means');
  choice.hidden = true;
  words.append(refusal, progress, note, choice);
  let downloads = false;
  let refusalText = '';
  let shownModels = null;
  function syncRefusal() {
    // A refusal the row's failure note already says (a drive without room) is not said twice.
    const text = downloads && refusalText && !localModelsRefusalRepeatsFailure(refusalText, shownModels) ? refusalText : '';
    refusal.hidden = !text;
    // Leave unchanged text alone so unrelated view updates do not re-announce the status region.
    if (refusal.textContent !== text) {
      refusal.textContent = text;
    }
    button.setAttribute('aria-describedby', text ? state.id + ' ' + refusal.id : state.id);
  }
  // One click to a cloud provider instead. With one registered, to what comes next for it: the control selecting it
  // once a key is stored (a replacement form left open is not the next step), else its key field. With several, to the
  // first provider's row in Engines' list, where the user chooses among them. It follows the Engine line, so the setup
  // strip leads on from Engines once the line is ready.
  const useProvider = document.createElement('button');
  useProvider.type = 'button';
  useProvider.className = 'btn btn-small';
  useProvider.setAttribute('aria-describedby', state.id);
  useProvider.hidden = true;
  let providers = [];
  useProvider.addEventListener('click', () => {
    const [first] = providers;
    if (first) {
      openViewAtControl('engines-view', providers.length === 1 ? ['#select-' + first.name, '#' + first.name + '-key', '#retry-' + first.name + '-key']
        : ['#' + first.name + '-engine-row'], undefined, 'engine');
    }
  });

  // One click to Engines' model set choice, on the chosen set's radio, where another set can be picked or shown.
  const chooseSet = document.createElement('button');
  chooseSet.type = 'button';
  chooseSet.className = 'btn btn-small';
  chooseSet.id = 'choose-model-set-from-setup';
  chooseSet.textContent = 'Choose a model set';
  chooseSet.setAttribute('aria-describedby', state.id);
  chooseSet.hidden = true;
  chooseSet.addEventListener('click', () => {
    openViewAtControl('engines-view', ['#local-model-set-' + (shownModels?.activeSet ?? ''), '#local-model-sets [role="radio"]'], undefined, 'engine');
  });

  // One line per engine: its languages, where an utterance goes, its cost and what readies it. A long language list is
  // counted, so the line stays a line.
  function sayChoice(view) {
    const lines = engineStates.list().map((engine) => {
      const codes = engine.languages ?? [];
      const languages = codes.length > 4 ? codes.length + ' languages' : engineLanguageList(view.profiles.languages, codes);
      const said = [languages, engine.rows?.privacyInBrief, engine.rows?.costInBrief, engine.rows?.getReady].filter(Boolean);
      return [engine.label, engine.isLocal ? 'Local' : 'Cloud', said.join(' · ')];
    });
    const key = JSON.stringify(lines);
    if (choice.dataset.said === key) return;
    choice.dataset.said = key;
    choice.replaceChildren(...lines.map(([label, kind, said]) => {
      const item = document.createElement('li');
      const name = document.createElement('strong');
      name.textContent = label + ' (' + kind + ')';
      item.append(name, ' ' + said);
      return item;
    }));
  }

  // The chosen set as the row says it; a state offering one set or none is that set.
  const chosenOf = (models) => (models === null ? null : localModelsSetState(models, models.activeSet));

  function clearRefusalFor(models) {
    const set = chosenOf(models);
    if (set !== null && (set.ready || set.arrivedBytes !== null || models.removing)) {
      refusalText = '';
    }
  }

  return {
    useProvider,
    chooseSet,
    // Whether the row's button starts the download rather than opening Engines.
    downloads: () => downloads,
    setRefusal(reason) {
      refusalText = reason || '';
      syncRefusal();
    },
    observeModels(models) {
      shownModels = models;
      clearRefusalFor(models);
      syncRefusal();
    },
    update(lack, view, models) {
      shownModels = models;
      providers = engineStates.list().filter((engine) => !engine.isLocal);
      const only = providers.length === 1 ? providers[0] : null;
      useProvider.id = only ? 'use-' + only.name + '-from-setup' : 'use-cloud-provider-from-setup';
      useProvider.textContent = only ? 'Use ' + only.label : 'Use a cloud provider';
      useProvider.hidden = lack !== 'engine-not-ready' || view.engine.name !== 'local' || providers.length === 0;
      const set = chosenOf(models);
      const named = localModelsHasSets(models);
      const local = lack === 'engine-not-ready' && view.engine.name === 'local' && set !== null && !set.ready;
      const downloading = local && set.arrivedBytes !== null;
      // Another set's download refuses this one's until it ends; the row then leads to Engines, where it shows.
      downloads = local && !downloading && !models.removing && !(named && models.downloadingSet);
      chooseSet.hidden = !local || !named;
      clearRefusalFor(models);
      syncRefusal();
      progress.hidden = !downloading;
      progress.value = downloading ? localModelsPercentValue(set) : 0;
      // A failed download says why and what to do where it was started, before the hardware for the next try.
      const failed = local && !downloading && set.failure !== null;
      // Every set's size before a download starts here (G2): the chosen one's above, the others' beside its hardware.
      const others = named ? models.sets.filter((item) => item.id !== set.id) : [];
      const hardware = [localModelsHardwareWords(set),
        ...others.map((item) => 'Also offered: ' + item.name + (models.recommendedSet === item.id ? ' (recommended)' : '')
          + ' · ' + localModelsSize(item.totalBytes) + '.')].join(' ');
      note.hidden = !local || models.removing;
      note.classList.toggle('is-error', failed);
      note.textContent = downloading ? 'You can keep setting up meanwhile.'
        : failed ? set.failure.text + ' ' + set.failure.action + ' ' + hardware : hardware;
      // The choice between engines is offered until a download starts; then the row follows the download.
      choice.hidden = !local || downloading || models.removing || useProvider.hidden;
      if (!choice.hidden) sayChoice(view);
      if (local) {
        const recommended = named && models.recommendedSet === set.id ? ' (recommended)' : '';
        state.textContent = (named ? set.name + recommended + ' · ' : '') + localModelsStatusWords(set);
      }
      if (downloads) {
        button.textContent = localModelsDownloadWords(set);
        button.setAttribute('aria-label', button.textContent + ' · Engine');
      }
    },
  };
}

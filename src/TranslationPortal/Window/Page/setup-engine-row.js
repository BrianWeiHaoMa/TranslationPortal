'use strict';

// Session's Engine setup row while the local engine is selected and its models are not downloaded: the size, the free
// space and the reference hardware before any download or resume starts there (G2, L5, P5), the start itself, and the running
// download's progress, beside which setup goes on; and beside them the way to a cloud provider instead (G3).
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
  words.append(refusal, progress, note);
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
      openViewAtControl('engines-view', providers.length === 1 ? ['#select-' + first.name, '#' + first.name + '-key']
        : ['#' + first.name + '-engine-row'], undefined, 'engine');
    }
  });

  function clearRefusalFor(models) {
    if (models !== null && (models.ready || models.arrivedBytes !== null || models.removing)) {
      refusalText = '';
    }
  }

  return {
    useProvider,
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
      const local = lack === 'engine-not-ready' && view.engine.name === 'local' && models !== null && !models.ready;
      const downloading = local && models.arrivedBytes !== null;
      downloads = local && !downloading && !models.removing;
      clearRefusalFor(models);
      syncRefusal();
      progress.hidden = !downloading;
      progress.value = downloading ? localModelsPercentValue(models) : 0;
      // A failed download says why and what to do where it was started, before the hardware for the next try.
      const failed = local && !downloading && models.failure !== null;
      note.hidden = !local || models.removing;
      note.classList.toggle('is-error', failed);
      note.textContent = downloading ? 'You can keep setting up meanwhile.'
        : failed ? models.failure.text + ' ' + models.failure.action + ' ' + localModelsReferenceHardware
          : localModelsReferenceHardware;
      if (local) {
        state.textContent = localModelsStatusWords(models);
      }
      if (downloads) {
        button.textContent = localModelsDownloadWords(models);
        button.setAttribute('aria-label', button.textContent + ' · Engine');
      }
    },
  };
}

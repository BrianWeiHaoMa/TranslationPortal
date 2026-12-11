'use strict';

// Session's Engine setup row while the local engine is selected and its models are not downloaded: the size and the
// reference hardware before any download or resume starts there (G2, L5, P5), the start itself, and the running
// download's progress, beside which setup goes on; and beside them the way to the cloud engine instead (G3).
function makeEngineSetupRow(words, state, button) {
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
  words.append(progress, note);
  let downloads = false;
  // One click to what comes next for Gemini: the control selecting it once a key is stored (a replacement form left
  // open is not the next step), else its key field. It
  // follows the Engine line, so the setup strip leads on from Engines once the line is ready.
  const useGemini = document.createElement('button');
  useGemini.type = 'button';
  useGemini.className = 'btn btn-small';
  useGemini.id = 'use-gemini-from-setup';
  useGemini.textContent = 'Use Gemini';
  useGemini.dataset.line = 'engine';
  useGemini.dataset.destination = 'engines-view';
  useGemini.setAttribute('aria-describedby', state.id);
  useGemini.hidden = true;
  useGemini.addEventListener('click', () => openViewAtControl('engines-view', ['#select-gemini', '#gemini-key']));

  return {
    useGemini,
    // Whether the row's button starts the download rather than opening Engines.
    downloads: () => downloads,
    update(lack, view, models) {
      useGemini.hidden = lack !== 'engine-not-ready' || view.engine.name !== 'local';
      const local = lack === 'engine-not-ready' && view.engine.name === 'local' && models !== null && !models.ready;
      const downloading = local && models.arrivedBytes !== null;
      downloads = local && !downloading && !models.removing;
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

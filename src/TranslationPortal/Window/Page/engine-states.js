'use strict';

// The page's one home of each engine's state (G1, G3, G21): what the window calls it, whether it runs on this PC,
// whether it is ready, its short unready cause, and its caution, so the chip, the Engines view and Session's list never
// say two things at once. An engine is ready by its own state: a provider's key state or the local models' state, which
// the host sends before any view whose readiness for it moved; the view's `engines` speaks only until that arrives.
const engineStates = (() => {
  let engines = [];
  let models = null;
  const keys = new Map();
  const find = (name) => engines.find((engine) => engine.name === name) ?? null;
  // The download of the set in use, while it runs; another set's download readies nothing the engine lacks.
  function downloadingState() {
    const set = models === null ? null : localModelsSetState(models, models.activeSet);
    return set !== null && set.arrivedBytes !== null && set.arrivedBytes !== undefined ? set : null;
  }
  function isReady(name) {
    const engine = find(name);
    const key = keys.get(name) ?? null;
    // Before the first view a reloaded page has only the replayed states: a name with a key state is a provider.
    const own = engine === null ? (key ?? models) : engine.isLocal ? models : key;
    if (own === null) {
      return engine?.ready === true;
    }
    return Boolean(own === key ? key.stored : models.ready);
  }

  return {
    showView(view) {
      // An engine's stored name becomes its controls' ids (`select-<name>`, `<name>-key`): only names an id selector
      // takes as written are shown.
      engines = (view.engines ?? []).filter((engine) => /^[a-z][a-z0-9-]*$/.test(engine.name));
    },
    showModels(state) {
      models = state;
    },
    showKey(state) {
      keys.set(state.engine, state);
    },
    // Every engine the host registered, in its order, each as the view's `engines` says it.
    list: () => engines,
    find,
    label: (name) => find(name)?.label ?? '',
    key: (name) => keys.get(name) ?? null,
    isReady,
    // Whether the local engine, not ready, is downloading the models that would ready it: those of the set in use.
    isDownloading(name) {
      return Boolean(find(name)?.isLocal && models !== null && !models.ready && !models.removing && downloadingState() !== null);
    },
    // Whether a running download will ready the local engine with nothing more from the user: the set in use, or another
    // set, which the host makes the set in use once its files are verified.
    isReadiedByDownload(name) {
      return this.isDownloading(name) || Boolean(find(name)?.isLocal && models !== null && !models.ready && !models.removing
        && localModelsHasSets(models) && models.downloadingSet);
    },
    // The name of the local model set in use, where the host offers more than one (G1); empty otherwise.
    modelSetName() {
      return localModelsHasSets(models) ? localModelsSetState(models, models.activeSet).name : '';
    },
    // The short unready cause (G21: local models downloaded, or a cloud key stored); empty when ready or not yet known.
    cause(name) {
      const engine = find(name);
      if (engine === null || isReady(name)) {
        return '';
      }
      if (!engine.isLocal) {
        const key = keys.get(name) ?? null;
        return key === null || key.stored ? '' : key.unreadable ? 'Key unreadable' : 'No key';
      }
      if (models === null || models.ready) {
        return '';
      }
      if (models.removing) {
        return 'Removing…';
      }
      const downloading = downloadingState();
      if (downloading !== null) {
        return Math.floor(localModelsPercentValue(downloading)) + '%';
      }
      return models.failure !== null ? 'Failed' : 'Not downloaded';
    },
    // The word a ready engine carries as a caution (G3): a stored cloud key that could not be checked. Empty otherwise,
    // and once the key is checked or removed.
    caution(name) {
      const key = keys.get(name) ?? null;
      return find(name)?.isLocal === false && key?.stored && key.checked === false ? 'Unchecked' : '';
    },
    // The readiness in a word and its look: Ready, Unchecked, or what the engine lacks (No key, Not downloaded, a
    // percentage), as Engines' list and its comparison say it.
    word(name) {
      if (this.isReady(name)) {
        const caution = this.caution(name);
        return [caution || 'Ready', caution ? 'caution' : 'ok'];
      }
      return [this.cause(name) || 'Not ready', 'warn'];
    },
  };
})();

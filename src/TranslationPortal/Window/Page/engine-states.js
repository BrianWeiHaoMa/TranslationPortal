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
    // Whether the local engine is actively downloading its models (arriving now, not ready, paused, failed or removing).
    isDownloading(name) {
      return Boolean(find(name)?.isLocal && models !== null && !models.ready && !models.removing && models.arrivedBytes !== null);
    },
    // The short unready cause (G21: local models downloaded, or a cloud key stored); empty when ready or not yet known.
    cause(name) {
      const engine = find(name);
      if (engine === null || isReady(name)) {
        return '';
      }
      if (!engine.isLocal) {
        const key = keys.get(name) ?? null;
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

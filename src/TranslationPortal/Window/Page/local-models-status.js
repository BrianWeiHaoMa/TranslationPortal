'use strict';

// The one home of what the local models' state says in words, on the Local card and in Session's Engine row (G2, L5,
// P5): sizes and the free space beside them, a running download's percent and time left, and what a stopped download
// kept.

// Sizes as Windows Explorer shows them: 1024-based, one decimal; a few bytes are never said as "0.0 MB".
function localModelsSize(bytes) {
  const gigabytes = bytes / 1073741824;
  if (bytes > 0 && bytes < 52429) {
    return 'less than 0.1 MB';
  }
  return gigabytes >= 1 ? gigabytes.toFixed(1) + ' GB' : (bytes / 1048576).toFixed(1) + ' MB';
}

// Shown beside the size before any download or resume starts (P5), for a state that names no set's own hardware.
const localModelsReferenceHardware = "Reference hardware: a GeForce RTX 4080 (16 GB) graphics card, a Ryzen 9 9950X3D processor and 96 GB of memory, with NVIDIA's display driver installed. A graphics card is not required: without one the models run on the processor.";

// Whether the host offers more than one model set, so the page names sets and offers the choice (G1).
function localModelsHasSets(models) {
  return Array.isArray(models?.sets) && models.sets.length > 1;
}

// One set as the status words read it: its own fields from the host's `sets`, with the drive's free space and a running
// removal said for every set. A state offering one set or none says that set itself; an unknown id reads as the set in use.
function localModelsSetState(models, id) {
  if (!localModelsHasSets(models)) {
    return models;
  }
  const set = models.sets.find((item) => item.id === id) ?? models.sets.find((item) => item.id === models.activeSet) ?? models.sets[0];
  return {
    id: set.id,
    name: set.name,
    referenceHardware: set.referenceHardware,
    ready: set.ready,
    onDisk: set.onDisk,
    totalBytes: set.totalBytes,
    arrivedBytes: set.arrivedBytes,
    keptBytes: set.keptBytes,
    removableBytes: set.removableBytes,
    freeBytes: models.freeBytes ?? null,
    removing: models.removing,
    failure: set.failure,
  };
}

// The set's own reference hardware (L5, P5), each set its own; the single set of a state without sets keeps the words above.
function localModelsHardwareWords(set) {
  return set?.referenceHardware
    ? 'Reference hardware: ' + set.referenceHardware + '. A graphics card is not required: without one the models run on the processor.'
    : localModelsReferenceHardware;
}

// The download's rate, smoothed over the reports of one attempt: a new attempt, or a file starting over because the
// server sent it whole, starts unmeasured, so no time left is carried over from bytes that are no longer counted.
function makeLocalModelsProgress() {
  // Reports closer together than this are folded into the next measurement.
  const shortestSpanMs = 1000;
  let attempt = null;

  return {
    observe(models) {
      if (models.arrivedBytes === null) {
        attempt = null;
        return;
      }
      const at = performance.now();
      if (attempt === null) {
        attempt = { bytes: models.arrivedBytes, at, rate: null };
        return;
      }
      if (models.arrivedBytes < attempt.bytes) {
        attempt = { bytes: models.arrivedBytes, at, rate: null };
        return;
      }
      const span = at - attempt.at;
      if (span < shortestSpanMs) {
        return;
      }
      const rate = (models.arrivedBytes - attempt.bytes) / (span / 1000);
      attempt.rate = attempt.rate === null ? rate : 0.3 * rate + 0.7 * attempt.rate;
      attempt.bytes = models.arrivedBytes;
      attempt.at = at;
    },
    // "about 6 min left", once a rate is measured; otherwise empty.
    timeLeft(models) {
      if (attempt === null || !attempt.rate || models.arrivedBytes === null) {
        return '';
      }
      const seconds = Math.max(0, models.totalBytes - models.arrivedBytes) / attempt.rate;
      return seconds < 60 ? 'less than a minute left' : 'about ' + Math.round(seconds / 60) + ' min left';
    },
  };
}

const localModelsProgress = makeLocalModelsProgress();

// " · 120.5 GB free" before a download or resume starts, while Windows says the drive's free space; otherwise empty.
function localModelsFreeWords(models) {
  return models.freeBytes === null || models.freeBytes === undefined ? '' : ' · ' + localModelsSize(models.freeBytes) + ' free';
}

// The status line: removing, downloading, downloaded, partly downloaded, or not downloaded, the last two with the
// drive's free space beside the size.
function localModelsStatusWords(models) {
  const total = localModelsSize(models.totalBytes);
  if (models.removing) {
    return 'Removing the local models…';
  }
  if (models.arrivedBytes !== null) {
    const percent = Math.floor(localModelsPercentValue(models));
    const left = localModelsProgress.timeLeft(models);
    return 'Downloading · ' + localModelsSize(models.arrivedBytes) + ' of ' + total + ' · ' + percent + '%' + (left ? ' · ' + left : '');
  }
  if (models.ready) {
    return 'Downloaded · ' + total;
  }
  if (localModelsKept(models)) {
    return 'Partly downloaded · ' + localModelsSize(models.keptBytes) + ' of ' + total + ' kept' + localModelsFreeWords(models);
  }
  if (localModelsSharedKept(models)) {
    return 'Not downloaded · ' + total + ' · ' + localModelsSize(models.totalBytes - models.keptBytes) + ' to download' + localModelsFreeWords(models);
  }
  return 'Not downloaded · ' + total + ' download' + localModelsFreeWords(models);
}

// The progress bar's value, 0 to 100, while a download runs; 0 otherwise.
function localModelsPercentValue(models) {
  return models.arrivedBytes !== null && models.totalBytes > 0 ? (100 * models.arrivedBytes) / models.totalBytes : 0;
}

// Whether a stopped download kept bytes, verified files or a file's first part, that the next one resumes from. A set
// that is not on the disk itself, its files being only those another set holds, kept nothing of its own.
function localModelsKept(models) {
  return !models.ready && models.arrivedBytes === null && models.onDisk !== false && (models.keptBytes ?? 0) > 0;
}

// Whether files another set holds already count toward a set not on the disk itself, so only the rest downloads.
function localModelsSharedKept(models) {
  return !models.ready && models.arrivedBytes === null && models.onDisk === false && (models.keptBytes ?? 0) > 0;
}

// Whether a refusal says no more than the models' own failure already shown, so the page says it once.
function localModelsRefusalRepeatsFailure(reason, models) {
  return models !== null && models.failure !== null && models.failure.text === reason;
}

// The words of the control that starts a download: a named set's own name where the host offers sets.
function localModelsDownloadWords(models) {
  return localModelsKept(models) ? 'Resume download' : models.name ? 'Download ' + models.name : 'Download models';
}

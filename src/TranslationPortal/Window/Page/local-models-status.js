'use strict';

// The one home of what the local models' state says in words, on the Local card and in Session's Engine row (G2, L5,
// P5): sizes and the free space beside them, a running download's percent and time left, and what a stopped download
// kept.

// Sizes as Windows Explorer shows them: 1024-based, one decimal.
function localModelsSize(bytes) {
  const gigabytes = bytes / 1073741824;
  return gigabytes >= 1 ? gigabytes.toFixed(1) + ' GB' : (bytes / 1048576).toFixed(1) + ' MB';
}

// Shown beside the size before any download or resume starts (P5).
const localModelsReferenceHardware = "Reference hardware: a GeForce RTX 4080 (16 GB) graphics card, a Ryzen 9 9950X3D processor and 96 GB of memory, with NVIDIA's display driver installed. A graphics card is not required: without one the models run on the processor.";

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
  return 'Not downloaded · ' + total + ' download' + localModelsFreeWords(models);
}

// The progress bar's value, 0 to 100, while a download runs; 0 otherwise.
function localModelsPercentValue(models) {
  return models.arrivedBytes !== null && models.totalBytes > 0 ? (100 * models.arrivedBytes) / models.totalBytes : 0;
}

// Whether a stopped download kept bytes, verified files or a file's first part, that the next one resumes from.
function localModelsKept(models) {
  return !models.ready && models.arrivedBytes === null && (models.keptBytes ?? 0) > 0;
}

// Whether a refusal says no more than the models' own failure already shown, so the page says it once.
function localModelsRefusalRepeatsFailure(reason, models) {
  return models !== null && models.failure !== null && models.failure.text === reason;
}

// The words of the control that starts a download.
function localModelsDownloadWords(models) {
  return localModelsKept(models) ? 'Resume download' : 'Download models';
}

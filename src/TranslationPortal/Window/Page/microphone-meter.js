'use strict';

function makeMicrophoneMeters(reportChooserVisit) {
  const session = meter('session');
  // Audio keeps the chooser's row in place and shows no reading in it until the chosen microphone's first level.
  const chooser = meter('chooser', true);
  let meterState = null;
  let visitNumber = 0;
  let chooserVisit = null;

  function meter(place, reserved = false) {
    const bar = document.getElementById(place + '-microphone-level');
    const reading = document.getElementById(place + '-microphone-reading');
    return {
      clear() {
        bar.value = 0;
        if (reserved) {
          reading.classList.add('no-reading');
          return;
        }
        reading.hidden = true;
        bar.hidden = true;
      },
      activate(active) {
        reading.hidden = !active;
      },
      set(peak) {
        bar.value = peak;
        bar.hidden = false;
        reading.hidden = false;
        reading.classList.remove('no-reading');
      },
    };
  }

  return {
    chooseMicrophoneIn(open) {
      if (open === (chooserVisit !== null)) {
        return;
      }
      chooser.clear();
      chooserVisit = open ? ++visitNumber : null;
      reportChooserVisit(chooserVisit);
    },
    show(state) {
      if (state.sessionRevision !== meterState?.sessionRevision) {
        session.clear();
      }
      if (state.revision !== meterState?.revision) {
        chooser.clear();
      }
      session.activate(state.capturing);
      meterState = state;
    },
    read(message) {
      if (message.revision !== meterState?.revision) {
        return;
      }
      if (meterState.capturing) {
        session.set(message.peak);
      }
      if (chooserVisit !== null && meterState.chooserVisit === chooserVisit) {
        chooser.set(message.peak);
      }
    },
  };
}

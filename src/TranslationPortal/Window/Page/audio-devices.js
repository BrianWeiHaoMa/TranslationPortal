'use strict';

// What the user does to bring back a chosen device that is not there, said wherever a control waits for it.
const UNREADY_DEVICE_WORDS = {
  headphones: ['Choose headphones first.', 'Your headphones are listed but not working.', 'Connect your headphones first.'],
  microphone: ['Choose a microphone first.', 'Your microphone is listed but not working.', 'Connect your microphone first.'],
};

function unreadyDeviceWords(device, kind) {
  const [choose, notWorking, connect] = UNREADY_DEVICE_WORDS[kind];
  return !device || device.name === null ? choose
    : device.windowsDefault?.says ? device.windowsDefault.says
      : device.endpointId ? notWorking : connect;
}

// Audio's "On this PC" column: the microphone and headphones pickers and the test sound (G21, G31, G33). The call app's
// card is audio-call-app.js.
function makeAudioDevicesView(postIntent) {
  const test = document.getElementById('headphone-test');
  const testFeedback = makeActionFeedback('headphone-test-feedback');
  const microphone = chooser('microphone', 'Choose a microphone', 'No microphones found', ['microphone', 'microphones']);
  const headphones = chooser('headphones', 'Choose headphones', 'No playback devices found', ['playback device', 'playback devices']);
  const windowsDefaultValue = 'windows-default';
  let pending = null;
  let headphonesUnready = '';
  // Why the test button is disabled is said beside it whenever that reason changes, and taken away only while it is
  // still what the slot shows: a newer answer there stays.
  let saidReason = '';
  let showingReason = false;

  function disableWhilePending() {
    microphone.disable(Boolean(pending));
    headphones.disable(Boolean(pending));
    // The test sound is offered only while the chosen headphones are present (G33).
    test.disabled = Boolean(pending) || Boolean(headphonesUnready);
    if (pending || headphonesUnready === saidReason) {
      return;
    }
    saidReason = headphonesUnready;
    if (saidReason) {
      testFeedback.noted(saidReason);
      showingReason = true;
    } else if (showingReason) {
      testFeedback.clear();
      showingReason = false;
    }
  }

  // A device choice shows as waiting only through its disabled list: its confirmation is a toast and a refusal stays
  // above the view, so nothing opens above the cards.
  function ask(name, args, playingTest = false) {
    if (pending) {
      return;
    }
    pending = { id: postIntent(name, args), playingTest };
    disableWhilePending();
  }

  function chooser(kind, emptyLabel, noOptionsLabel, [one, many]) {
    const select = document.getElementById(kind + '-choice');
    const status = document.getElementById(kind + '-status');
    const missingHint = document.getElementById(kind + '-missing-hint');
    let selected = '';
    let hasOptions = false;
    let renderedOptions = '';

    select.addEventListener('change', () => {
      const requested = select.value;
      // A saved choice is only shown once the host sends it in the view.
      select.value = selected;
      if (requested === windowsDefaultValue && requested !== selected) {
        ask('choose-' + kind, { windowsDefault: 'true' });
      } else if (requested && requested !== selected) {
        ask('choose-' + kind, { endpointId: requested });
      }
    });

    return {
      show(device) {
        const followed = device.windowsDefault ?? { chosen: false, now: null, usable: false };
        hasOptions = device.options.length > 0;
        const missing = device.name !== null && !device.present;
        // A missing choice is shown as itself, never as a device that is connected (G21, G31). One Windows still lists
        // but whose stream failed is not working rather than not connected. Windows' default stays the selected option
        // while missing, so a choice imported or made with no usable default is still visible.
        selected = followed.chosen ? windowsDefaultValue : missing ? '' : device.endpointId || '';
        const placeholder = missing && !followed.chosen ? device.name + (device.endpointId ? ' · not working' : ' · not connected')
          : device.name !== null && !selected ? device.name : hasOptions ? emptyLabel : noOptionsLabel;
        const listing = JSON.stringify([placeholder, followed, device.present, device.options]);
        if (listing !== renderedOptions) {
          const empty = new Option(placeholder, '');
          empty.disabled = true;
          const fromWindows = new Option(windowsDefaultLabel(followed, followed.chosen && !device.present), windowsDefaultValue);
          fromWindows.id = kind + '-windows-default';
          select.replaceChildren(empty, fromWindows, ...deviceOptions(device.options));
          renderedOptions = listing;
        }
        select.value = selected;
        window.tpSelectTitle(select);
        select.classList.toggle('is-missing', missing);
        status.textContent = missing ? 'Missing' : device.present ? 'Connected' : '';
        status.className = 'state' + (missing ? ' bad is-missing' : device.present ? ' ok' : '');
        missingHint.hidden = !missing;
        if (missing && followed.chosen && followed.says) {
          missingHint.textContent = followed.says + ' ' + followed.remedy;
        } else if (missing) {
          const others = device.options.filter((option) => option.id !== device.endpointId).length;
          missingHint.textContent = (others === 0 ? 'No other ' + many + ' are connected'
            : others === 1 ? '1 other ' + one + ' is connected' : others + ' other ' + many + ' are connected')
            + (others === 0 ? '. Check the connection.' : '. Choose ' + (others === 1 ? 'it' : 'one') + ', or check the connection.');
        }
      },
      // Windows' default can be chosen even with nothing listed: it is then missing until Windows names a device.
      disable(waiting) {
        select.disabled = waiting;
      },
    };
  }

  // The top option follows Windows' default for sound other than communications, naming the device it opens now; it is
  // offered even while Windows names none or names VB-CABLE, which it never opens (Composition Audio, presence).
  function windowsDefaultLabel(followed, notWorking) {
    if (!followed.now) {
      return 'Windows default (none usable now)';
    }
    return 'Windows default (now: ' + followed.now + (notWorking ? ' · not working)' : ')');
  }

  function deviceOptions(choices) {
    const counts = new Map();
    const numbers = new Map();
    for (const choice of choices) {
      counts.set(choice.name, (counts.get(choice.name) || 0) + 1);
    }
    return choices.map(({ id, name }) => {
      const number = (numbers.get(name) || 0) + 1;
      numbers.set(name, number);
      const label = counts.get(name) > 1 ? name + ' (' + number + ' of ' + counts.get(name) + ')' : name;
      return new Option(label, id);
    });
  }

  test.addEventListener('click', () => {
    testFeedback.clear();
    showingReason = false;
    ask('play-headphone-test', {}, true);
  });

  return {
    show(view) {
      microphone.show(view.microphone);
      headphones.show(view.headphones);
      headphonesUnready = view.headphones.present ? '' : unreadyDeviceWords(view.headphones, 'headphones');
      disableWhilePending();
    },
    answer(answer) {
      if (pending?.id !== answer.id) {
        return false;
      }
      if (pending.playingTest && answer.accepted) {
        testFeedback.succeeded('Test sound started.');
      } else if (pending.playingTest) {
        testFeedback.failed(answer.reason);
      }
      if (pending.playingTest) {
        showingReason = false;
        saidReason = headphonesUnready;
      }
      pending = null;
      disableWhilePending();
      return true;
    },
  };
}

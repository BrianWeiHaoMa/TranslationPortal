'use strict';

function makeAudioDevicesView(postIntent, fillRemedy, copyToClipboard) {
  const test = document.getElementById('headphone-test');
  const testFeedback = makeActionFeedback('headphone-test-feedback');
  const railMicrophone = document.getElementById('virtual-microphone-rail');
  const railState = document.getElementById('rail-microphone-state');
  const vmState = document.getElementById('audio-virtual-mic-state');
  const vmPresentBox = document.getElementById('audio-virtual-mic-present-box');
  const vmName = document.getElementById('audio-virtual-mic-name');
  const vmStepName = document.getElementById('audio-virtual-mic-step-name');
  const vmCopy = document.getElementById('copy-virtual-mic-name');
  const copyFeedback = makeActionFeedback('copy-virtual-mic-feedback');
  const vmMissingBox = document.getElementById('audio-virtual-mic-missing-box');
  const vmMissingSays = document.getElementById('audio-virtual-mic-missing-says');
  const vmRemedy = document.getElementById('audio-virtual-mic-remedy');
  const vmSteps = document.getElementById('audio-virtual-mic-steps');
  const vmStepsDivider = document.getElementById('audio-virtual-mic-steps-divider');
  const microphone = chooser('microphone', 'Choose a microphone', 'No microphones found');
  const headphones = chooser('headphones', 'Choose headphones', 'No playback devices found');
  let pending = null;
  let headphonesPresent = false;
  let currentVirtualMicName = '';

  function disableWhilePending() {
    microphone.disable(Boolean(pending));
    headphones.disable(Boolean(pending));
    // The test sound is offered only while the chosen headphones are present (G33).
    test.disabled = Boolean(pending) || !headphonesPresent;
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

  function chooser(kind, emptyLabel, noOptionsLabel) {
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
      if (requested && requested !== selected) {
        ask('choose-' + kind, { endpointId: requested });
      }
    });

    return {
      show(device) {
        selected = device.endpointId || '';
        hasOptions = device.options.length > 0;
        const missing = device.name !== null && !device.present;
        const placeholder = device.name !== null && !selected ? device.name : hasOptions ? emptyLabel : noOptionsLabel;
        const listing = JSON.stringify([placeholder, device.options]);
        if (listing !== renderedOptions) {
          const empty = new Option(placeholder, '');
          empty.disabled = true;
          select.replaceChildren(empty, ...deviceOptions(device.options));
          renderedOptions = listing;
        }
        select.value = selected;
        status.textContent = missing ? 'Missing' : device.present ? 'Connected' : '';
        status.className = 'state' + (missing ? ' bad is-missing' : device.present ? ' ok' : '');
        missingHint.hidden = !missing;
      },
      disable(waiting) {
        select.disabled = waiting || !hasOptions;
      },
    };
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

  function showVirtualMicrophone(vm) {
    const present = Boolean(vm && vm.present);
    const displayName = (vm && (vm.name || vm.says)) || '';
    currentVirtualMicName = present ? displayName : '';
    const state = present ? 'Installed' : vm?.cableListed ? 'Not working' : 'Missing';
    railState.textContent = state;
    railMicrophone.dataset.state = state;
    vmState.textContent = state;
    vmState.className = 'state ' + (present ? 'ok' : 'bad');
    vmPresentBox.hidden = !present;
    vmMissingBox.hidden = present;
    vmSteps.hidden = !present;
    vmStepsDivider.hidden = !present;
    if (present) {
      vmName.textContent = displayName;
      vmStepName.textContent = displayName;
      vmCopy.disabled = !currentVirtualMicName;
    } else if (vm) {
      vmMissingSays.textContent = vm.says || '';
      fillRemedy(vmRemedy, vm);
      copyFeedback.clear();
    }
  }

  test.addEventListener('click', () => {
    testFeedback.clear();
    ask('play-headphone-test', {}, true);
  });
  vmCopy.addEventListener('click', () => {
    if (!currentVirtualMicName) {
      return;
    }
    copyToClipboard(currentVirtualMicName, 'Name copied.', (words, failed, reason) => {
      if (failed) {
        copyFeedback.failed(words + ' ' + reason);
      } else {
        copyFeedback.succeeded(words);
      }
    });
  });

  return {
    show(view) {
      microphone.show(view.microphone);
      headphones.show(view.headphones);
      headphonesPresent = Boolean(view.headphones.present);
      showVirtualMicrophone(view.virtualMicrophone);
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
      pending = null;
      disableWhilePending();
      return true;
    },
  };
}

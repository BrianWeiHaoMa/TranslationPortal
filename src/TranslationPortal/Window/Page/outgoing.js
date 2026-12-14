'use strict';

function makeOutgoingSettingsView(postConfirmedSetting, pendingSettingValue) {
  const captureButtons = Array.from(document.querySelectorAll('#outgoing-capture-style [data-capture-style]'));
  const pttKeyWrap = document.getElementById('outgoing-ptt-key-wrap');
  const ownVoicePttWrap = document.getElementById('outgoing-own-voice-ptt-wrap');
  const openMicTiming = document.getElementById('open-mic-timing');
  let settings = null;
  const getSettings = () => settings;

  const numericControls = [
    { input: document.getElementById('open-mic-pause'), key: 'pauseMilliseconds', intent: 'set-open-mic-pause', units: -3, minKey: 'minPauseMilliseconds', maxKey: 'maxPauseMilliseconds', defaultKey: 'defaultPauseMilliseconds', stepDelta: 0.1 },
    { input: document.getElementById('open-mic-maximum'), key: 'maximumMilliseconds', intent: 'set-open-mic-maximum', units: -3, minKey: 'minMaximumMilliseconds', maxKey: 'maxMaximumMilliseconds', defaultKey: 'defaultMaximumMilliseconds', stepDelta: 1 },
    { input: document.getElementById('outgoing-voice-volume'), key: 'voiceVolume', intent: 'set-outgoing-voice-volume', units: 2, minKey: 'minVoiceVolume', slider: document.getElementById('slider-outgoing-voice-volume') },
    { input: document.getElementById('outgoing-original-volume'), key: 'originalVolume', intent: 'set-outgoing-original-volume', units: 2, slider: document.getElementById('slider-outgoing-original-volume'), sliderWrap: document.getElementById('outgoing-original-slider-wrap'), ownVoiceDisclosure: document.getElementById('outgoing-original-state') },
    { input: document.getElementById('monitor-volume'), key: 'monitorVolume', intent: 'set-monitor-volume', units: 2, slider: document.getElementById('slider-monitor-volume') },
  ].map((config) => new NumericSettingField(config, { postConfirmedSetting, pendingSettingValue }));

  const voiceSpeed = makeVoiceSpeedChoice(
    document.getElementById('outgoing-voice-speed'), 'set-outgoing-voice-speed', postConfirmedSetting, pendingSettingValue);

  const sensitivity = makeOpenMicSensitivityChoice(openMicTiming, postConfirmedSetting, pendingSettingValue);

  const lagControl = bindConfirmedLagLimit(
    document.getElementById('outgoing-lag-limit'),
    'set-outgoing-lag-limit',
    getSettings,
    postConfirmedSetting,
    pendingSettingValue);

  function renderCaptureStyle(value) {
    for (const button of captureButtons) {
      const selected = button.dataset.captureStyle === value;
      button.disabled = false;
      button.classList.toggle('is-selected', selected);
      button.setAttribute('aria-checked', String(selected));
      button.tabIndex = selected ? 0 : -1;
    }
    // Dimmed, never disabled: open mic's lengths can be set while push-to-talk is chosen (G9, G10).
    openMicTiming.classList.toggle('is-dimmed', value !== 'open-mic');
  }

  function requestCaptureStyle(requested) {
    if (!settings || requested === settings.captureStyle) {
      return;
    }
    renderCaptureStyle(settings.captureStyle);
    postConfirmedSetting('set-outgoing-capture-style', { value: requested });
  }

  for (let i = 0; i < captureButtons.length; i++) {
    const button = captureButtons[i];
    button.addEventListener('click', () => requestCaptureStyle(button.dataset.captureStyle));
    button.addEventListener('keydown', (event) => {
      if (event.key === 'ArrowLeft' || event.key === 'ArrowUp' || event.key === 'ArrowRight' || event.key === 'ArrowDown') {
        event.preventDefault();
        const next = captureButtons[(i + 1) % captureButtons.length];
        next.focus();
        requestCaptureStyle(next.dataset.captureStyle);
      }
    });
  }

  function setHotkeyLabel(container, words) {
    if (!container) {
      return;
    }
    if (!words) {
      container.textContent = 'your push-to-talk key';
      return;
    }
    const kbd = document.createElement('kbd');
    kbd.className = 'kbd';
    kbd.textContent = words;
    container.replaceChildren(kbd);
  }

  return {
    show(view) {
      const next = view.outgoingSettings;
      if (!next) {
        return;
      }
      if (!settings || next.captureStyle !== settings.captureStyle) {
        renderCaptureStyle(next.captureStyle);
      }
      lagControl.show(next, settings);
      voiceSpeed.show(next);
      sensitivity.show(next);
      for (const control of numericControls) {
        control.show(next);
      }
      settings = next;
    },
    showHotkeys(message) {
      const ptt = (message.rows || []).find((row) => row.hotkey === 'push-to-talk');
      const words = ptt && ptt.words ? ptt.words : '';
      setHotkeyLabel(pttKeyWrap, words);
      setHotkeyLabel(ownVoicePttWrap, words);
    },
    answer() {
      return false;
    },
  };
}

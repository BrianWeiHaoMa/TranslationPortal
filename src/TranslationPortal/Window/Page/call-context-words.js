'use strict';

// One home for call-context, memory-intake, and engine-privacy disclosures across Translation context,
// Settings → General, and Settings → Incoming (G1, G2, G3, G6, G13, G14, G17, G24, G25).
// Separates (1) what is listened to and which sides add new turns now from (2) turns already retained in memory
// and stamped in-flight utterances, and (3) what leaves this PC.

function callContextState(view) {
  const incoming = view?.incoming ?? null;
  const outgoing = view?.outgoing ?? null;
  const memory = view?.recentConversation ?? null;
  const appName = incoming?.callApp?.name ?? null;
  const callLabel = appName || 'your call app';
  const failure = incoming?.speechDetectionFailure || null;
  const length = memory?.length ?? 0;
  const count = memory?.count ?? 0;
  const listeningSaved = Boolean(incoming?.settings?.listening);
  const blocked = incoming?.listeningBlocked ?? null;
  const outgoingMode = outgoing?.mode ?? 'off';
  const outgoingTranslating = outgoingMode === 'translating';
  const outgoingModeLabel = outgoingMode === 'pass-through' ? 'Pass-through' : 'Off';
  const incomingStarting = Boolean(incoming?.pending);
  let route = 'off';
  // Check active capture routes (Incoming on, Listening active) before pending switches so active Listening
  // stays disclosed while Incoming prepares to take over (G25).
  if (incoming?.on) route = 'incoming-on';
  else if (incoming?.listeningActive) route = 'listening-active';
  else if (incomingStarting) route = 'incoming-pending';
  else if (incoming?.listeningPending) route = 'listening-pending';
  else if (listeningSaved && blocked) route = 'listening-blocked';
  else if (listeningSaved) route = 'listening-standby';
  return {
    incoming,
    outgoing,
    memory,
    appName,
    callLabel,
    failure,
    length,
    count,
    memoryOff: length === 0,
    listeningSaved,
    blocked,
    sameLanguage: Boolean(incoming?.sameLanguage),
    outgoingMode,
    outgoingTranslating,
    outgoingModeLabel,
    incomingStarting,
    route,
  };
}

function callContextCaptureWords(view, items = []) {
  const state = callContextState(view);
  const outgoing = 'your voiced outgoing speech (spoken or typed, headphone tests excluded)';
  const Outgoing = 'Your voiced outgoing speech (spoken or typed, headphone tests excluded)';
  let listenLine;
  let memoryLine;
  switch (state.route) {
    case 'incoming-on':
      if (state.failure) {
        listenLine = `Incoming is on for ${state.callLabel}, but speech detection stopped (${state.failure}), so caller speech is not being recognized or added to memory right now.`;
        memoryLine = state.memoryOff
          ? 'Conversation memory is Off (0), so no new turns are kept right now.'
          : state.outgoingTranslating
            ? `While caller speech detection is stopped, only ${outgoing} adds new turns to memory.`
            : `No side adds new turns to memory right now (Outgoing is ${state.outgoingModeLabel} and caller speech detection is stopped).`;
      } else {
        listenLine = state.sameLanguage
          ? `Incoming is on for ${state.callLabel}: caller speech is recognized and shown in the transcript (not voiced under this same-language profile).`
          : `Incoming is on for ${state.callLabel}: caller speech is translated in your headphones.`;
        memoryLine = state.memoryOff
          ? 'Conversation memory is Off (0), so no new turns are kept right now—caller speech still appears in the transcript.'
          : state.outgoingTranslating
            ? `Both sides add new turns to memory right now: ${outgoing} and recognized speech from ${state.callLabel}.`
            : `Only recognized speech from ${state.callLabel} adds new turns to memory right now (Outgoing is ${state.outgoingModeLabel}, so your speech is not entering memory; headphone tests are also excluded).`;
      }
      break;
    case 'listening-active':
      if (state.failure) {
        listenLine = state.incomingStarting
          ? `Listening is on for ${state.callLabel} while Incoming starts, but speech detection stopped (${state.failure}), so caller speech is not being recognized or added to memory right now.`
          : `Listening is on for ${state.callLabel}, but speech detection stopped (${state.failure}), so caller speech is not being recognized or added to memory right now.`;
        memoryLine = state.memoryOff
          ? 'Conversation memory is Off (0), so no new turns are kept right now.'
          : state.outgoingTranslating
            ? `While caller speech detection is stopped, only ${outgoing} adds new turns to memory.`
            : `No side adds new turns to memory right now (Outgoing is ${state.outgoingModeLabel} and caller speech detection is stopped).`;
      } else {
        listenLine = state.incomingStarting
          ? `Listening is active for ${state.callLabel} while Incoming starts: caller speech is already being recognized and marked Heard in the transcript, never voiced yet.`
          : `Listening is active for ${state.callLabel}: caller speech is recognized and marked Heard in the transcript, never voiced.`;
        memoryLine = state.memoryOff
          ? 'Conversation memory is Off (0), so no new turns are kept right now—Listening still shows Heard entries in the transcript.'
          : state.outgoingTranslating
            ? `Both sides add new turns to memory right now: ${outgoing} and Heard speech from ${state.callLabel}.`
            : `Only Heard speech from ${state.callLabel} adds new turns to memory right now (Outgoing is ${state.outgoingModeLabel}, so your speech is not entering memory; headphone tests are also excluded).`;
      }
      break;
    case 'incoming-pending':
      listenLine = `Incoming is starting for ${state.callLabel}.`;
      memoryLine = state.memoryOff
        ? 'Conversation memory is Off (0), so no new turns are kept right now.'
        : state.outgoingTranslating
          ? `${Outgoing} adds new turns now; ${state.callLabel} joins once Incoming finishes starting.`
          : `No side adds new turns yet (Outgoing is ${state.outgoingModeLabel}); ${state.callLabel} joins once Incoming finishes starting.`;
      break;
    case 'listening-pending':
      listenLine = `Listening is starting for ${state.callLabel}.`;
      memoryLine = state.memoryOff
        ? 'Conversation memory is Off (0), so no new turns are kept right now.'
        : state.outgoingTranslating
          ? `${Outgoing} adds new turns now; ${state.callLabel} joins once Listening finishes starting.`
          : `No side adds new turns yet (Outgoing is ${state.outgoingModeLabel}); ${state.callLabel} joins once Listening finishes starting.`;
      break;
    case 'listening-blocked':
      listenLine = `Listening is saved on, but paused until the missing items below are fixed, so nothing from ${state.callLabel} is captured right now.`;
      memoryLine = state.memoryOff
        ? 'Conversation memory is Off (0), so no new turns are kept right now.'
        : state.outgoingTranslating
          ? `Only ${outgoing} adds new turns to memory while Listening is paused.`
          : `Only ${outgoing} can add new turns while Listening is paused (Outgoing is currently ${state.outgoingModeLabel}).`;
      break;
    case 'listening-standby':
      listenLine = `Listening is saved on for ${state.callLabel} and waits for your first direction switch this run. Until you switch Outgoing or Incoming, nothing from ${state.callLabel} is captured.`;
      memoryLine = state.memoryOff
        ? 'Conversation memory is Off (0), so no new turns are kept right now.'
        : state.outgoingTranslating
          ? `Until that first switch commits, only ${outgoing} adds new turns to memory.`
          : `Until that first switch commits, only ${outgoing} can add new turns to memory (Outgoing is currently ${state.outgoingModeLabel}).`;
      break;
    default:
      listenLine = state.appName
        ? `Incoming and Listening are off, so nothing from ${state.appName} is captured right now.`
        : 'Incoming and Listening are off, so nothing from a call app is captured right now.';
      memoryLine = state.memoryOff
        ? 'Conversation memory is Off (0), so no new turns are kept right now.'
        : state.outgoingTranslating
          ? `Only ${outgoing} adds new turns to memory right now.`
          : `Only ${outgoing} can add new turns to memory (Outgoing is currently ${state.outgoingModeLabel}).`;
      break;
  }
  const unchangedLine = state.appName
    ? `${state.appName}'s own sound always reaches you unchanged.`
    : "Your call app's own sound always reaches you unchanged.";
  const callerCapturing = (state.route === 'incoming-on' || state.route === 'listening-active') && !state.failure;
  const hasRetainedCaller = Array.isArray(items) && items.some((item) => item.direction === 'incoming');
  const hasRetainedOutgoing = Array.isArray(items) && items.some((item) => item.direction === 'outgoing');
  const retainedNote = !callerCapturing && hasRetainedCaller
    ? 'Earlier caller turns already in memory stay available for newly started translations until cleared, forgotten, or replaced.'
    : !state.outgoingTranslating && hasRetainedOutgoing
      ? 'Earlier turns already in memory stay available for newly started translations until cleared, forgotten, or replaced.'
      : '';
  return { listenLine, memoryLine, unchangedLine, retainedNote };
}

function callContextPrivacyWords(view) {
  const engines = view.engines ?? [];
  const inEffect = engines.find((engine) => engine.name === view.engine.name);
  const label = view.engine.label || inEffect?.label || view.engine.name;
  const where = view.engine.isLocal
    ? `Translations use ${label}, on this PC: for utterances started while ${label} is selected, your speech, other callers' voices while Incoming or Listening is on, this profile context, voice style, and remembered turns stay on this PC and never leave it.`
    : `Translations use ${label}: your microphone audio, recognized and translated text, this profile context and voice style, and remembered turns are sent to ${label} for each new utterance, and caller audio is sent to ${label} for recognition while Incoming or Listening is on.`;
  if (view.engine.savedName && view.engine.savedName !== view.engine.name) {
    const saved = engines.find((engine) => engine.name === view.engine.savedName)?.label ?? view.engine.savedName;
    return `${where} ${saved} takes over once its preparation ends; utterances already started finish on ${label}.`;
  }
  return `${where} Newly started translations receive this; utterances already started finish on the engine they began with.`;
}

function generalMemoryStateWords(view) {
  const state = callContextState(view);
  if (!state.incoming || !state.memory) return '';
  if (state.memoryOff) {
    if (state.route === 'listening-active' && !state.failure) {
      return state.incomingStarting
        ? `Conversation memory is Off (0); Listening still shows Heard entries in the transcript for ${state.callLabel} while Incoming starts.`
        : `Conversation memory is Off (0); Listening still shows Heard entries in the transcript for ${state.callLabel}.`;
    }
    if (state.route === 'incoming-on' && !state.failure) {
      return `Conversation memory is Off (0); Incoming stays active for ${state.callLabel}.`;
    }
    return 'Conversation memory is Off (0); no new turns are retained.';
  }
  const held = state.count > 0 ? ` (${state.count} held)` : '';
  switch (state.route) {
    case 'incoming-on':
      return state.failure
        ? `Incoming is on for ${state.callLabel}, but speech detection is stopped.${held}`
        : state.outgoingTranslating
          ? `Both sides add turns (Incoming on for ${state.callLabel}; sound unchanged).${held}`
          : `Only ${state.callLabel} adds turns (Incoming on, Outgoing ${state.outgoingModeLabel}; sound unchanged).${held}`;
    case 'listening-active':
      if (state.failure) {
        return `Listening is on for ${state.callLabel}, but speech detection is stopped.${held}`;
      }
      if (state.incomingStarting) {
        return state.outgoingTranslating
          ? `Both sides add turns (Listening active for ${state.callLabel} while Incoming starts; sound unchanged).${held}`
          : `Only Heard speech from ${state.callLabel} adds turns (Listening active while Incoming starts; Outgoing ${state.outgoingModeLabel}).${held}`;
      }
      return state.outgoingTranslating
        ? `Both sides add turns (Listening active for ${state.callLabel}; sound unchanged).${held}`
        : `Only Heard speech from ${state.callLabel} adds turns (Listening active; Outgoing ${state.outgoingModeLabel}; sound unchanged).${held}`;
    case 'incoming-pending':
      return state.outgoingTranslating
        ? `Incoming starting for ${state.callLabel}; your voiced outgoing speech adds turns now.${held}`
        : `Incoming starting for ${state.callLabel} (Outgoing ${state.outgoingModeLabel}).${held}`;
    case 'listening-pending':
      return state.outgoingTranslating
        ? `Listening starting for ${state.callLabel}; your voiced outgoing speech adds turns now.${held}`
        : `Listening starting for ${state.callLabel} (Outgoing ${state.outgoingModeLabel}).${held}`;
    case 'listening-blocked':
      return `Listening paused until missing items are fixed; only your voiced outgoing speech can add turns.${held}`;
    case 'listening-standby':
      return `Listening waits for your first direction switch; only your voiced outgoing speech can add turns.${held}`;
    default:
      return `Only your voiced outgoing speech can add turns now; turn on Listening for caller speech.${held}`;
  }
}

function incomingListeningStateWords(view) {
  const state = callContextState(view);
  if (!state.incoming) return '';
  switch (state.route) {
    case 'incoming-on':
      return state.failure
        ? `Incoming is on for ${state.callLabel}, but speech detection stopped. Turn Incoming off and on again to retry.`
        : `Incoming is currently on for ${state.callLabel}, so caller speech is already being recognized (${state.callLabel}'s own sound plays unchanged).`;
    case 'listening-active':
      if (state.failure) {
        return `Listening is on for ${state.callLabel}, but speech detection stopped. Toggle Listening off and on again to retry.`;
      }
      if (state.incomingStarting) {
        return state.memoryOff
          ? `Listening is still active for ${state.callLabel} while Incoming starts: caller speech appears as Heard in the transcript (${state.callLabel}'s own sound plays unchanged), while conversation memory is Off (0) so nothing is retained.`
          : `Listening is still active for ${state.callLabel} while Incoming starts: caller speech is marked Heard and added to conversation memory (${state.callLabel}'s own sound plays unchanged).`;
      }
      return state.memoryOff
        ? `Listening is active for ${state.callLabel}: caller speech appears as Heard in the transcript (${state.callLabel}'s own sound plays unchanged), while conversation memory is Off (0) so nothing is retained.`
        : `Listening is active for ${state.callLabel}: caller speech is marked Heard and added to conversation memory (${state.callLabel}'s own sound plays unchanged).`;
    case 'incoming-pending':
      return `Incoming is starting for ${state.callLabel}.`;
    case 'listening-pending':
      return `Listening is starting for ${state.callLabel}.`;
    case 'listening-blocked':
      return 'Listening is on, but paused until the missing items are fixed.';
    case 'listening-standby':
      return `Listening is saved on for ${state.callLabel} and waits for your first direction switch this run. Choosing a call app does not start it.`;
    default:
      return state.memoryOff
        ? 'Listening is off. Conversation memory is also Off (0) in Session or Settings → General, so increase memory length if you want caller turns remembered.'
        : 'Listening is off. Turn it on here, on Session, or in Translation context to include caller speech in conversation memory without voicing it.';
  }
}

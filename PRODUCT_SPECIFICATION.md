# TranslationPortal — Product Specification

## Authority

This document outranks every other document, decision, and line of code in this project. `TECHNICAL_SPECIFICATION.md` is written from it and ranks second. `Fixed decisions` and `Non-goals` hold everywhere. `Guarantees` hold for every use inside `Operating envelope` and bind exactly as strongly there; outside the envelope nothing is promised. Unassigned implementation choices are deliberately open for downstream work at its own level. An explicitly pending decision remains with its named owner and is not a delegated choice. Work that finds a line here unworkable stops the dependent work and reports the conflict and a proposed amendment; independent work continues. It does not work around the line, narrow it, or change the envelope to make a failure disappear. Labels (`E1`, `F1`, `G1`, `N1`, `L1`) are permanent and are how every downstream document cites this one.

## Product

TranslationPortal is a Windows desktop app for speaking one language in a voice call while the call hears another. It sits between the user's microphone and any *call app* (a program that records a microphone and plays other people's voices, such as Discord or WeChat): the user speaks Japanese, and the call hears a synthesized English voice. Optionally it also turns what the call says into a synthesized voice, in the user's language, in the user's headphones. Its first user is a language learner practising Japanese and Chinese with friends who speak only English; it serves anyone talking across a language barrier the same way.

An *utterance* is one stretch of speech translated as a unit. An *engine* turns an utterance into its text, that text in the other language, and a synthesized voice speaking it; the *local engine* runs entirely on the PC, and a *cloud engine* is a provider's service reached with the user's own API key. The *virtual microphone* is the Windows recording device, provided by a *virtual audio device*, through which TranslationPortal's sound reaches a call app. The *outgoing direction* runs from the user's microphone to the virtual microphone; the *incoming direction* runs from a call app's sound to the user's headphones. A *profile* holds the *user's language*, the *call's language*, and a *context*, the user's description of the situation (G16). The *recent conversation* is the latest utterances of the current run, from both sides of the call, which the engine is also given (G24).

What must not go wrong: the user's own voice reaching the call while translating (G6); anything voiced for the user that the screen does not show (G18); an utterance failing silently (G19); captured speech leaving the PC under the local engine (G2), or being kept (N3); another program's sound being changed (G14); saved profiles being lost (G23).

Accepted limits:

- A translation is voiced after its utterance ends, so each side hears the other seconds late. The delay is bounded only as G5 says; under a cloud engine, or while a game or other heavy program shares the PC, it is whatever the provider, network, and hardware give.
- Recognition and translation make mistakes, and in open mic noise can be voiced as speech. The product shows what it said and promises no accuracy.
- A mistake that stays in the recent conversation can colour later translations until the user empties it (G24).
- Everyone on the call reaches the user in one synthesized voice.
- The user sets up the call app by hand (N1).
- A cloud provider's charges are the user's.

## In use

**Setup, once.** The user installs and starts TranslationPortal. It names its virtual microphone, or says what to install first (G20). The user picks their microphone and headphones and readies an engine by downloading the local models or entering a cloud provider's key (G2, G3). In Discord's voice settings they choose the virtual microphone as the input device and set Discord to transmit on voice activity, not Discord's own push-to-talk, because the translation is voiced after they stop speaking.

They create a profile, `Apex – Japanese` (G16): the user's language Japanese, the call's language English, and the context "We are playing Apex Legends. I speak casual Japanese like a laid-back anime character." They choose push-to-talk and assign its hotkey (G8, G11).

**A session.** With headphones on and Apex Legends in focus, the user switches the outgoing direction to translating (G6), holds the hotkey, says 「右に敵が二人いる、気をつけて」 with a long pause in the middle, and releases. Seconds later the call hears one sentence in the English voice the user chose, "Two enemies on the right, watch out", and none of the user's own voice (G7). The transcript shows the Japanese as recognized, the English as voiced, and the delay (G18).

To hear the call in Japanese too, the user turns on the incoming direction for Discord (L3). A friend says "Nice, let's push now"; the user hears it in Japanese, with the friend's own voice at the original volume the user set and the game's sound unchanged (G13, G14).

Each translation also draws on the recent conversation (G24). When a friend asks "Where did Wraith go?" and the user answers 「左の建物に入った」, the call hears "She went into the building on the left". With listening on, the friend's question counts even while the incoming direction is off (G25).

For a quick remark in English the user presses the pass-through hotkey, speaks, and presses it again (G6, G11). In open mic, pause detection replaces the held key (G9).

Afterwards the user closes TranslationPortal. A call app still set to the virtual microphone then receives nothing, so the user sets Discord back to their real microphone, or instead leaves TranslationPortal running in pass-through.

**When it goes wrong.** Most often the engine mishears or mistranslates. What was voiced cannot be unsaid: the transcript shows what the call heard (G18), and the user says it again, or leaves translating to cancel what is still waiting (G12). When an utterance cannot be translated at all, nothing is voiced, a sound tells the user, and the transcript gives the cause (G19). When an earlier mistake keeps colouring new translations, the user empties the recent conversation (G24).

## Non-goals

- **N1.** No integration with any particular call app: no plugin, no bot, and no reading or changing of a call app's settings. The user points the call app at TranslationPortal by hand.
- **N2.** No voice cloning: voices are stock voices an engine supplies, and none imitates the user or anyone on the call.
- **N3.** No recording or history: TranslationPortal never writes captured audio, recognized text, or translations to a file, log files included.
- **N4.** No account, no service operated for TranslationPortal, and no telemetry or usage reporting. A cloud engine is reached directly from the PC with the user's own key.
- **N5.** No version for any platform other than Windows.

## Operating envelope

Behavior outside these assumptions is not promised.

- **E1.** Keyboard focus is on the user's own desktop, not the Windows lock screen or a User Account Control prompt, and in a program that does not run elevated (as administrator) unless TranslationPortal does too.
- **E2.** The user listens on headphones: their microphone does not pick up what TranslationPortal plays.
- **E3.** TranslationPortal may be killed at any moment. Power loss, storage failure, and anything else changing its stored files while it runs are outside supported use.
- **E4.** The call app records from and plays to devices the user can choose, in the call app or in Windows, and plays through Windows' shared audio, not in exclusive mode.

## Fixed decisions

- **F1.** The product's name is TranslationPortal.
- **F2.** It is a desktop app for 64-bit (x64) Windows 11.
- **F3.** It is written in C# on .NET, and its interface is built with web technologies (HTML, CSS, JavaScript) shown in the app's own window.
- **F4.** Every component and model that TranslationPortal ships with or downloads permits redistribution and commercial use, so that every option in L1 stays available.

## Guarantees

### Engines and languages

- **G1.** TranslationPortal offers one local engine and at least one cloud engine. The user selects one engine, which serves both directions; a selection applies from the next utterance. The main window always shows which engine is selected and whether it is local or cloud.
- **G2.** The local engine needs nothing installed beyond TranslationPortal, the virtual audio device, and models that TranslationPortal downloads itself after showing their size. Once they are downloaded it works with the network disconnected, and TranslationPortal sends off the PC no captured audio, text, or context of an utterance that begins while the local engine is selected.
- **G3.** A cloud engine uses an API key the user enters for its provider. Whatever TranslationPortal sends of an utterance (audio, text, context) goes to that provider only. The key is stored readable only by the user's Windows account until the user removes it, is never displayed in full after entry, and appears in no log.
- **G4.** Languages are chosen from those the selected engine offers. Every engine offers English, Japanese, and Mandarin Chinese, each as the user's language and as the call's language.
- **G5.** With the local engine on the reference hardware (L5), nothing started by the user running except TranslationPortal and one call app, the recent-conversation length at its default (L7), and no other utterance being recognized, translated, or voiced, an outgoing utterance up to and including 10 seconds long that is voiced starts being voiced within 4 seconds of its end.

### Outgoing direction

- **G6.** The outgoing direction is in one of three modes. In *off*, the virtual microphone is silent. In *pass-through*, it carries the user's microphone unchanged and nothing outgoing is translated. In *translating*, it carries only synthesized speech and never sound from the user's microphone. Each run starts in off, and the mode changes only by the user's action, or to off under G21.
- **G7.** While translating, each utterance from the user's microphone is voiced on the virtual microphone in the call's language, in the voice the user chose for that language from those the engine offers. Utterances are voiced whole, one at a time, in the order spoken, except as G12 and G19 say.
- **G8.** The user chooses push-to-talk or open mic for the outgoing direction. In push-to-talk, an utterance is everything the microphone picks up while the push-to-talk hotkey is held, for a hold that begins while translating, whatever its length and whatever pauses it contains; it ends when the key is released, and sound outside a hold is ignored.
- **G9.** In open mic, an utterance begins when speech is detected and ends when a pause reaches the pause length, a setting.
- **G10.** In open mic, an utterance that reaches the maximum utterance length, a setting, ends there and is translated, and capture continues as a new utterance.
- **G11.** The push-to-talk hotkey and the pass-through hotkey are two different keys or key combinations the user assigns, and they act whichever program has keyboard focus. The pass-through hotkey switches translating to pass-through, and any other mode to translating unless G21 refuses the switch.
- **G12.** Leaving translating stops any voicing in progress and discards outgoing utterances not yet voiced; the transcript marks the interrupted one cut short and the discarded ones not voiced.

### Incoming direction

- **G13.** The incoming direction is on or off, whatever the outgoing mode, and each run starts with it off. While it is on, speech played by the one call app the user chose is voiced in the user's headphones in the user's language, in the voice chosen for that language, one utterance at a time in the order spoken, except as G15 and G19 say. An incoming utterance ends as G9 and G10 say, under its own settings.
- **G14.** While the incoming direction is on, the call app's own sound reaches the headphones at the original volume, a setting from silent to full; while it is off, the call app's sound reaches the user unchanged. TranslationPortal translates and changes no other program's sound, and never translates its own output.
- **G15.** An incoming utterance that would start being voiced later than the lag limit, a setting, after it ended is not voiced; the transcript marks it not voiced.

### Profiles

- **G16.** A profile is a named set of the user's language, the call's language, and a context in free text. The user creates, edits, deletes, and selects profiles. The selected profile's languages govern both directions, and a selection applies from the next utterance.
- **G17.** Every translation, in both directions, is made by a large language model given the selected profile's context and the recent conversation (G24).

### Transcript and failures

- **G18.** Every utterance in either direction appears in the transcript in the main window with its direction; the text recognized and the translated text, as far as the engine produced them; its outcome once it has one (voiced, cut short, not voiced, heard, or failed); and, once voicing starts, the delay from its end to that start. For a voiced utterance the translated text shown is exactly what was voiced, and for one cut short it is the text whose voicing was interrupted. The transcript holds the current run only.
- **G19.** An utterance the engine cannot translate or voice (an engine error, an unreachable provider, a rejected key) is not voiced and not retried. The transcript marks it failed and gives the cause, a short sound plays in the user's headphones, and later utterances are attempted as usual.

### Setup and storage

- **G20.** TranslationPortal shows the name of its virtual microphone as a call app lists it. When no virtual audio device it supports is installed, it says so and names what to install and where to get it.
- **G21.** A direction runs only while everything it needs is present: the virtual microphone and the user's microphone for outgoing; the chosen call app and the headphones for incoming; and, to translate, an engine that is ready (local models downloaded, or a cloud key entered) and offers both languages of the selected profile. A switch into a mode that lacks something is refused and changes nothing; when something goes missing during use, that direction goes to off. Either way the main window names what is missing.
- **G22.** Starting TranslationPortal while it is running starts no second copy and shows the running copy's window.
- **G23.** Profiles, hotkeys, device and engine choices, and settings saved before TranslationPortal exits or is killed are in effect at its next start.

### Recent conversation

- **G24.** The recent conversation is the latest utterances of the current run: outgoing ones the transcript marks voiced, and incoming ones, heard ones included, that the transcript shows recognized text for. Each carries its recognized text and any translated text. It holds up to the recent-conversation length, a setting counted in utterances, within any size cap set under L7; at zero it is empty. Selecting another engine or another profile empties it, and an utterance that began before the selection never enters it and is never given what enters it afterwards. A control in the main window empties it at any time.
- **G25.** Listening is a setting, off until the user turns it on. While it is on and the incoming direction is off, TranslationPortal recognizes speech played by the chosen call app and shows each utterance in the transcript as an incoming one marked heard; it voices nothing and leaves the call app's sound unchanged. Listening runs only while the chosen call app is present and the engine is ready; otherwise the main window names what is missing. The main window shows whenever it is listening.

## Left open

- **L1.** The user decides whether and how TranslationPortal is released: kept private, free under the MIT license, or paid. Each consequence is a proposal awaiting the user: private needs nothing more; MIT publishes the source under that license; paid needs a revision of this document saying how it is charged. No capability here depends on the answer, and naming one of the three settles it.
- **L2.** The technical writer chooses how the virtual audio device is provided, shipped with TranslationPortal or a named third-party product the user installs, under G20 and F4.
- **L3.** The technical writer chooses how the user points the incoming direction at a call app, by choosing the running app in TranslationPortal or by selecting a TranslationPortal playback device for the call app, under G13, G14, G25, and N1.
- **L4.** The technical writer chooses the local engine's models and the first cloud provider, under F4, G1 to G5, and G17.
- **L5.** The user names the PC that G5 is measured on. The question: "Which PC must the local engine keep G5's delay on: its processor, memory, and graphics card?" The proposal awaiting the user is that the technical writer then fixes the reference hardware, no more demanding than that PC, and that TranslationPortal shows it before the local models download. Until the user answers, G5 and `Done when` check 6 wait and everything else proceeds; naming the PC's parts settles it.
- **L6.** The technical writer sets the maximum length of a context, no less than 1,000 characters. The profile editor shows the limit and accepts no text beyond it.
- **L7.** The technical writer sets the default recent-conversation length, no fewer than six utterances, and its largest value, and may cap the total text the recent conversation holds, dropping the oldest utterances first, under G5 and G24.

## Done when

Each check is made on Windows 11, with headphones on, by someone who did not build the product.

1. TranslationPortal is started fresh with Discord set to the virtual microphone and a full-screen game in focus. The profile is Japanese-to-English in push-to-talk, with the open-mic pause length and maximum utterance length both set shorter than ten seconds. Before any switch, nothing the tester says reaches the far end. The tester presses the pass-through hotkey, which switches to translating, then holds the push-to-talk hotkey, says a Japanese sentence with a ten-second pause in the middle, releases, and then speaks without holding it: the far end hears one English sentence covering both halves, beginning after release, never the tester's own voice, and nothing for the unheld speech. The pass-through hotkey, pressed again in the game, lets the far end hear the tester's own voice; pressed once more, it returns the next held sentence to English. A second call app set to the virtual microphone gives the same results with nothing changed in TranslationPortal.
2. With the incoming direction on for the call app and a song playing in another program, a friend speaks English in the call. With the original volume silent, the tester hears the friend's words in Japanese and none of the friend's own voice; at half, the friend's voice is heard quieter beneath the Japanese. The song plays unchanged throughout, and none of its words appear in the transcript. With the lag limit at its shortest and the friend talking without a break for a minute, the Japanese voice never runs further behind than the limit, and the transcript marks the skipped utterances not voiced. With the incoming direction off, the friend is heard as in a call without TranslationPortal.
3. A profile's context reads "My friend ミカ is always called Captain M in English." A sentence naming ミカ is voiced, and shown in the transcript, with "Captain M"; under a second profile without that context it is not. TranslationPortal is then killed from Task Manager and restarted: both profiles are there with their languages and contexts, and the sentence is again voiced with "Captain M".
4. With the local engine selected, its models downloaded, and the network disconnected, a held Japanese sentence is recorded from the virtual microphone by another program on the PC: the recording holds the English sentence and none of the tester's voice.
5. With a cloud engine selected and the network disconnected, the tester speaks an utterance: the virtual microphone stays silent, a sound plays in the headphones, and the transcript marks the utterance failed and says why. With the network restored, the next utterance is voiced and the failed one never is.
6. On the reference hardware (L5) under G5's conditions, a Japanese utterance of the longest length G5 covers, spoken in push-to-talk and again in open mic, starts being voiced in English within G5's limit after it ends, and the transcript shows that delay.
7. With listening on, the incoming direction off, and the recent-conversation length at its default, a friend asks in the call "Has your sister found her keys?" Once the transcript shows the question, the tester answers 「まだ探している」: it is voiced as the sister still looking ("She is still looking for them"). The tester empties the recent conversation and gives the same answer: it is voiced without "she". The friend asks again; once the transcript shows it, the tester selects another engine and answers: again it is voiced without "she".

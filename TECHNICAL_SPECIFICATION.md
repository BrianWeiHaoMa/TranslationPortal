# TranslationPortal — Technical Specification

## Authority

`PRODUCT_SPECIFICATION.md` outranks this document. This document ranks second and outranks every other document, decision, and line of code in this project. Product decisions are not restated here: this document is read together with `PRODUCT_SPECIFICATION.md`, never instead of it. `Approach`, `Foundations`, `Composition`, `State`, `Standing rules`, and `Product decisions settled here` hold unconditionally and are checked by reading the built system. `How the guarantees hold` is true while the system runs, for every run inside the product's operating envelope and inside `Substrate assumptions`, which narrow no product guarantee; where an entry names a limit, the limit is part of the decision. Unassigned implementation choices are deliberately open for downstream work at its own level. An explicitly pending decision remains with its named owner and is not a delegated choice. Work that finds a line here unworkable stops the dependent work and reports the conflict and a proposed amendment; independent work continues. It does not work around the line or add an assumption to make a failure disappear. A conflict that reaches a product line is resolved by amending `PRODUCT_SPECIFICATION.md` first. Labels (`S1`, `R1`, `P1`, `T1`) are permanent and are how plans cite this document.

## Approach

TranslationPortal is an audio router with one slow lane. Sound enters from the microphone and from the call app and leaves at the virtual microphone and the headphones. The fast lane copies the microphone to the virtual microphone at a gain. The slow lane cuts captured sound into utterances, takes each through the three steps of the engine it was stamped with when it began, and voices the whole result or nothing. Every mode, gain, and utterance has one owner on one thread, so what the call hears and what the screen shows are decided in one place from one state.

One main process runs the audio threads, the one thread that owns the product's state, and the window; while the local engine is in use it also runs one child process holding the local models. The steps of one utterance run one after another, and the two directions run side by side. One copy of TranslationPortal runs per Windows sign-in (G22).

## Foundations

- **Runtime.** C# on .NET 10, `win-x64` only, published self-contained: the app folder is all a PC needs to run it.
- **Window.** One WebView2 control on the Evergreen runtime (S9). The interface is HTML, CSS, and JavaScript files in the app folder, written with no JavaScript build step and no package manager.
- **Audio.** WASAPI in shared mode through NAudio 3, which includes process loopback capture.
- **Local inference.** whisper.cpp through Whisper.net and llama.cpp through LLamaSharp 0.30 or later (its llama.cpp loads the translation model), each shipped as its CPU build and its CUDA 12 build, with NVIDIA's CUDA 12 runtime libraries (`cudart`, `cublas`, `cublasLt`) and Microsoft's C++ runtime in the app folder. ONNX Runtime's CPU build runs the speech detector (Silero VAD) and the voice model (Kokoro, with MisakiSharp's text front ends).
- **Storage.** Plain files under `%LOCALAPPDATA%\TranslationPortal\`: `settings.json`, the cloud key file, the `models` folder, and WebView2's own data folder. No database, and no registry values but the Windows Error Reporting exclusion (S13).
- **Packaging.** The published folder; how it reaches a PC is T4.

## Composition

Six parts. Windows' audio system, the virtual audio device, the call app, the cloud provider, and the model host are outside systems, each touched by exactly one part.

### Directions

Owns the outgoing mode, the incoming switch, listening, every utterance, the transcript, and the recent conversation. It runs on one thread; every other part hands it events (an intent, a key, a presence change, captured sound, a finished engine step, a tick of the clock) and never touches its state. From that state it alone computes what each direction lacks (G21), the microphone gain, and what is voiced next. It cuts open-mic and call-app sound into utterances with the speech detector, in the main process, whichever engine is selected, after bringing call-app sound to a standard level.

### Audio

Owns every Windows audio object and is the only part that opens one. Across its boundary:

- **Captured sound.** The microphone and the call app, each as blocks of mono 16 kHz 32-bit float samples stamped with the instant of the block's first sample, for as long as Directions keeps that capture open; and the microphone's level, a peak from 0 to 1.
- **The virtual microphone** takes exactly two inputs: the microphone through one gain from 0 to 1 that Directions sets, and one clip at a time. Directions sets each gain from an instant: for a gain that a hold's press, release, or cancel changes, that event's instant, and otherwise the instant it sets it. A microphone sample takes the gain set from the latest instant at or before the one it was captured at, and Audio passes it on only once Directions has confirmed the gain through that instant.
- **The headphones** take clips and the product's sounds, mixed, and are never VB-CABLE's playback endpoint.
- **A clip** is mono 32-bit float samples with their sample rate, a gain, an identifier, and, when Directions sets one, a latest start. Audio converts to the endpoint's format. For each clip it reports either that it expired, because its first sample would begin to play at the endpoint after the latest start, in which case nothing of it is played, or its end: played whole, stopped, or lost with its endpoint. Before that end it reports the clip's start, the instant its first sample began to play at the endpoint, unless the clip ended before any of it played. A stop names one clip, and once it arrives Audio hands the endpoint nothing more of that clip.
- **Presence.** For the microphone, the headphones, the virtual microphone, and the call app: present or missing, reported at every change. An endpoint is present while Windows lists it active and its stream runs (S7). A chosen device is the active endpoint with its stored identifier or, when none has it, the only one of its kind with its stored name.
- **The call app** is stored as its executable's path and the product and company names its version information gives, and is the running processes with that path and those names, and their descendants. When no process has that path and those names, neither stored name is empty, and every running process whose executable has the same file name and names shares one other path, that path replaces the stored one; otherwise the call app is missing. A call app of which TranslationPortal is a descendant is reported missing, as having started TranslationPortal. Audio supplies the list of running programs to choose from, and TranslationPortal is never on it.

### Hotkeys

Owns the keyboard registration. It reports to Directions one press when an assigned combination becomes held and one release when any of its keys is let go, each with its instant; keyboard auto-repeat reports nothing. When asked to assign a hotkey it reports the next combination pressed. A hotkey is one key, identified by its scan code and extended-key flag (by its virtual-key code when the keyboard gives no scan code), with a set of the modifiers Ctrl, Alt, Shift, and Win; that identity is what Settings stores and compares.

### Engines

One boundary serves both engines, and Directions calls nothing else of an engine:

- `recognize(samples, language)` gives text;
- `translate(text, from, to, context, conversation)` gives text, where the conversation is the recent conversation in order, each utterance with its direction, its recognized text, and its translated text if it has one;
- `synthesize(text, language, voice)` gives one whole clip;
- `prepare()` ends when the engine can serve, or in a failure;
- an engine states whether it is ready, its languages, its voices for each language, and which voice is the default.

The engines are named `local` and `gemini`, a voice by the name its engine gives it, and languages `en`, `ja`, and `zh` (Mandarin Chinese): at this boundary, in `settings.json`, and in export files. A step ends in its result or in a failure carrying one cause (`no speech`, `provider unreachable`, `key rejected`, `engine error`) and one sentence for the transcript that quotes nothing of the utterance. Recognition is told its language and never guesses one; sound in which it finds no words is `no speech`. An engine's `translate` returns only text that its own `synthesize` speaks as plain words, with nothing its voice model reads as a control (S11). An engine never shortens or drops the context or conversation it is given: a request that does not fit fails. Directions can abandon any step, and an abandoned step's result is discarded.

**The local engine** runs its models in the engine host, a child process, because their CUDA backend can end its process on an error (S10). The host uses the CUDA builds when they start and load the models on the PC's NVIDIA graphics card; when they do not, the CPU builds serve for the rest of the run. The host opens no network connection and writes no file. The main process talks to it over the child's standard input and output and treats its exit as a failure of every step it held. The main process places itself in a job object that ends its processes when the job's last handle closes, and holds the only handle, so the host is in that job from its first instant (S5). The local engine also owns the `models` folder: a manifest built into the app names each file's address at a fixed revision, its size, and its SHA-256.

**The cloud engine** calls the provider over HTTPS from the main process and owns the cloud key file.

### Settings

Owns `settings.json`, one document holding everything G23 covers and nothing else, and is the only part that opens it. Settings alone defines the document's shape; after every replacement it hands Directions the whole new document as typed values, never choice by choice.

### Window

Owns the WebView2 control. The page sends intents, each a name with arguments, answered as accepted or refused with a reason. The host sends the whole view state whenever it changes, transcript entries whole by number and revision (a later revision of the same number replaces the earlier), and the microphone level; the page acknowledges each entry by its number and revision. The host defines every message's shape. The page shows only what it was sent, keeps nothing between runs, and loads only files from the app folder.

## State

- **Settings.** `settings.json` is the record of truth for everything G23 covers; when it is absent the document is the defaults. Settings changes it only by writing the whole new document to a new file beside it, closing that file, and moving it over `settings.json` (S4). A change takes effect in Directions and appears in the window only after the move succeeds. If the write or the move fails, the file and the running state stay as they were and the window says the change was not saved.
- **Export and import.** The document carries the version of the build that wrote it. An export file is the document's UTF-8 JSON text, one line feed, and the lowercase hexadecimal SHA-256 of every byte before that line feed. Import refuses a file whose hash does not match or whose version is greater than the build's, and upgrades an older one as it reads. Settings reads and checks the file once, hands Window that document to show against the current one, and on confirmation replaces `settings.json` with exactly that document by the same move. Directions takes it as one new document and then acts as G16, G21, and G24 say for what differs.
- **Models.** The local engine is ready exactly when every file the manifest names is present under its final name. A download writes under a temporary name and renames the file once its SHA-256 matches, so a cancelled or killed download leaves the engine not ready. Removing the models ends the engine host and deletes the files.
- **Cloud key.** The key file is replaced the way `settings.json` is and deleted when the user removes the key; a replacement file a kill left beside it is deleted at the next start.
- **Everything else** (modes, utterances, the transcript, the recent conversation, captured sound) lives only in memory. When the main process dies, Windows ends the engine host (S5), the virtual microphone carries nothing, the call app plays on untouched, and the next run starts with both directions off.

## How the guarantees hold

### G2, N3. Nothing captured leaves the PC or reaches a file

Captured sound, recognized text, and translations exist only in the memory of the main process and, under the local engine, of the engine host, which has no network code; recognized text and translations are also in the page's. The cloud engine is the only code that sends anything of an utterance, and Directions calls it only for an utterance stamped with it. The model download sends only requests for the manifest's addresses. The WebView2 environment is created with crash reporting to Microsoft off, autofill off, and password saving off (S9). Before it starts the engine host, the main process excludes its own executable and the host's from Windows Error Reporting for the current user (S13), so Windows Error Reporting makes no report of a crash of either. Held by discipline: R3, R4.

### G3. The cloud key

The key is kept only in the key file, protected for the current Windows user (S6), with a mark saying whether it was checked. The page sends a typed key once; no message to the page carries more than whether a key is stored, its mark, and its last four characters. `settings.json` has no place for a key, so no export holds one. The check is one request for the provider's model list carrying the key and nothing else: success stores the key as checked; an answer that names the key as invalid is a rejection and stores nothing; no answer, or any other answer, stores it as unchecked.

### G5. Four seconds

G21 is decided from readiness alone, never from `prepare()`. The selection of an engine, and a switch into a mode that recognizes or translates, take effect when that engine's `prepare()` has ended, so no utterance waits for models to load; until then the window shows the engine or mode as it was. After a `prepare()` that ended in a failure, each utterance fails with that cause (G19) and the next one tries again. Under the local engine each step starts when the one before it ends, nothing on the path reads the network or waits on the disk, and the clip is synthesized whole before voicing, so the four seconds cover all three steps. Whether they do is settled only by measurement on the reference hardware (T1).

### G6, G26, G28, G29, G30. What the call can hear

Audio plays to VB-CABLE's playback endpoint, and only what is played there reaches the call (S2). The virtual microphone has two inputs and no operation that could carry anything else. Directions sets the microphone gain from the outgoing mode: 0 in off; 1 in pass-through; in translating, the outgoing original volume while open mic is chosen or a hold is being captured, and 0 otherwise. Because a sample takes the gain in force when it was captured, nothing the microphone picks up after the gain becomes 0 reaches the virtual microphone, and Audio drops what it has not yet handed to the endpoint. Directions gives the virtual microphone a clip only for an outgoing utterance that is not a test, while the mode is translating. Sounds, tests, samples, the monitor copy, and incoming voices are headphone operations. Directions hands Audio an outgoing clip's monitor copy together with the clip, and Audio plays the copy on the headphones in step with the clip while the headphones are present, and drops it when the clip expires. A gain Directions has not set is 0. Limit: what another program or Windows itself plays to the virtual audio device (E5).

### G7, G12, G13, G19. Whole, in order, or not at all

Each direction keeps its utterances in the order they began and voices one at a time: an utterance is voiced only when it is the oldest unfinished one of its direction and Directions holds its whole clip. A failure at any step marks the utterance failed, plays the failure sound, voices nothing, and retries nothing; the next utterance proceeds. When the engine host exits, the utterances it held fail with that cause and a new host is started for the next. Leaving translating, or a cancel, stops the outgoing clip being played and its monitor copy by their identifiers (cut short, or not voiced when Audio reports no start for the clip), abandons the steps of the outgoing utterances behind it and discards the one being captured (not voiced), and ends the hold; a cancel, or the outgoing mode leaving off, ends a test the same way. No stop names an incoming clip, except that the incoming direction going off stops its clip being played (cut short, or not voiced when Audio reports no start for the clip), abandons the steps of the incoming utterances behind it, and discards the one being captured (not voiced). Held by construction: nothing is played before the whole clip exists.

### G8, G11. Keys

Hotkeys reads the keyboard through Raw Input registered to receive input while another program has focus (S3): it sees presses and releases and takes no key from the focused program. `RegisterHotKey` and low-level keyboard hooks are not used: the first reports no release, and Windows can remove the second without notice (S3). A push-to-talk hold begins at a press while the outgoing mode is translating or a test awaits its utterance, and ends at the release, at a cancel, or when that mode or test ends. Its utterance is the microphone samples whose instants fall from the press to the release, kept in memory with no limit on length. Settings refuses a hotkey equal to another. Limit: a press or release made while the keyboard focus is where E1 excludes.

### G14, G25. Only the call app, and unchanged

The call app is captured by process loopback of its process trees (S1), which carries no other program's sound except that of programs the call app started (G14), and none of TranslationPortal's own. Audio keeps that capture open only while the incoming direction is on or listening is running, and listening starts only after the run's first successful switch. Audio opens each stream on its endpoint's identifier, never through Windows' communications role or with the communications category, and opts each stream it plays out of ducking other programs and out of being ducked, before the stream starts (S14). TranslationPortal never sets another program's volume or mute (R2), so the call app's sound, and every other program's, reaches the user as Windows plays it. Limit: the capture follows the call app's mute in Windows' volume mixer (S1), so a call app muted there gives nothing to recognize (E6); speech Windows captures as silence gives nothing to recognize either (G13, G25); and a Bluetooth headset whose microphone Audio opens can play in its mono call mode (G14).

### G15, G27. Lag limits

An utterance ends at the instant its key is released, its pause reaches the pause length, or it reaches the maximum length. Its voicing starts at the instant Audio reports for its clip. The delay the transcript shows and G5's four seconds measure between those two instants. An utterance under a lag limit is handed to Audio with its end plus the limit as the clip's latest start; one Audio reports expired, or one already past its limit before the hand-over, is marked not voiced.

### G1, G16, G24. One stamp per utterance

When it begins (a key press, or speech detected), an utterance is stamped with the selected engine, the profile governing its direction as that profile then stands, the voice chosen for its target language or the engine's default, and the conversation generation. Every later step uses the stamp, never the current selection. Selecting another engine, or changing which profile governs a direction, raises the generation and empties the recent conversation. An utterance enters the recent conversation, and is given it at translation, only while its stamp equals the current generation; otherwise it is given an empty one. The main-window control empties the recent conversation without raising the generation. An engine is released only when no utterance stamped with it remains.

### G18. The screen shows what was voiced

The transcript is Directions' state, not the page's. An entry's translated text is the very string given to `synthesize`, and Directions hands the clip to Audio only after the page has acknowledged the entry carrying that text. When the page's process fails, Window loads the page again and Directions sends the state and every entry again; an utterance whose entry is not acknowledged waits, and its lag limit can mark it not voiced. Limit: how a voice model pronounces the plain words it is given (S11).

### G21. What a direction lacks

Directions recomputes what each direction lacks whenever Audio reports presence, an engine's readiness changes, or a profile, engine, device, or call app is chosen, and acts on the result before it handles the next event. Whatever Audio cannot determine counts as missing.

### G22. One copy

The first act of the main process is to take a named mutex. A copy that finds it held asks the running copy to show its window and exits before opening a device, a file, or an engine.

### G23, G31. Saved state

Everything G23 covers is in one file that is only ever replaced whole (State, S4), so a kill leaves every saved choice or the whole document before it, and an import is all or nothing. A device is stored with the name Windows showed and the call app with its path, so one absent on this PC can still be named as missing.

### G32. Theme

The host reads Windows' app colour mode and is told when it changes (S8), resolves the user's choice to light or dark, and sends that in the view state. The page never consults its own colour-scheme query.

## Substrate assumptions

The arrangements rely on these assumptions, and none narrows a guarantee inside the product's operating envelope.

- **S1.** On Windows 11, a process-loopback capture in include-tree mode contains the render streams of the target process and its child processes and of no other process, and falls silent when that program is muted in Windows' volume mixer. T3 holds the reported exception, which G13 and G25 leave unpromised. (https://learn.microsoft.com/en-us/windows/win32/api/audioclientactivationparams/ne-audioclientactivationparams-process_loopback_mode, Windows build 20348 and later; the session mute measured on build 26200, https://github.com/iainchesworthlabs/iclforge/blob/5b4d9cd/apps/crucible/spikes/README.md)
- **S2.** What is played to VB-CABLE's playback endpoint is forwarded to its recording endpoint, and nothing else is. (https://vb-audio.com/Cable/, VB-CABLE Pack 46, driver 3.5.2.0)
- **S3.** A window registered for keyboard Raw Input with `RIDEV_INPUTSINK` receives the keyboard's make and break reports while it is not in the foreground, and the focused program's input is unaffected; `WM_HOTKEY` is posted on a press only; Windows silently removes a `WH_KEYBOARD_LL` hook whose callback exceeds the timeout. (https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-rawinputdevice, https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-hotkey, https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc)
- **S4.** On NTFS, which holds `%LOCALAPPDATA%` on a Windows 11 PC as installed, `File.Move` with overwrite within one folder calls `MoveFileExW` with `MOVEFILE_REPLACE_EXISTING`, and a kill of the calling process at any moment leaves the whole old file or the whole new file under the target name. (dotnet/runtime v10.0.13, `Interop.MoveFileEx.cs`; https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw; no other outcome in 300 kills and 33,778 reads on Windows 11 build 26300)
- **S5.** Windows terminates every process in a job object that has `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` when the last handle to the job closes, as it does when the process holding it dies; a process started by a member of a job is in that job. (https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects, https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)
- **S6.** Data protected with `ProtectedData` under `DataProtectionScope.CurrentUser` can be unprotected only by threads running as that Windows user and, on a domain-joined PC, by holders of the domain's DPAPI backup keys. (https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.dataprotectionscope, .NET 10; https://learn.microsoft.com/en-us/windows/win32/seccng/cng-dpapi-backup-keys-on-ad-domain-controllers)
- **S7.** Windows reports through `IMMNotificationClient` when a playback or recording endpoint is unplugged, disabled, or removed, and fails a stream on an endpoint that has gone with `AUDCLNT_E_DEVICE_INVALIDATED`. (https://learn.microsoft.com/en-us/windows/win32/coreaudio/device-events, https://learn.microsoft.com/en-us/windows/win32/coreaudio/recovering-from-an-invalid-device-error)
- **S8.** `UISettings.GetColorValue(UIColorType.Foreground)` tells Windows' app colour mode, and `UISettings.ColorValuesChanged` fires when the user changes it. (https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-windows-themes)
- **S9.** The WebView2 Evergreen runtime is part of Windows 11; content mapped with `SetVirtualHostNameToFolderMapping` is read from the folder; with `IsCustomCrashReportingEnabled` set, crash data is not sent to Microsoft. (https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/evergreen-vs-fixed-version, https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content, WebView2 SDK 1.0.4314.35 `CoreWebView2EnvironmentOptions`)
- **S10.** The CUDA backend that llama.cpp and whisper.cpp share can end its process on a CUDA error instead of returning it; Whisper.net and LLamaSharp each load a CPU or a CUDA 12 native build chosen at run time. (`ggml/src/ggml-cuda/ggml-cuda.cu`, `ggml_cuda_error`, at the commits Whisper.net 1.9.1 and LLamaSharp 0.30.0 build; their `NativeLibraryLoader.cs` and `NativeLibraryConfig`)
- **S11.** Kokoro speaks the phonemes its front end produces from the text, at 24 kHz mono. Gemini 3.8's speech models (`gemini-3.8-flash-tts`, `gemini-3.8-flash-lite-tts`) treat the `text` field as a verbatim transcript, except inline tags such as `<sigh>`, which they voice as events, and return 24 kHz mono 16-bit PCM in English, Japanese, and Chinese; its transcription model takes the spoken language as a parameter; its model list answers a request carrying only an API key. (https://huggingface.co/hexgrad/Kokoro-82M; https://aistudio.google.com/docs/speech-generation, https://aistudio.google.com/docs/transcribe, `v1beta`, read 2026-11-23)
- **S12.** Licences: Whisper large-v3-turbo, MIT; Hy-MT2, Apache-2.0; Kokoro-82M and its voices, Apache-2.0; Silero VAD, MIT; Whisper.net, LLamaSharp, and NAudio, MIT; ONNX Runtime, MIT, its CPU build containing code from Eigen under MPL-2.0, which permits redistribution and commercial use inside a larger work under other terms on the conditions of its sections 3.2 to 3.4, among them that the code's source is available to recipients and they are told how to obtain it; MisakiSharp, Apache-2.0, except its eSpeak fallback and its number verbalization, which its notice derives from GPL-3.0 and LGPL-2.1 sources, the silver entries of its English lexicons, which misaki generated with eSpeak NG (GPL-3.0), and its v1.1 Mandarin table, built from CC-CEDICT (CC BY-SA 4.0); NVIDIA's CUDA licence lets an application redistribute `cudart`, `cublas`, and `cublasLt`. (each project's licence file as of 2026-11-23; https://github.com/Lyrcaxis/MisakiSharp/blob/beb91a9/NOTICE; https://github.com/hexgrad/misaki/issues/51; https://github.com/Lyrcaxis/MisakiSharp/blob/beb91a9/generators/generate_zh_dict_v2.py; https://docs.nvidia.com/cuda/archive/12.4.1/eula/index.html, Attachment A; Microsoft.ML.OnnxRuntime 1.24.4, whose `ThirdPartyNotices.txt` lists Eigen under MPL v2.0 and whose `win-x64` library embeds the path of ONNX Runtime's `EigenNonBlockingThreadPool.h`; https://www.mozilla.org/en-US/MPL/2.0/, sections 3.2 to 3.4)
- **S13.** `WerAddExcludedApplication` with `bAllUsers` false adds an executable, named by its file name, to the current user's list of applications excluded from Windows Error Reporting, kept under `HKEY_CURRENT_USER`. Without that exclusion, Windows Error Reporting handles a crash by default and, where the user allows optional diagnostic data, can send memory dumps that hold portions of the process's memory. (https://learn.microsoft.com/en-us/windows/win32/api/werapi/nf-werapi-weraddexcludedapplication; https://learn.microsoft.com/en-us/windows/win32/wer/wer-settings; https://learn.microsoft.com/en-us/windows/privacy/configure-windows-diagnostic-data-in-your-organization)
- **S14.** Windows treats a stream opened on a communication device as a communication stream and, when one opens, lowers the other programs' non-communication streams then playing as the user's Communications setting says, by 80% by default, except streams whose session opted out with `IAudioSessionControl2::SetDuckingPreference`, which takes effect when the stream next starts; `IAudioClientDuckingControl::SetDuckingOptionsForCurrentStream` with `AUDIO_DUCKING_OPTIONS_DO_NOT_DUCK_OTHER_STREAMS` keeps a render stream from lowering other streams, on Windows build 20348 and later. (https://learn.microsoft.com/en-us/windows/win32/coreaudio/using-the-communication-device; https://learn.microsoft.com/en-us/windows/win32/coreaudio/stream-attenuation; https://learn.microsoft.com/en-us/windows/win32/coreaudio/disabling-the-ducking-experience; https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclientduckingcontrol-setduckingoptionsforcurrentstream)

## Standing rules

- **R1.** Only Directions changes a mode, an utterance, the transcript, or the recent conversation, and only on its own thread.
- **R2.** Only Audio opens a Windows audio object. The virtual microphone keeps its two inputs and no change adds a third. TranslationPortal never sets another program's volume or mute, or a Windows default device.
- **R3.** Only the cloud engine, the key check, and the model download open a network connection. The engine host and the page open none.
- **R4.** No captured sound, recognized text, or translation is written to any file, and the key to none but the key file and the file about to replace it. Logs and diagnostics hold stages, durations, and causes only.
- **R5.** Only Settings opens `settings.json` or the file about to replace it, and an export file is the only other place anything G23 covers is written.
- **R6.** The local engine's models run only in the engine host, and each runs on the CPU when the graphics card cannot serve: no feature requires one.
- **R7.** Every instant is read from one monotonic clock handed to the parts at start.
- **R8.** Every automated check passes in seconds on a PC with no graphics card, no audio device, no network, and no downloaded model, on stand-ins placed only at the Windows edge of Audio and Hotkeys, at the Engines boundary, and at the clock. One separate check runs the real local engine on the CPU over a few short utterances that cover the three languages, asserts only that each step returns output in the expected language, and prints the text to be read for sense. No check asserts a delay: G5 is measured on the reference hardware.
- **R9.** Everything shipped or downloaded is under a licence F4 allows, and nothing derived from eSpeak or from other copyleft code or data ships, except the code under the Mozilla Public License 2.0 inside ONNX Runtime's CPU build, which ships only as part of that build as Microsoft publishes it, on that licence's conditions for an executable form: beside its licence and notices, with recipients told how to obtain that code's source (S12).

## Product decisions settled here

- **P1.** (L2) The virtual audio device is VB-CABLE by VB-Audio, a product the user installs; TranslationPortal does not ship it. TranslationPortal plays to its playback endpoint and shows, as the virtual microphone's name, the name Windows gives its recording endpoint (`CABLE Output (VB-Audio Virtual Cable)` as installed). When it is absent, TranslationPortal names VB-CABLE and `https://vb-audio.com/Cable/`.
- **P2.** (L3) The user points the incoming direction at a call app by choosing it, in TranslationPortal, from the running programs.
- **P3.** (L4) The local engine recognizes with Whisper large-v3-turbo, translates with Tencent Hy-MT2, and voices with Kokoro-82M v1.0. It offers English, Japanese, and Mandarin Chinese only, with that model's 28 English, 5 Japanese, and 8 Mandarin voices.
- **P4.** (L4) The first cloud engine is Google's Gemini API, reached with an API key from Google AI Studio. It offers English, Japanese, and Mandarin Chinese only, with Gemini's 30 prebuilt voices for each.
- **P5.** (L5, the user's answer) The reference hardware is a PC with a GeForce RTX 4080 (16 GB), a Ryzen 9 9950X3D, and 96 GB of memory, with NVIDIA's display driver installed. TranslationPortal shows it beside the download size before the local models download.
- **P6.** (L6) A context holds at most 2,000 characters, counted as UTF-16 code units.
- **P7.** (L7) The recent-conversation length defaults to 8 utterances and goes up to 20. The recent conversation holds at most 4,000 characters of recognized and translated text together, counted the same way.

## Left open

- **T1.** Model size (G5). The implementer decides which Hy-MT2 size (7B or 1.8B), each model's quantization, and the translation context length, by measuring `Done when` check 6 on the reference hardware and the graphics memory in use beside a running game. Constraint: the models of P3, R9, and G5, and a translation context length that holds a context of P6's length and a recent conversation of P7's size beside a 10-second utterance and its translation. Until measured: Whisper large-v3-turbo `q5_0`, Hy-MT2-7B `Q4_K_M`, and Kokoro at full precision.
- **T2.** When the local models are loaded and released. The implementer decides by measured load time and graphics memory. Constraint: the G5 entry and the stamp entry's last line. Until measured: loaded when the local engine is selected and ready, and released when another engine is selected and no utterance stamped with it remains.
- **T3.** Call apps under process loopback (G13, G14, G25). An open report (microsoft/Windows-classic-samples issue 414) shows a Teams meeting captured as silence on several PCs and, on one audio driver, a stream captured as silence once marked communications-category, against S1 (G13). Before anything is built on the call-app capture, the implementer checks on the reference PC, with Discord in a call, that the capture carries the call's sound. If it does not, the arrangement for G13, G14, and G25 is unmade and returns to the user, whose alternative is a second playback device that the call app plays to. The same check confirms that, with Windows' Communications setting at its default, opening the microphone, set as Windows' default communications device, the headphones, and the virtual microphone lowers no other program's sound; if it does, the arrangement for G14 returns to the user the same way.
- **T4.** Packaging. How the published folder reaches a PC (an archive or an installer) is the implementer's until the user settles L1. Constraint: per user, no elevation, no service, and nothing G2 forbids.
- **T5.** English words outside the lexicon. How Kokoro's English front end pronounces a word its lexicon lacks, and reads numbers, without the parts R9 excludes, is the implementer's choice among permissively licensed means. Until one is chosen: such a word is spelled letter by letter, and numbers are read by a routine written for the app.

# Manual checks

These are the checks the automated tests cannot make: they need a PC with real audio devices, a signed-in desktop, a call app, or a person listening and pressing keys. What runs without those is checked by `dotnet test` at the repository root. The product's own acceptance checks (`PRODUCT_SPECIFICATION.md`, *Done when*) are made by a tester on the finished product; entries for them join this list as the parts they need are built.

Every entry has the same parts, and an entry added later keeps them:

- **Needs:** what must be installed, connected, and set before starting.
- **Do:** the exact commands and actions.
- **Pass:** what a pass shows.
- **Failure:** what a failure shows, and what follows from it.
- **Settles:** the specification lines the result decides (labels from `PRODUCT_SPECIFICATION.md` and `TECHNICAL_SPECIFICATION.md`).

An entry marked **Waiting** cannot be made yet; it says what it waits for.

## Before any check

Build once with the .NET 10 SDK, from the repository root:

```
dotnet build
```

- The app is `src\TranslationPortal\bin\Debug\net10.0-windows\win-x64\TranslationPortal.exe`.
- The probe is `src\TranslationPortal.Probe\bin\Debug\net10.0-windows\win-x64\TranslationPortal.Probe.exe`. Run it from a terminal (PowerShell or Command Prompt) in that folder, as `.\TranslationPortal.Probe.exe` followed by a mode; with no mode it lists its modes. Ctrl+C ends any mode early and closes what it opened.

The probe opens the microphone, the headphones, and the virtual microphone only the way the app opens them, through the app's own audio code. It prints levels, formats, counts, and times, and nothing else: it writes no file, records nothing, and changes no volume, mute, or default device. Before it captures any sound it adds its own executable to Windows Error Reporting's excluded applications for your account, as the app does for itself, so a crash of it sends no memory dump.

Names of devices are given as Windows shows them; part of a name is enough when only one device has it (`"CABLE Input"`, `"Headset"`). `.\TranslationPortal.Probe.exe devices` lists them.

## T3, first half: the call app's capture carries the call's sound

- **Needs:** the reference PC; Discord signed in and in a voice call with a friend, playing the call on your headphones; a second program, such as a web browser, playing a song on the same headphones. The song's program must not have been started by Discord.
- **Do:**
  1. `.\TranslationPortal.Probe.exe loopback Discord --seconds 90`. If it says there are several separate programs named Discord, run step 1 once with each process number it prints, in place of `Discord`; the call's sound is in one of them.
  2. For the first 30 seconds nobody in the call speaks, and the song plays.
  3. For the next 30 seconds the friend talks steadily, and the song keeps playing.
  4. For the last 30 seconds the friend keeps talking and you pause and restart the song a few times.
- **Pass:** each line is the level of Discord's sound over half a second. While nobody speaks the bar stays empty (around -60 dBFS or quieter, whatever the song does). While the friend speaks the level rises well above -50 dBFS and moves with their voice. Pausing or restarting the song does not move it. The summary counts the half-seconds with sound.
- **Failure:** the level never rises while you plainly hear the friend (in every run of step 1, when there were several): Windows captures this call as silence, the reported exception of T3. Then the arrangement for the incoming direction and listening (G13, G14, G25) is unmade and returns to the product's owner, whose alternative is a second playback device that the call app plays to; nothing is built on the call app's capture until then. The level moves with the song: the capture carries another program's sound, against S1; the same follows. "Windows refused: process loopback …": write down the message; the capture could not be made on this PC.
- **Settles:** T3 ("the capture carries the call's sound"), S1, and through them G13, G14, G25.

## T3, second half: opening the devices lowers no other program's sound

- **Needs:** the reference PC with the microphone, the headphones, and VB-CABLE installed (https://vb-audio.com/Cable/). In the Sound control panel (Win+R, `mmsys.cpl`): on the Communications tab, "Reduce the volume of other sounds by 80%" selected, which is Windows' default; on the Recording tab, the microphone set as the Default Communication Device (right-click it). Discord and every other call app closed, since a call app can lower other programs by itself. A web browser playing a steady sound on the headphones, such as a long tone or noise video; a song works when nothing steadier is at hand. In what follows `msedge` stands for the browser's executable name (`chrome`, `firefox`, …).
- **Do:**
  1. First check the measure follows a program's volume: `.\TranslationPortal.Probe.exe loopback msedge --seconds 20`, and halfway through drag the browser's slider in Windows' volume mixer (right-click the speaker icon, Open volume mixer) to half and back. The level should fall about 6 dB and return. If it does not move, stop: the measure cannot see a change of volume on this PC, and only your ear can judge step 2.
  2. `.\TranslationPortal.Probe.exe ducking "<your microphone>" "<your headphones>" msedge --seconds 10`, listening throughout. It stops at once if the microphone is not Windows' default communications device. Otherwise it prints the browser's level for 10 seconds before, 10 seconds while the microphone, the headphones, and the virtual microphone are open and running, opened as the app opens them, and 10 seconds after they are closed.
  3. Run step 2 twice more.
- **Pass:** every run ends "Not lowered", which means neither the middle phase as a whole nor any one second of it was more than 3 dB below the phases around it, and you hear no dip in the browser's sound during the middle 10 seconds.
- **Failure:** "LOWERED … by N dB", or a dip you hear: opening the devices lowers other programs' sound. Then the arrangement for G14 returns to the product's owner, as T3 says. "No verdict": the sound was too quiet or too unsteady to compare, a second went unmeasured, or a stream failed; play something steadier, check the devices, and run again. "Windows refused: …": write down the message; Windows would not open or start one of the streams the way the app opens it, which is itself a failure of the app's audio on this PC.
- **Settles:** T3 ("lowers no other program's sound"), S14, the G14, G25 entry, and through them G14.

## The audio edge: a microphone captured contiguously

- **Needs:** a PC with a microphone (the reference PC's will do).
- **Do:** `.\TranslationPortal.Probe.exe microphone "<your microphone>" --seconds 300`. Speak now and then, and stay quiet in between, for the five minutes.
- **Pass:** the peak level rises when you speak and falls when you stop. "breaks so far" stays 0 on every line. At the end, "breaks in the instants 0", and the least delay in the first second and in the last are within about 1 ms of each other (a busy PC can widen this; run again before calling it a failure).
- **Failure:** a break counted (the app would place some of your speech at the wrong time, so a push-to-talk hold could take sound from outside it); or the two delays more than a few milliseconds apart in run after run (the times drift from the PC's clock); or the level never moves (the wrong device, or nothing captured).
- **Settles:** the capture promise of the app's audio edge, which G6, G8, and the G6, G26, G28, G29, G30 entry rest on.

## The audio edge: a tone played to VB-CABLE, with its reported start

- **Needs:** VB-CABLE installed and both of its devices enabled; headphones.
- **Do:**
  1. `.\TranslationPortal.Probe.exe tone "CABLE Input" --record "CABLE Output"`, three times.
  2. Start a recording of "CABLE Output" in another program (Windows' Sound Recorder, or Audacity with that device chosen), run `.\TranslationPortal.Probe.exe tone "CABLE Input"`, and stop the recording.
  3. `.\TranslationPortal.Probe.exe tone "<your headphones>"`.
- **Pass:** in step 1 each run reports when the first sample began to play, a few to a few tens of milliseconds after the stream started, and three beeps heard on "CABLE Output", each arriving zero or more milliseconds after the start reported for it, the three within about 1 ms of each other, and about the same from run to run. In step 2 the recording holds three clean beeps a second apart. In step 3 you hear three beeps.
- **Failure:** a beep arriving before its reported start, or the arrivals spread by more than a few milliseconds (the delays the transcript shows, and lag limits, would be measured wrongly); fewer than three beeps, or cut ones; "Windows refused: …" with the message (the app's playback streams are refused on this PC, so the virtual microphone and the headphones could not play).
- **Settles:** the played-position promise of the app's audio edge, which G18's delay and G15 and G27 rest on; S2.

## The audio edge: VB-CABLE recognised, and devices that come and go

- **Needs:** VB-CABLE installed; a USB microphone or headset that can be unplugged.
- **Do:**
  1. `.\TranslationPortal.Probe.exe devices`.
  2. In Sound settings, rename VB-CABLE's recording device (Properties, the name at the top) to `My cable`; run `devices` again; rename it back.
  3. If VB-Audio's Hi-Fi Cable or Cable A+B is installed, look at how `devices` marks them.
  4. `.\TranslationPortal.Probe.exe microphone "<the USB microphone>" --seconds 120`; unplug it halfway.
  5. Start the app. In Sound settings, disable both VB-CABLE devices, then enable them again.
- **Pass:** step 1 says "VB-CABLE: both sides recognised" with the recording device's name; step 2 still recognises it, under its new name; step 3 marks no other cable as VB-CABLE; step 4 prints "The stream failed: Windows says the endpoint went." when unplugged and ends cleanly. In step 5 the window names the virtual microphone as call apps list it, then says "No VB-CABLE was found, so there is no virtual microphone." with `https://vb-audio.com/Cable/`, then names it again once enabled.
- **Failure:** VB-CABLE not recognised, or recognised only under its original name, or another cable taken for it (the app would play to the wrong device or say none is installed); the unplug not reported; the window not following the devices.
- **Settles:** P1, G20, S7, G21's "the virtual microphone" for outgoing.
- **Waiting:** the same with the app's microphone (unplugged: the outgoing direction goes off and the window names it missing; plugged back: named present) waits for the screen where the microphone is chosen.

## A hotkey acting while a full-screen game has focus

- **Needs:** a signed-in desktop; the app built; a game, or any full-screen program, that shows when it receives F9 (a key binding set to F9, or a chat box). The app's default hotkeys are F9 (pass-through) and F8 (push-to-talk).
- **Do:**
  1. Start the app, then the game full screen, and press F9 in the game.
  2. Alt+Tab to the app's window.
  3. With the app's window focused, press F9 again.
  4. From a terminal on that desktop, at the repository root: `dotnet test --filter FullyQualifiedName~WindowsKeyboardEdgeTests --logger "console;verbosity=detailed"`.
- **Pass:** the game reacted to F9 as usual; the app's window shows the switch to translating refused, every missing thing named with what to do about it, and the mode still Off (no engine exists yet, so translating always lacks one). Step 3 shows the same. In step 4 every test passes and the output has no line beginning "Not run".
- **Failure:** the window shows no refusal (the key did not reach the app while another program had focus); the game did not get F9 (the app took the key away from it); a test fails, or a line beginning "Not run" on a desktop (the key could not be injected there).
- **Settles:** G11 ("each acts whichever program has keyboard focus"), S3, the G8, G11 entry.
- **Waiting:** holding F8 in the game, released when the key comes up, and the held speech translated, wait for an engine.

## The app's window, a second start, and closing

- **Needs:** a signed-in desktop; the app built; for step 5, VB-CABLE and a program recording "CABLE Output".
- **Do:**
  1. Start `TranslationPortal.exe`.
  2. Click Translating.
  3. Minimize the window, then start `TranslationPortal.exe` again while the first is running.
  4. Resize the window: at its first size (1280 × 800) and at its smallest (800 × 560), read every part of it.
  5. Start recording "CABLE Output", then close the window.
  6. From a terminal on that desktop, at the repository root: `dotnet test --filter FullyQualifiedName~MainWindowTests`.
- **Pass:** step 1 shows the Session view: the outgoing direction Off, the engine as "Local engine" marked Local, and the virtual microphone's name or the words to install VB-CABLE. Step 2 shows the refusal with what is missing, and the mode stays Off. In step 3 the minimized window is restored and comes forward (at least to the top of the others), and Task Manager still shows one TranslationPortal. Step 4 shows nothing cut off or overlapping. In step 5 the recording is silent throughout, Off before closing and nothing after, and the process and its Microsoft Edge WebView2 processes end within seconds. Step 6 passes and is not reported skipped.
- **Failure:** any of these not so: a second copy running, the window not shown, a process left behind after closing, sound on "CABLE Output" after closing.
- **Settles:** G22, G1 ("the main window always shows which engine is selected"), G20, G21's naming of what is missing, G6 ("in off, the virtual microphone is silent").

## The page's process ended, and the transcript coming back

- **Needs:** a signed-in desktop; the app running.
- **Do:**
  1. In Task Manager's Processes tab, expand TranslationPortal, and end the WebView2 process that is the page (its renderer).
  2. End the WebView2 manager (browser) process the same way.
  3. After each, search `%LOCALAPPDATA%\TranslationPortal\WebView2\` for `.dmp` files.
- **Pass:** after step 1 the page comes back by itself showing the same state; after step 2 the window comes back and the app keeps running; step 3 finds no dump file left behind.
- **Failure:** the window left blank, the app ending, or a dump file left behind (it would hold what the page showed, against N3). The app deletes such dumps itself, so a pass shows none is kept, not that none was ever written.
- **Settles:** G18 ("if the main window fails, it shows the whole transcript again once it recovers"); for N3, that no failure dump is left.
- **Waiting:** the transcript itself coming back whole, and a translation that was waiting when the page ended voiced only after it is shown again, wait for an engine: with none, nothing fills a transcript. The same for Cancel stopping a translation being voiced (G12).

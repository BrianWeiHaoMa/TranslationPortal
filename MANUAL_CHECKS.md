# Manual checks

These are the checks the automated tests cannot make: they need a PC with real audio devices, a signed-in desktop, a call app, or a person listening and pressing keys. What runs without those is checked by `dotnet test` at the repository root. The product's own acceptance checks (`PRODUCT_SPECIFICATION.md`, *Done when*) are made by a tester who did not build the product, on the archive (*Before any check*).

Where each check of the specifications is held:

- Product check 1: *Push-to-talk ignores the Open mic limits*.
- Product check 2: *Incoming translation beside unchanged call-app and other-program sound (product check 2)*.
- Product check 3: *Fresh setup, Gemini translation in a call, and provider failure*, step 4.
- Product check 4: *The local engine offline, recorded from the virtual microphone (product check 4)*.
- Product check 5: *Fresh setup, Gemini translation in a call, and provider failure*, step 6.
- Product check 6: *The local engine on the graphics card within four seconds (product check 6)*.
- Product check 7: *Recent conversation controls during an outgoing call*.
- Product check 8: *Original volume and Cancel in the two capture styles*.
- Product check 9: *Separate profile for the incoming direction (product check 9)*.
- Product check 10: *Translating cue, failure sound, and the Session microphone level*, *Assigning hotkeys on a real keyboard*, and *The silenced mode sounds keep the warning (product check 10, last part)*.
- Product check 11: *A spoken test in headphones while outgoing is off*, *Monitoring the translated voice on real headphones*, *Choosing and sampling voices on real headphones*.
- Product check 12: *Exporting and importing everything saved (product check 12)*.
- Product check 13: *The theme follows Windows until chosen (product check 13)*.
- T1: *Graphics memory and delay beside a running game (T1)*.
- T2: *When the local models load and leave graphics memory (T2)*.
- T3, first half: *T3, first half: the call app's capture carries the call's sound*.
- T3, second half: *T3, second half: opening the devices lowers no other program's sound*.
- The real local engine's check: *The real local engine's separate check on a PC with the models*.
- The local engine's Spanish voices: *The local engine's Spanish voices to a native listener*.
- The archive on a PC that never had TranslationPortal: *The archive's first start on a fresh Windows 11 PC*.

Every entry has the same parts, and an entry added later keeps them:

- **Needs:** what must be installed, connected, and set before starting.
- **Do:** the exact commands and actions.
- **Pass:** what a pass shows.
- **Failure:** what a failure shows, and what follows from it.
- **Settles:** the specification lines the result decides (labels from `PRODUCT_SPECIFICATION.md` and `TECHNICAL_SPECIFICATION.md`).

## Before any check

The product reaches a tester as one archive, `TranslationPortal.zip`. Whoever builds it, on a PC with the .NET 10 SDK, the pinned Visual C++ runtime and NVIDIA's CUDA 12 runtime archives (the repository's instructions name them), runs from the repository root:

```
dotnet publish src/TranslationPortal -c Release --self-contained true
```

which writes `src\TranslationPortal\bin\Release\TranslationPortal.zip`. The archive is for the product owner's own testing and is not yet given to anyone else: the Visual C++ runtime's and NVIDIA's terms ask that its recipients agree to terms that only TranslationPortal's own licence, not yet decided, can supply. Copy that file to the test PC, right-click it, choose **Extract All…**, and extract it to a folder you can write to; `README.txt` in that folder says how to start, set up and remove the app. Wherever an entry says to start `TranslationPortal.exe`, start it from that folder: the product checks and every other entry that runs only the app use the extracted archive, and need no .NET SDK.

The entries that run the probe (both halves of T3 and the audio edge) or `dotnet test` (*A hotkey acting while a full-screen game has focus*, *The app's window, a second start, and closing*, *Gemini key storage under the signed-in Windows account*, *The real local engine's separate check on a PC with the models*) need this repository and a build, once, with the .NET 10 SDK, from the repository root:

```
dotnet build
```

- The built app is `src\TranslationPortal\bin\Debug\net10.0-windows\win-x64\TranslationPortal.exe`.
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

- **Needs:** the reference PC with the microphone, the headphones, and VB-CABLE installed (https://vb-audio.com/Cable/). In the Sound control panel (Win+R, `mmsys.cpl`), select "Reduce the volume of other sounds by 80%" on the Communications tab. On the Recording tab, right-click the microphone and set it as the Default Communication Device. Close Discord and every other call app, since a call app can lower other programs by itself. Play a continuous tone or steady noise in a web browser on the headphones. In the commands below, replace `msedge` with the browser's executable name if needed (`chrome`, `firefox`, …).
- **Do:**
  1. Open Windows' volume mixer beside the terminal and note the browser's slider position. Run `.\TranslationPortal.Probe.exe calibrate msedge --seconds 40`. At the first prompt (about ten seconds in), move the slider to half its starting value within five seconds and hold it there. At the second prompt (about twenty seconds in), restore the starting value. If you need more time to move the slider, repeat with `--seconds 60`. Write down the probe's measured drop in dB and whether it reports that the level returned. Continue once the probe measures a clear drop and reports a return.
  2. `.\TranslationPortal.Probe.exe ducking "<your microphone>" "<your headphones>" msedge --seconds 10`, listening throughout. It stops at once if the microphone is not Windows' default communications device. Otherwise it prints the browser's level for 10 seconds before, 10 seconds while the microphone, the headphones, and the virtual microphone are open and running, opened as the app opens them, and 10 seconds after they are closed.
  3. Record each verdict. Repeat step 2 until three complete runs end in "Not lowered" or "LOWERED". For any run ending in "No verdict", address the reason the probe prints and run again.
- **Pass:** calibration measures a drop and reports that the level returned. All three verdicts are "Not lowered", and you hear no dip while the devices are open. The probe compares the whole open phase and its quietest second with the steady sound measured before opening and after recovery, using a threshold of more than 3 dB.
- **Failure:** "LOWERED" gives the measured drop while the devices were open. A dip you hear while they were open also counts as lowering. Either result returns the arrangement for G14 to the product's owner, as T3 says. If calibration gives "No calibration reading", shows no clear drop, or reports that the level did not return, repeat calibration with a steady sound and check the mixer setting. If it still fails, report the measurement as inconclusive. For "Windows refused: …", record the command, message, and number of completed trials. If the refusal persists, report that the lowering check is blocked. A refusal to open or start the microphone, headphones, or VB-CABLE also indicates an app audio failure on this PC.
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
  5. Start the app and open Audio. In Sound settings, disable both VB-CABLE devices, then enable them again.
  6. In Audio choose the USB microphone. On Session select Pass-through. Unplug the microphone, then plug it back in while the app stays open.
- **Pass:** step 1 says "VB-CABLE: both sides recognised" with the recording device's name; step 2 still recognises it, under its new name; step 3 marks no other cable as VB-CABLE; step 4 prints "The stream failed: Windows says the endpoint went." when unplugged and ends cleanly. In step 5 the window names the virtual microphone as call apps list it, then says "No VB-CABLE was found, so there is no virtual microphone." with `https://vb-audio.com/Cable/`, then names it again once enabled. In step 6 the app goes Off, names the missing microphone and how to reconnect or replace it, then shows that it is back. Select Pass-through again to resume.
- **Failure:** VB-CABLE not recognised, or recognised only under its original name, or another cable taken for it (the app would play to the wrong device or say none is installed); the unplug not reported; the window not following the devices.
- **Settles:** P1, G20, S7, G21's "the virtual microphone" for outgoing.

## A hotkey acting while a full-screen game has focus

- **Needs:** a signed-in desktop; the app built; no selected profile; a game, or any full-screen program, that shows when it receives F9 (a key binding set to F9, or a chat box). The app's default hotkeys are F9 (pass-through) and F8 (push-to-talk).
- **Do:**
  1. Start the app, then the game full screen, and press F9 in the game.
  2. Alt+Tab to the app's window.
  3. With the app's window focused, press F9 again.
  4. From a terminal on that desktop, at the repository root: `dotnet test --filter FullyQualifiedName~WindowsKeyboardEdgeTests --logger "console;verbosity=detailed"`.
- **Pass:** the game reacted to F9 as usual; the app's window shows the switch to translating refused, every missing thing named with what to do about it, and the mode still Off. Step 3 shows the same. In step 4 every test passes and the output has no line beginning "Not run". The Gemini call check below exercises a successful switch and F8 while the game has focus.
- **Failure:** the window shows no refusal (the key did not reach the app while another program had focus); the game did not get F9 (the app took the key away from it); a test fails, or a line beginning "Not run" on a desktop (the key could not be injected there).
- **Settles:** G11 ("each acts whichever program has keyboard focus"), S3, the G8, G11 entry.

## A mouse side button as push-to-talk while a full-screen game has focus

- **Needs:** the reference PC with the headphones and microphone chosen in Audio, a profile selected, a ready engine, a mouse with two side buttons, and a game, or any full-screen program, that runs as your own user and does something visible when a side button is pressed (a browser full screen goes back a page).
- **Do:**
  1. Open **Settings → Hotkeys & sounds**, select **Change** beside Push-to-talk, and press the mouse's rear side button over TranslationPortal's window.
  2. Start the game full screen. Press F9 in it to enter translating.
  3. Hold the side button, say a short sentence, and release it. Then press the side button once without speaking.
  4. Close and restart TranslationPortal, enter translating again with F9 in the game, and repeat step 3's held sentence.
- **Pass:** in step 1 the row shows "Mouse 4" (or "Mouse 5" for the other button) with the line that the button still does its usual job in other programs, and TranslationPortal's window neither went back nor scrolled. In step 3 the Session view, looked at afterwards, shows the sentence's entry, captured from the press to the release, and the game reacted to the side button as it does without TranslationPortal. Step 4 gives the same with the hotkey still shown as the side button.
- **Failure:** the row takes the left click on **Stop**, or no button at all; the window navigated away while assigning; holding the side button in the game captures nothing, or capture does not end at its release; the game no longer gets the side button; after the restart push-to-talk is back on a key. Write down the step, the button pressed and what the view said.
- **Settles:** G11 ("or a mouse's middle or side buttons … each acts whichever program has keyboard focus"), G8, G23, the G8, G11 entry ("reads the keyboard and the mouse's buttons through Raw Input"), S3's mouse clause.

## The app's window, a second start, and closing

- **Needs:** a signed-in desktop with fresh TranslationPortal settings, the app built, and, for steps 5 and 7, VB-CABLE and a program recording "CABLE Output"; for step 7, a microphone.
- **Do:**
  1. Start `TranslationPortal.exe`. Check the virtual microphone tile at the foot of the navigation rail, then choose it to open Audio.
  2. Return to Session and click Translating.
  3. Minimize the window, then start `TranslationPortal.exe` again while the first is running.
  4. Resize the window: at its first size (1280 × 800, or clamped to the monitor's working area) and at its smallest (800 × 580), read every part of it.
  5. Start recording "CABLE Output", then close the window.
  6. With no other test run going, note the folders in `%TEMP%\TranslationPortal.Tests`, if it exists. Then, from a terminal on that desktop, at the repository root: `dotnet test --filter "FullyQualifiedName~MainWindowTests|FullyQualifiedName~MainWindowHiddenStartTests|FullyQualifiedName~ExecutableTests.Started_hidden_by_windows_it_shows_no_window"`.
  7. Start `TranslationPortal.exe`, choose your microphone in Audio, and in Settings → General, On this PC, turn on **Start with Windows** and set **When TranslationPortal starts** to **Pass-through**. Quit from the notification-area icon's menu, sign out of Windows and sign in again, and watch the screen and the taskbar. Speak while recording "CABLE Output", then start `TranslationPortal.exe` once more.
  8. Right-click the notification-area icon and turn **Start with Windows** off there, set **When TranslationPortal starts** back to **Off**, and quit.
- **Pass:** step 1 shows the Session view: the outgoing direction Off, the engine as "Local engine" marked Local, and the virtual microphone status. The tile opens Audio, which shows the exact name or the VB-CABLE installation link. Step 2 shows the refusal with what is missing, and the mode stays Off. In step 3 the minimized window is restored and comes forward (at least to the top of the others), and Task Manager still shows one TranslationPortal. Step 4 shows nothing cut off or overlapping. In step 5 the recording is silent throughout, Off before closing and nothing after, and the process and its Microsoft Edge WebView2 processes end within seconds. Step 6 passes with none of its checks reported skipped, and afterwards `%TEMP%\TranslationPortal.Tests` holds no folder it did not hold before the run, and no Microsoft Edge WebView2 process whose command line names a folder there is left running. In step 7, after signing in, no window and no taskbar button appear, the notification-area icon shows Pass-through with no sound played, the recording carries your voice, and the last start brings the window forward with Session showing Pass-through. In step 8 the card shows Start with Windows off.
- **Failure:** any of these not so: a second copy running, the window not shown, a process left behind after closing or after step 6, a folder left by step 6, sound on "CABLE Output" after closing, a window or taskbar button flashing at sign-in, TranslationPortal not running after sign-in, or a sound at that start.
- **Settles:** G22, G1 ("the main window always shows which engine is selected"), G20, G21's naming of what is missing, G6 ("in off, the virtual microphone is silent"; "or in pass-through when the user has chosen that start for this PC"), S15, and the Technical Specification's *State: Startup on this PC*.

## Minimum window size and scaling across two monitors

- **Needs:** a signed-in Windows 11 desktop with two monitors set to different Windows display scales (for example, 100 % on one monitor and 150 % on the other) and the app built.
- **Do:**
  1. With the app closed, move `%LOCALAPPDATA%\TranslationPortal\window.json` to a backup folder if present. Start `TranslationPortal.exe` with the pointer on the 100 % monitor. Check that the whole window fits inside the monitor's working area without sitting behind the taskbar.
  2. Drag the window's edges inward until Windows stops shrinking it, and note the layout of the rail, status header, and Session view at that smallest size (800 × 580 CSS pixels).
  3. Drag the window from the 100 % monitor onto the 150 % monitor, then back to the 100 % monitor, repeating twice.
  4. On the 150 % monitor, drag the window's edges inward again until Windows stops shrinking it, and compare its layout with step 2.
  5. Close the app, remove the new `window.json`, move the pointer to the 150 % monitor (or a smaller high-scale monitor where 1280 × 800 CSS would exceed the screen), and start `TranslationPortal.exe` there. After the check, close the app and put back your backup if you made one.
- **Pass:** at every scale the window opens wholly inside the monitor's working area and never overflows behind the taskbar. At its smallest size on the 150 % monitor, the page holds the same 800 × 580 CSS layout as on the 100 % monitor (unless clamped by a smaller working area, in which case it stays inside the working area with no horizontal overflow). Dragging between the 100 % and 150 % monitors preserves the window's CSS size and returns to the same size on the 100 % monitor without shrinking or growing across repeated drags.
- **Failure:** the window shrinks to a cramped sub-800 CSS layout on the 150 % monitor when that monitor's working area can hold 800 × 580 CSS, fails to resize when dragged between monitors, drifts in size after repeated drags, or opens larger than the monitor's working area.
- **Settles:** F2, F3, and per-monitor DPI scaling and working-area clamping of the 800 × 580 CSS minimum and 1280 × 800 CSS startup window size.

## Restoring window placement after closing or disconnecting a monitor

- **Needs:** a signed-in Windows 11 desktop with two monitors at different display scales. The second monitor must have room for a normal window larger than the minimum.
- **Do:**
  1. On the second monitor, resize and position a normal window wholly inside the working area. Note its edges. Close it, move the pointer to the first monitor, and reopen the app.
  2. Maximize the window, minimize it, then start the app a second time. Close the raised window, reopen the app, and choose **Restore Down**.
  3. Press Win+Left to snap the window to the left half of its monitor, note its edges, close it and reopen the app. Then drag its top edge to the top of the screen so it stretches to full height, close it and reopen the app.
  4. From a terminal on that desktop, at the repository root: `dotnet test --filter FullyQualifiedName~WindowPlacementTests`.
  5. Close the app on the second monitor. Disconnect that monitor and reopen the app with the pointer on the first.
- **Pass:** step 1 returns to the recorded edges on the second monitor. Step 2 raises the maximized window, reopens it maximized on that monitor, and restores its original edges. Step 3 reopens on the left half with the noted edges, then at full height where it was closed. Step 4 passes and reports no test skipped. Step 5 opens a normal window centered in the remaining working area.
- **Failure:** the window loses its size or maximized state, a snapped or full-height window reopens centered at the default size, opens on the pointer's monitor despite a usable saved position elsewhere, or remains partly off-screen after disconnecting the monitor.
- **Settles:** per-PC window placement and bringing the existing window forward under G22.

## Themed title bar, flash-free paint, and window icon

- **Needs:** a signed-in Windows 11 desktop (ideally with monitors at 100 % and 150 % Windows display scales) and the app built.
- **Do:**
  1. Set Windows' **Settings > Personalization > Colors > Choose your mode** to **Dark** and start `TranslationPortal.exe` with the theme set to **Match Windows** (or **Dark** in **Settings → General**). Watch the window as it opens.
  2. Resize the window by dragging its edges outward and inward quickly.
  3. Switch the theme in **Settings → General** from **Dark** to **Light**, then to **Match Windows**, and while on **Match Windows** flip Windows' app colour mode between **Dark** and **Light**.
  4. Restart `TranslationPortal.exe` in **Light** mode and watch the window open and resize.
  5. In both **Dark** and **Light** modes, end the WebView2 renderer process and then the WebView2 manager (browser) process in Task Manager (as in *The page's process ended, and the transcript coming back*) and watch the window repaint while recovering.
  6. Inspect the window title bar, taskbar button, Alt+Tab preview, and File Explorer entry for `TranslationPortal.exe` on both 100 % and 150 % monitors (if available), and check the top of the left navigation rail.
- **Pass:** in Dark mode the native title bar is dark from the first frame, and opening, resizing, and WebView2 recovery paint with the dark `#0c0f13` background without flashing white. In Light mode the native title bar is light from the first frame, and opening, resizing, and recovery paint with the light `#f3f5f8` background without flashing dark. Live switches in **Settings → General** and Windows colour-mode flips under **Match Windows** update the title bar and window background at once without a restart. The teal-to-violet ring icon appears crisply in the title bar, taskbar, Alt+Tab switcher, and File Explorer across scales (never the generic Windows application icon), and the left navigation rail starts directly with **Session** without a duplicate brand header.
- **Failure:** a light title bar in Dark mode (or dark title bar in Light mode), a white flash during dark startup/resize/recovery (or dark flash in Light mode), a title bar that stops following live theme or Windows colour-mode switches, a missing or blurry/generic icon in the title bar, taskbar, or File Explorer, or a duplicate brand header still visible in the left rail.
- **Settles:** F1, F2, F3, G32, S8, and native title-bar theming, flash-free startup/resize/recovery paint, and multi-scale window and executable icon appearance.

## The page's process ended, and the transcript coming back

- **Needs:** a signed-in desktop and the devices, key and selected profile from steps 1–3 of the Gemini call check below. Restore the key if you have run the removal step.
- **Do:**
  1. With Gemini ready, select Translating, voice two short utterances and note their order and playback status in Session. In Task Manager's Processes tab, expand TranslationPortal, and end the WebView2 process that is the page (its renderer).
  2. End the WebView2 manager (browser) process the same way.
  3. After each, search `%LOCALAPPDATA%\TranslationPortal\WebView2\` for `.dmp` files.
  4. End the renderer during another utterance while Session shows Recognizing or Translating, before the translated words appear. Check when the voice starts relative to the transcript coming back. If the translated words had already appeared, repeat with another utterance. In a separate trial, say a long sentence and use Cancel while its translation is audible.
- **Pass:** after step 1 the page comes back by itself showing the same state and both transcript entries in order; after step 2 the window comes back with the transcript and the app keeps running; step 3 finds no dump file left behind. In step 4 the previously unseen words appear before their voice starts. If a configured lag limit expires during recovery, expect Not voiced and silence for that utterance. Use the default lag limit of none for the playback trial. Previously displayed words may be voiced during recovery. Cancel stops the long translation after already buffered sound and marks it Cut short.
- **Failure:** the window left blank, the app ending, a translation played before its words first appeared, or a dump file left behind (it would hold what the page showed, against N3). The app deletes such dumps itself, so a pass shows none is kept, not that none was ever written.
- **Settles:** G18 ("if the main window fails, it shows the whole transcript again once it recovers"), G12 for Cancel, and whether any failure dump is left (N3).

## Device choices, microphone level, and headphone test sound

- **Needs:** a signed-in desktop, two microphones, removable headphones, VB-CABLE, and a recorder set to CABLE Output.
- **Do:**
  1. Open Audio. At 1280 × 800 and at the smallest window, check that the shared status and device controls are readable. Choose your microphone and headphones. Verify that neither end of VB-CABLE is offered.
  2. With outgoing Off, speak softly, speak louder, then stop. Select the second microphone. Speak into each in turn, then unplug the chosen microphone. Reconnect it and verify the choice returns.
  3. Record CABLE Output with outgoing Off. In Audio, choose **Play test sound**. Play it again and unplug the headphones while it sounds. Reconnect them and choose **Play test sound** once more.
  4. While Audio is open, rename the chosen headphone endpoint in Windows, then unplug and reconnect it. Kill TranslationPortal from Task Manager and restart it. Verify both choices in Audio, then select Pass-through in Session and speak while recording CABLE Output.
- **Pass:** the meter follows the chosen microphone and disappears when its stream is gone. The test sound plays in the chosen headphones, with only silence in the cable recording. The interrupted sound does not resume on reconnection. Choices stay visible while missing and become available again on return. After restart both devices are chosen, and pass-through carries the chosen microphone.
- **Failure:** a missing or stale level or choice, a cut-off control, a test sound heard on CABLE Output or replayed after reconnection, or the wrong microphone carried in pass-through.
- **Settles:** G6, G21, G23, G33, R2.

## Pass-through, off, and warning sounds during a call

- **Needs:** a signed-in desktop, a removable microphone, headphones, VB-CABLE, and a call app set to use CABLE Output. Have someone at the far end listen, or record CABLE Output in another program.
- **Do:** With the devices chosen and outgoing Off, select Pass-through, then Off. Select Pass-through again and unplug the microphone. Reconnect it. While still Off, request Translating without a ready engine.
- **Pass:** Pass-through and Off each have a distinct cue. Unplugging the microphone in Pass-through returns the app to Off with the warning instead of the Off cue. The refused switch plays the warning and leaves the mode Off. The far end hears none of these cues.
- **Failure:** a cue is missing, confused with a different cue, or heard on the cable. A refusal or unplug leaves the outgoing mode active.
- **Settles:** G6, G21, G30.

## Translating cue, failure sound, and the Session microphone level

- **Needs:** a signed-in desktop, Gemini selected with a working key, Japanese-to-English profile in push-to-talk, chosen microphone and headphones, VB-CABLE, and a call app using CABLE Output. Have someone at the far end listen, or record CABLE Output.
- **Do:** Start in Off (both outgoing and incoming) with every switch on the Sounds card in **Settings → Hotkeys & sounds** on, Cue volume at 50%, and a running call app chosen in Audio under Your call app. Focus a full-screen game, press F9 and listen for the cue. Wait for each cue before pressing F9 twice more to hear Pass-through and return to Translating. Turn Incoming on and off from the header (or with the Incoming hotkey assigned in *Assigning hotkeys on a real keyboard*) and listen for both incoming cues. Return to Session and confirm Translating. Hold F8, speak softly, open Profiles while still holding F8, then speak louder and release. Select Off in the window and listen. Enter Translating again, then interrupt the network before another held utterance. After the failure, reconnect, remove the key in Engines, and confirm Off before trying another switch to Translating. Then enter the key again, turn off **Mode & cancel cues** in **Settings → Hotkeys & sounds**, repeat the outgoing and incoming switches and the network failure, and turn **Mode & cancel cues** back on.
- **Pass:** F9 brings the cue for each outgoing mode entered, the Off button brings a third cue, and turning Incoming on and off bring a fourth and fifth distinct cue. The meter follows your voice in Session and Profiles and disappears at release. The failed utterance and refused switch have separate headphone sounds. The failure is shown with its cause. None of the cues reaches CABLE Output. In the silenced repeat all five mode cues are quiet and the failure sound still plays.
- **Failure:** an audible cue is missing, indistinguishable, or routed to the cable, the meter is stale or absent during capture, or the failed utterance plays or has no cause.
- **Settles:** product Done when 10, G11, G19, G21, G30, G33.

## Monitoring the translated voice on real headphones

- **Needs:** a signed-in desktop, removable headphones, microphone, VB-CABLE, ready engine and profile, and a recorder set to CABLE Output.
- **Do:** In Settings → Outgoing, choose Push-to-talk, set **Your mic in the call** to 0%, **Translated voice** to 80%, and **Hear the translation** to 50%. In Translating, record CABLE Output and hold F8 long enough to produce a long translation. Repeat at 30% translated voice with the same monitor volume. Set **Hear the translation** to 0% and repeat, then restore it to 50%. Cancel a translation during playback. During another, unplug and quickly reconnect the headphones.
- **Pass:** the headphones carry the same words in step with the cable, at the monitor volume even as the cable voice volume changes. At 0% monitor the cable still plays the translation. Cancel stops both after their buffers drain. The cable keeps playing through a headphone unplug. A quick reconnect resumes at the current position without replaying the start.
- **Failure:** the outputs disagree in content, noticeably separate in time, stop independently on cancel, or restart the monitored translation from the beginning. Changes to outgoing voice volume change the headphone copy.
- **Settles:** product Done when 11, G12, G28.

## A spoken test in headphones while outgoing is off

- **Needs:** a signed-in desktop, chosen microphone and headphones, Gemini ready and selected with its default English voice, a Japanese-to-English profile selected, **Settings → Outgoing** set to Push-to-talk with F8 assigned and a cancel hotkey assigned, mode sounds on, and a call app using CABLE Output. Have someone at the far end listen, or record CABLE Output. Start a new run with an empty Session transcript.
- **Do:**
  1. With outgoing Off and the Session transcript empty, choose **Test in headphones** beside **Start call**. Hold F8, speak a Japanese sentence and release. Do it twice more without touching the switch. Then open Profiles and hold F8 for a fourth sentence.
  2. Back in Session, hold F8, speak, and press the cancel hotkey while still holding F8; keep speaking, then release. Hold F8 for another sentence and, while its English is playing, switch to Pass-through.
  3. Switch to Off and turn the **Test in headphones** switch in the transcript's head on. Before holding F8, end the WebView2 renderer as in the page recovery check. When Session returns, inspect the transcript and hold F8 for another sentence. Then turn the switch off and hold F8 once more.
  4. Disable both VB-CABLE devices in Windows. With outgoing Off and the headphones still connected, turn the switch on and complete another test sentence. Unplug the headphones while waiting to hold F8. Check the message and the switch.
  5. Reconnect the headphones and enable VB-CABLE. In Settings → Outgoing choose Open mic and set **Open mic pause length** to 0.8 seconds and **Open mic maximum utterance length** to 8 seconds. With outgoing Off, turn the switch on again. Wait for the prompt to speak. Say two short Japanese sentences without touching F8, with more than a second between them. Keep the far-end listener or cable recording running.
- **Pass:** the Session meter follows each test hold. Each English sentence plays once, in Gemini's default English voice, only in the headphones, and the switch stays on throughout steps 1 and 2, including in Profiles' docked transcript. The transcript shows both texts, delay and Voiced alongside Test for each. The cancel drops the held sentence (leaving no entry, as no words were recognized yet), plays the soft cancel sound, adds nothing for the speech after it, and the next hold is tested again. Switching to Pass-through stops the audible test, marks it Cut short and turns the switch off. After renderer recovery the earlier entries still have their Test marks and playback results, the switch is still on, and the next hold is tested; with the switch off, a hold plays the Off sound and adds no entry. The test still works with VB-CABLE disabled. Unplugging the headphones turns the switch off and disables it, and the window names what to connect or choose. In step 5 each sentence gets its own Test entry and plays only in the headphones. The cable remains silent during each headphone test.
- **Failure:** any test speech reaches CABLE Output, the switch turns itself off after an utterance, a cancel, or a page recovery, the test or its clip survives turning it off or a mode change, the speech after a cancel is tested before F8 is released and held again, or the transcript omits the test mark or playback result. A test fails solely because VB-CABLE is disabled, starts with the headphones missing, or the window omits the headphone remedy.
- **Settles:** product Done when 11, G6, G12, G18, G21, G29, G30, G33.

## Choosing and sampling voices on real headphones

- **Needs:** a signed-in desktop, a chosen microphone and real headphones, VB-CABLE, ready local models, and a working Gemini key. Select a Japanese-to-English profile with Push-to-talk. Join a call with a listener at the far end, select the virtual microphone as the call app's input, and set a separate recorder to CABLE Output.
- **Do:**
  1. Select the local engine and open **Settings → Voices**. Click **Sample** for two English voices and choose **Use** for the one you can distinguish from the other. Check that it is marked **In use**.
  2. In Settings → Outgoing, set **Your mic in the call** and **Hear the translation** to 50% and **Translated voice** above 0%. In each outgoing mode (Off, Pass-through, and Translating), start a CABLE Output recording, return to **Settings → Voices**, and click **Sample** for the chosen English voice. Stay quiet during playback. Stop and listen to each recording and ask the far-end listener what they heard.
  3. Start a CABLE Output recording. With outgoing Off, choose **Test in headphones** on Session if the transcript is empty, or turn on the **Test in headphones** switch at the top of an existing transcript. Hold the push-to-talk key and say a Japanese sentence. Then switch to Translating and repeat the same sentence in the call. Compare the English voice in the headphone test, the monitored translation, and the recorded translation with the voice you sampled. Ask the listener to confirm that the far end heard the same voice as the recording and heard nothing during the headphone test.
  4. Select Gemini and repeat steps 1 through 3 with Gemini's English voices.
- **Pass:** for each engine, the sample is audible in the headphones in all three outgoing modes. The far end and the virtual microphone recordings contain no sample speech. The local sample speaks its sentence as words. The headphone test and the far end hear the English voice marked **In use** in Settings → Voices, as in product Done when 11. The headphone test itself reaches only the headphones.
- **Failure:** a sample is inaudible in the headphones, reaches the far end or the virtual microphone recording, or the local sample spells out its words letter by letter. A different English voice in either spoken translation or test speech reaching the call also fails the check. Record the engine, selected voice, outgoing mode, and which output carried the unexpected sound.
- **Settles:** G7, G29, and product Done when 11.

## Fresh setup, Gemini translation in a call, and provider failure

- **Needs:** a signed-in Windows 11 account with fresh TranslationPortal settings and no stored key, the app extracted from the archive, a microphone, headphones, VB-CABLE, and a call app such as Discord with a listener. Have an authorized Google AI Studio API key for the live checks and a candidate known to be invalid for the rejection check. Use invented sentences and contexts, and speakers or listeners who can judge English, Japanese and Mandarin Chinese, and for the last part of step 5 Korean and Brazilian Portuguese. Live requests use the owner's provider account.
- **Do:**
  1. On **Session**, inspect **Set up your session** and the engine chip. Check the **Test in headphones** button and the line under it. Check what each readiness row offers: **Engine** offers **Download models** and **Use Gemini** (opening **Engines**), **Microphone & headphones** offers **Audio** (and **Use Windows defaults** when Windows has usable defaults), **Profile** opens **Profiles**, and **Virtual microphone** offers **Call app steps** (opening **Audio**). Open each view and return to Session between rows. In **Audio**, choose the microphone and headphones, watch the level as you speak and choose **Play test sound**. In the call app choose the virtual microphone named by TranslationPortal and set the call app to transmit on voice activity. With outgoing Off, speak and have your listener check for silence.
  2. Leave the Local engine selected without downloading its models. In **Engines** choose **Gemini** under **Cloud providers** in the list, enter the valid key in its detail beside the list, and choose **Check and save key**. Check the verdict, masked ending and selected engine in the header before restarting. Submit the invalid candidate online after restart and check the rejection. Disconnect the PC, submit the valid key again, and restart while offline. Check the stored mark, then reconnect.
  3. In **Profiles** choose **New profile** and enter a **Profile name**. Set Japanese as your language, English as the call language, and the context `My friend ミカ is always called Captain M in English.` Choose **Save profile** and check which profile the header names. Give a second Japanese-to-English profile a different name and empty context and check that the first stays selected. Return to Session and check the empty transcript.
  4. With a full-screen game focused, press F9 once. Hold F8 through a Japanese sentence naming ミカ with a pause in the middle, release, then speak again without holding F8. Check the listener's report against the transcript. Select the second profile and repeat. Select the first again, kill the app from Task Manager and restart. Verify both profiles, their languages and contexts, and the first selection. Press F9 and repeat the first hold.
  5. Restart TranslationPortal to start with outgoing Off and an empty transcript, then run the spoken headphone test above. Re-enable both VB-CABLE devices and reconnect the headphones. Once TranslationPortal shows them again, restore **Push-to-talk** in **Settings → Outgoing**. Create and select an English-to-Mandarin profile, enter Translating, and translate an English sentence. Check the Mandarin text and voice. Repeat with a Mandarin-to-Japanese profile to check Mandarin recognition and Japanese text and voice. Then, for each of Korean and Brazilian Portuguese, use a profile from that language to English and one from English to that language, and translate one sentence with each. For each pair, speak in the profile's user language and listen for a stock voice in the call language.
  6. With outgoing Translating and Gemini ready, start a local recording of the virtual microphone to check the disconnected case. Disconnect this PC from the network, then hold F8, speak an invented sentence, and release. Wait for the failure, reconnect, and say a fresh sentence in a new hold.
  7. With outgoing still Translating, open Engines, choose Gemini in the list, and remove the key with **Remove** in its detail, confirming its question. Check the engine chip and try to switch to Translating again. Restart and check that Gemini stays selected with no key, the devices and profiles stay selected, and the mode starts Off.
- **Pass:** in step 1 every readiness row shows its state and opens the stated view. The virtual microphone is installed, the microphone and headphones still need choosing, the engine is not ready, and a profile is needed. **Test in headphones** is shown disabled with `Test needs:` listing the missing pieces. The header chip shows **Local engine**, **Local**, and **Not downloaded** together on one line, with **Local engine** whole. The window names the call input and the device checks work. Saving the key automatically selects Gemini while the selected Local engine is unready. The header shows Gemini and Cloud before and after restart, and the chip's cause mark clears. The online key is Checked, survives restart with a masked ending, and stays stored after the invalid candidate is rejected. The offline entry is Unchecked and retains that mark after restart. The first profile is selected automatically when saved and stays selected when the second is created. Once all four rows are ready, the list gives way to **Nothing said yet this run**, **Start translating**, and **Test in headphones**. F9 switches to Translating with its headphone cue. The call hears a single English clip after F8 release, hears neither the original speech nor the unheld speech, and hears the same translated words the transcript shows. The first profile produces “Captain M”, the second does without it, and the first profile works again after restart. The spoken test appears as Test and plays only in the headphones. The other pairs recognize their chosen languages and voice the translated text in the call language, in a stock voice. The Korean and Brazilian Portuguese sentences are recognized in their own language, and the translations into them are written and voiced in Korean and in Brazilian, not European, Portuguese, as the listener judges. The disconnected utterance appears as Failed with the cause, plays the failure cue in the headphones and stays silent on the cable. After reconnect, the next hold voices once and the failed one never voices. Key removal sends outgoing to Off with the warning and the next switch is refused with the key remedy. The chip shows **Gemini**, **Cloud**, and **No key** together on one line. The key stays absent on restart.
- **Failure:** a readiness row omits its state, opens the wrong view, or the list remains when setup is complete. The engine chip omits the selected engine, its kind, or its unready state. Saving a key or the first profile requires a separate selection in steps 2 or 3, or saving the second profile replaces the first selection. Report the step and the observed verdict, mode, transcript status or routing behavior. Keep the key, masked ending and any private speech out of the report. If the provider refuses the valid candidate, resolve its access or quota before continuing with speech checks.
- **Settles:** G1, G3, G4, G6–G8, G11, G16–G19, G21, G23, G29, G30, G33, P4 and the profile/context and cloud-failure checks in product Done when 3 and 5.

## Incoming translation beside unchanged call-app and other-program sound (product check 2)

- **Needs:** a signed-in Windows 11 desktop with headphones, a microphone, VB-CABLE, a ready engine, a Japanese-to-English profile selected, a running call app (such as Discord) in a voice call with a friend speaking English whose sound Windows captures (as settled by T3), and a second program (such as a web browser or music player, not started by the call app) playing a song with clear English vocals on the same headphones.
- **Do:**
  1. In **Audio**, choose the running call app under **Your call app**. Open **Settings → Incoming**, set **Translated voice** to 80%, **Pause length** to 0.8 seconds, **Maximum utterance length** to 8 seconds, **Lag limit** to **None**, and leave **Listening** off. Confirm there is no slider or control for the call app's own volume.
  2. Kill `TranslationPortal.exe` from Task Manager, restart it, and open **Audio** and **Settings → Incoming** to confirm your chosen call app and incoming settings survived.
  3. Start the song in the second program. In TranslationPortal's header, turn **Incoming** **On**.
  4. Have the friend speak several English sentences in the call while the song plays continuously. Listen to both the friend's voice, the Japanese translation, and the song, and watch the transcript.
  5. In **Settings → Incoming**, set **Lag limit** to **2 seconds** (its shortest choice). Have the friend talk steadily without a break for about a minute while you watch the transcript and listen.
  6. Turn **Incoming** **Off** in the header while the friend keeps speaking and the song keeps playing. Set **Lag limit** back to **None** afterwards.
- **Pass:** after the Task Manager kill and restart, the chosen call app and every incoming setting remain as saved, and both directions start **Off**. With Incoming **On**, you hear the friend's own voice just as in a call without TranslationPortal followed by their words in Japanese in your headphones, and the song plays completely unchanged throughout (apart from any Bluetooth mono call mode Windows applies when opening a Bluetooth headset's microphone) with none of the song's lyrics appearing in the transcript. Under the 2-second lag limit, expect skipped utterances to be marked **Not voiced** with no delay and never heard, while voiced ones play whole in order; the exact pre-handoff expiry judgement is checked in the automated Audio and Incoming tests, and post-handoff endpoint drift after that judgement is excluded by G15. With Incoming **Off** (and Listening off), the friend is heard just as without TranslationPortal and no new incoming transcript entries appear.
- **Failure:** any saved incoming choice is lost across the kill, the call app's own sound or the song is altered or ducked, song lyrics appear in the transcript, a late utterance judged past the limit is voiced, a skipped utterance is heard, or incoming translations continue after turning Incoming off.
- **Settles:** product Done when 2, G13, G14, G15 (as amended), G18, G23, P2, R2.

## Separate profile for the incoming direction (product check 9)

- **Needs:** a signed-in desktop with headphones, a microphone, VB-CABLE, a ready engine, a running call app in a call with an English-speaking friend, and the call app chosen in **Audio** under **Your call app** and set to record `CABLE Output`.
- **Do:**
  1. In **Profiles**, select a Japanese-to-English profile (user's language Japanese, call's language English) with context `Refer to the team lead as Alpha.`
  2. Create a second profile with user's language Mandarin Chinese, call's language English, and context `Always translate "squad" as 小队.` In **Active profiles**, turn on **Separate profile for Incoming**, then pick the second profile for **Incoming · you hear with** (or open its row's **More actions** menu and choose **Use for Incoming**) so it governs the incoming direction.
  3. Turn **Outgoing** to **Translating** and **Incoming** to **On**. Speak a Japanese sentence naming the team lead to the call (holding your push-to-talk hotkey, or speaking in Open mic), and have the friend say an English sentence containing "squad".
  4. In **Profiles**, turn off **Separate profile for Incoming** so the separate incoming profile is cleared. Have the friend say another English sentence.
- **Pass:** in step 3 the header shows **Profiles**, the Profile chip shows the start of each profile's name beside its direction's arrow, and hovering over the chip reveals both full names with the direction each governs (the profile cards show their language pairs), your Japanese is voiced to the far end in English under the first profile's context ("Alpha"), and the friend's English is voiced in your headphones in Mandarin Chinese under the second profile's context ("小队"). In step 4 the friend's English is voiced in Japanese under the shared profile.
- **Failure:** either direction uses the other's languages or context, or clearing the separate incoming profile fails to return incoming to Japanese.
- **Settles:** product Done when 9, G16, G17, G24.

## A same-language profile re-voices and never translates

- **Needs:** a signed-in desktop with headphones, a microphone, VB-CABLE, a ready engine (run it once with the local engine and once with Gemini), a running call app chosen in **Audio** under **Your call app** and set to record `CABLE Output`, in a call with a friend who speaks Japanese, and **Settings → Outgoing** set to Push-to-talk with F8 assigned. Use invented sentences.
- **Do:**
  1. In **Profiles** choose **New profile**, name it, and set **Your language** to Japanese. Set **Call's language** to Japanese, then to English, then back to Japanese, watching the editor. Choose **Save profile** and select the profile.
  2. Look at the profile's row, the header's Profile chip and the chip's menu.
  3. With outgoing Off and the transcript empty, choose **Test in headphones**. Hold F8, say a Japanese sentence and release.
  4. Press F9 to enter Translating. Hold F8, say another Japanese sentence and release. Ask the friend what they heard. Then copy that entry with its Copy icon and paste it into a text editor.
  5. In the header turn **Incoming** **On** and look at Incoming's status on Session and in the header. Have the friend say two Japanese sentences.
- **Pass:** in step 1 the editor says the profile only re-voices as soon as both languages are Japanese, the sentence goes when they differ, and no field or button moves. In step 2 the row, the chip and its menu say Japanese and voice only, never a language beside itself. In step 3 the headphones play the sentence in the chosen Japanese voice in the same words, and the transcript shows those words once, marked Test, reading **Waiting to be voiced** or **Voicing** before **Voiced** and never **Translating**; the cable stays silent. In step 4 the friend hears the same words in the chosen Japanese voice and none of your own voice, the transcript shows them once with no translation, and the pasted text holds them once with no translated line. In step 5 Incoming's status says the call is shown and not voiced, never translating; each of the friend's sentences appears marked **Heard**, and you hear only the friend's own voice.
- **Failure:** the editor says nothing until saving, or a field moves as the sentence comes or goes; a row, the chip or its menu shows a language pair; the voiced words differ from the words shown, are spoken in another language or voice, or appear twice; an entry reads **Translating**; the friend's speech is voiced to you; or Incoming's status says translating. Write down the engine, the step, and what was shown and heard.
- **Settles:** G13, G17, G18.

## Push-to-talk ignores the Open mic limits

- **Needs:** the devices, Gemini key and Japanese-to-English profile from the Gemini call check (restore the key and reselect the Japanese-to-English profile if you finished that check), a full-screen game, and two different call apps with a far-end listener. Use the default F8 and F9 hotkeys, or note their current assignments.
- **Do:**
  1. Choose VB-CABLE as the call app's microphone and set the call app to transmit on voice activity. In Settings → Outgoing select Push-to-talk, set **Open mic pause length** to 0.8 seconds and **Open mic maximum utterance length** to 8 seconds, and set **Your mic in the call** and **Hear the translation** to 0%. In Settings → General, On this PC, check that **When TranslationPortal starts** is **Off**. Quit and restart TranslationPortal. Check the values in Settings → Outgoing.
  2. With the full-screen game focused and outgoing still Off, speak a Japanese sentence. Press F9 once to enter Translating. Hold F8 through a Japanese sentence with a ten-second pause between its two parts. Release F8, then say another sentence without holding it. Wait for the translation of the held sentence to finish.
  3. Press F9 once and say a short English sentence without holding F8. Press F9 again and hold F8 through another Japanese sentence.
  4. Set up the other call app to record from the same VB-CABLE endpoint and to transmit on voice activity. Restart TranslationPortal, then repeat steps 2 and 3 with no changes to its settings.
- **Pass:** the saved settings are in effect after restart, with outgoing Off and an empty transcript. At each far end, Off is silent. Translating voices one English sentence covering both parts of the hold, beginning after release. The listener hears neither the microphone during the hold nor the unheld sentence. Pass-through carries the English microphone audio, and the next held Japanese sentence is translated again.
- **Failure:** either app hears audio while Off, hears the original microphone or unheld speech while Translating, receives more than one translation for the long hold, or needs different TranslationPortal settings.
- **Settles:** product Done when 1, G6, G7, G8, G11, G23.

## Open mic pauses and maximum length in a call

- **Needs:** the devices, Gemini key and Japanese-to-English profile from the Gemini call check (restore the key and reselect the Japanese-to-English profile if you finished that check), and a call app recording from VB-CABLE with a far-end listener.
- **Do:**
  1. In Settings → Outgoing select Open mic, set **Open mic pause length** to 0.8 seconds and **Open mic maximum utterance length** to 4 seconds, and leave **Your mic in the call** at 0%. Enter Translating and return to Session.
  2. Without touching the push-to-talk key, say two short Japanese sentences with a pause of about two seconds between them. In the first, hesitate for less than half a second between two phrases.
  3. After both translations play, speak continuously for about seven seconds, making the beginning and end easy to tell apart. Inspect the new transcript entries and ask the listener for their order.
- **Pass:** Session says Open mic is active and the meter appears during capture. The first hesitation stays within the first entry, and the longer pause separates the two sentences. Continuous speech yields two separate outgoing entries in order, with the second continuing from the first. The call hears only the corresponding translations, in order.
- **Failure:** capture needs F8, a short hesitation splits the first sentence, the long pause fails to split the two sentences, continued speech goes missing at the maximum, or the far end hears original speech.
- **Settles:** G6, G7, G8, G9, G10, G18, G33.

## The archive's first start on a fresh Windows 11 PC

- **Needs:** `TranslationPortal.zip`, made as *Before any check* says, on a USB stick or in a shared folder. A signed-in Windows 11 x64 PC, under an ordinary (not administrator) account, that has never had TranslationPortal, VB-CABLE, a .NET runtime or a separately installed Visual C++ runtime: in **Settings > Apps > Installed apps**, searching for `.NET`, `Visual C++` and `VB-Audio` finds nothing, and in PowerShell `dotnet --list-runtimes` says `dotnet` is not recognized. Headphones; no call app, microphone or network is needed until step 6.
- **Do:**
  1. Copy `TranslationPortal.zip` into your Documents folder, right-click it, choose **Extract All…**, and accept the folder it suggests (`Documents\TranslationPortal`). Open `README.txt` there and read it through.
  2. Start `TranslationPortal.exe` from that folder (if Windows says it protected your PC, choose **More info**, then **Run anyway**). Write down whether any prompt asked for an administrator, for .NET or for another download.
  3. Look at **Set up your session** on Session. Choose the **Virtual microphone** row's **Get VB-CABLE** button, close the browser page it opens, then open Audio.
  4. Minimize the window, then start `TranslationPortal.exe` again from the same folder. Open Task Manager's Details tab.
  5. Close the window. Open `%LOCALAPPDATA%\TranslationPortal` in File Explorer and note what is there.
  6. Install VB-CABLE from the address the window named, as `README.txt` says, and start `TranslationPortal.exe` again. Open Audio.
- **Pass:** step 1 extracts without an error, and `README.txt` names VB-CABLE and `https://vb-audio.com/Cable/` as the one thing to install. In step 2 the window opens with no prompt of any kind. In step 3 both the outgoing and incoming directions are Off, the engine is shown, and the **Virtual microphone** row shows that the virtual microphone is missing and that installing VB-CABLE needs administrator rights and may ask for a restart, and **Get VB-CABLE** opens `https://vb-audio.com/Cable/` in your own browser while the window stays on Session. Audio says "No VB-CABLE was found, so there is no virtual microphone." with `https://vb-audio.com/Cable/` and the same installation notes. In step 4 the minimized window comes back and forward, and Details lists one `TranslationPortal.exe`. In step 5 the process ends within seconds, and the folder holds only what the app keeps (its WebView2 data, and `settings.json` if anything was changed). In step 6 Audio names the virtual microphone, `CABLE Output (VB-Audio Virtual Cable)`, and both directions are Off.
- **Failure:** the extraction fails, or a file in the archive is blocked: write down the message. A prompt for an administrator, for .NET, for the Visual C++ runtime or for WebView2, or the app not starting: write down the prompt or message word for word (the folder is not all a PC needs). The window not naming VB-CABLE and where to get it (G20, P1), either direction not Off (G6, G13), or a second `TranslationPortal.exe` running after step 4 (G22).
- **Settles:** T4 (the archive, per user, no elevation, no service), the Technical Specification's *Foundations* (*Runtime*: "the app folder is all a PC needs", *Packaging*) for starting the app, G20, G22, P1, G6 ("each run starts in off" where no pass-through start was chosen for this PC), and G13 ("each run starts with it off"). The local engine from the same folder is checked in *The local engine offline, recorded from the virtual microphone (product check 4)*, the speech detector in *Open mic from the archive on a fresh Windows PC*.

## Open mic from the archive on a fresh Windows PC

- **Needs:** a signed-in Windows 11 x64 PC with a microphone, headphones and WebView2. Use a fresh test account with no TranslationPortal settings and a PC with no separately installed Visual C++ Redistributable. Leave the virtual microphone unavailable, either by doing the check without VB-CABLE or by disabling both VB-CABLE devices. A call app, local models and a real Gemini key are unnecessary.
- **Do:**
  1. Extract `TranslationPortal.zip`, made as *Before any check* says, on the test PC.
  2. Disconnect the test PC from the network and run `TranslationPortal.exe` from that folder. In **Audio** choose the microphone and headphones. In **Engines** leave Local unready, choose Gemini in the list, enter `offline-detector-test` in its detail, and choose **Check and save key**. Wait for the Unchecked verdict and check the selected engine. In **Profiles** create the first Japanese-to-English profile and check the selection.
  3. In **Settings → Outgoing** choose Open mic. With outgoing Off and an empty Session transcript, check which setup row is still missing. Choose **Test in headphones**, wait for the prompt to speak, say a short Japanese sentence and pause. After the test finishes, remove the test key in **Engines** before reconnecting the PC.
- **Pass:** the app opens, Gemini is selected after the unchecked key is saved, and the first profile is selected when saved. Session shows the virtual microphone missing and still offers **Test in headphones**. The app detects the sentence and creates one Test entry. The entry becomes Failed with “Gemini could not be reached” because the PC is offline.
- **Failure:** the app fails to open, prompts for a separate runtime, hides the spoken test solely because VB-CABLE is missing, reports a speech-detector error, or never captures the sentence. Report the step and the message shown.
- **Settles:** F2, G9, G19, G29 and the Technical Specification's *Foundations* for the packaged CPU detector.

## Original volume and Cancel in the two capture styles

- **Needs:** the devices, Gemini key and Japanese-to-English profile from the Gemini call check (restore the key and reselect the Japanese-to-English profile if you finished that check), and another program recording CABLE Output. Use the default F8 hotkey or its current assignment.
- **Do:**
  1. In Pass-through, record a short phrase at a steady level for comparison. In Settings → Outgoing select Push-to-talk and set **Your mic in the call** to 50%. In Translating, hold F8 and repeat the phrase, then release and say more without holding F8. Wait for the translation to finish.
  2. Hold F8 again and start speaking. Select **Cancel speech** in Session while still holding the key, continue speaking, then release. Keep recording through the end of the hold.
  3. In Settings → Outgoing select Open mic and keep **Your mic in the call** at 50%. In Translating, tap near the microphone between sentences, then say one short sentence. Check the own-voice indication in Session and Settings → Outgoing even between utterances.
  4. Set **Your mic in the call** to 0%. Speak a new sentence in Open mic, then switch back to Push-to-talk and hold F8 for another.
  5. In Settings → Outgoing set **Lag limit** to 2 seconds, its shortest choice, and keep Push-to-talk. Start a new recording of CABLE Output. In Translating, speak held sentences back to back for half a minute: hold F8 for one short sentence, release, and hold again within a second, about ten times. Stop recording once every transcript entry shows Voiced or Not voiced. Then set **Lag limit** back to None, close and restart TranslationPortal, and check that Settings → Outgoing shows None.
- **Pass:** at 50%, the original in Push-to-talk is quieter than in Pass-through and reaches the cable only during the hold. Its translation plays after release. Nothing from the cancelled hold reaches the cable after already buffered audio, and the hold leaves no transcript entry (as no words were recognized before the cancel). Open mic carries the original between utterances and also voices the translation. The own-voice indication is visible throughout Translating at 50% and clears at 0%. At 0% the cable carries only the translations. In step 5 every Voiced entry shows a delay of at most 2.0 s, and each starts in the recording no more than 2 seconds after the end of its hold. Expect some entries marked Not voiced, with the text recognized and translated so far and no delay; none of them is heard in the recording, and the Voiced ones are heard whole, in the order spoken. After the restart Settings → Outgoing shows None.
- **Failure:** original speech reaches the cable at 0%, original audio remains on after cancelling a held utterance, the call misses original audio between utterances in Open mic, or the own-voice indication disagrees with the mode and volume. In step 5, a Voiced entry with a delay above 2.0 s, a translation heard that the transcript marks Not voiced, a voiced translation cut off before its end, or None not shown after restart. If every entry is voiced, speak faster or longer sentences and repeat; if every entry is Not voiced, the engine is slower than 2 seconds on this PC: record the delays and repeat with shorter sentences.
- **Settles:** product Done when 8, G6, G8, G12, G18, G23, G26, G27.

## Gemini key storage under the signed-in Windows account

- **Needs:** a signed-in Windows desktop and the .NET 10 SDK, with the build above complete. The tests use synthetic keys and run offline on a PC with or without audio devices.
- **Do:** from a terminal on that desktop, run `dotnet test --filter FullyQualifiedName~TranslationPortal.Tests.Engines.Gemini`, `dotnet test --filter FullyQualifiedName~TranslationPortal.Tests.Engines.CloudKeysTests` and `dotnet test --filter FullyQualifiedName~TranslationPortal.Tests.Start.GeminiRegistrationTests` from the repository root.
- **Pass:** all three commands succeed and each summary shows tests passed, zero failed, and zero skipped.
- **Failure:** the command errors, runs zero tests, or reports a failed or skipped test. Report the command error or the affected test name and reason.
- **Settles:** storing and reopening the key under the signed-in account (G3, S6), and replacing, removing, and cleaning up after a simulated interrupted write (*State*, *Cloud key*).

## Recent conversation controls during an outgoing call

- **Needs:** a signed-in desktop, the devices, a Japanese-to-English profile, both engines ready (local models downloaded and a working Gemini key stored), and a running call app (such as Discord) chosen in **Audio** under **Your call app**, using `CABLE Output`, with an English-speaking friend at the far end. Use invented speech.
- **Do:**
  1. In **Settings → General**, under **Conversation memory**, set **Length** to its default (8). In **Settings → Incoming**, turn **Listening** on while keeping **Incoming** **Off**. Return to **Session** and enter **Translating**. Check that the header shows **Listening**.
  2. Have the friend ask `"Has your sister found her keys?"`. Wait until the transcript shows the question marked **Heard** (not voiced). Then hold F8 and answer 「まだ探している」. Note what the far end hears.
  3. In **Session**, select **Clear** beside **Conversation memory** and repeat 「まだ探している」. Check that earlier transcript entries stay visible and note what the far end hears.
  4. Have the friend ask `"Has your sister found her keys?"` again. Once the transcript shows it **Heard**, open **Engines**, choose the other ready engine in the list and **Select** at the top of its detail, wait until the header's Engine chip shows the newly selected engine, then answer 「まだ探している」. Note what the far end hears.
  5. Close and restart TranslationPortal with **Listening** still on. Before switching either direction, have the friend say a sentence in the call and wait several seconds. Then press F9 (or turn Incoming on and off), wait until the header shows **Listening**, and have the friend speak again.
  6. In **Settings → General** set the length to 0, enter **Translating**, say 「弟のレンが赤い自転車を買った」, wait until voiced, set length to 3, and say 「明日持ってくるそうだ」. Close and restart TranslationPortal and check **Settings → General**.
- **Pass:** in step 1 the header shows **Listening** across views. In step 2 the friend's question appears marked **Heard** with recognized text only and no voice in your headphones, and your answer is voiced as the sister still looking (`"She is still looking for them"`). In step 3 the retained count drops to zero, the transcript keeps all entries and the repeated answer is voiced without `"she"`. In step 4 selecting the other engine clears the recent conversation so the answer is again voiced without `"she"`. In step 5 nothing the friend says before your first direction switch appears in the transcript and the header does not show **Listening**; once your first switch succeeds, the header shows **Listening** and the friend's speech appears marked **Heard**. In step 6 length 0 prevents Ren/the bicycle from carrying into the later turn, and restart keeps length 3 with an empty transcript and both directions **Off**.
- **Failure:** a **Heard** entry is voiced or omitted from the recent conversation, emptying or switching engines fails to clear it, listening captures before the first direction switch after restart, emptying drops transcript entries, or restart loses the saved length. If an engine gives equally context-free wording in step 2, record the pronoun comparison as inconclusive and repeat with a clearer sentence.
- **Settles:** product Done when 7, G17, G18, G23, G24, G25, and L7/P7.

## The browser the app opens stays open after the app closes

- **Needs:** a signed-in desktop, the app extracted from the archive, the local models downloaded in Engines, and no browser window open. Turn off both VB-CABLE devices, playback and recording, in Windows' sound settings for the length of the check, so Audio offers VB-CABLE's web address as a link.
- **Do:**
  1. Start `TranslationPortal.exe`. In Engines, select Gemini and then the local engine again, and wait until Task Manager's Details tab shows `TranslationPortal.EngineHost.exe`.
  2. In Audio, click `https://vb-audio.com/Cable/` in the words about the missing virtual microphone.
  3. Close TranslationPortal's window. Start it again, wait as in step 1, then open Audio and click the link again. End `TranslationPortal.exe` from Task Manager's Details tab.
  4. Turn both VB-CABLE devices back on.
- **Pass:** step 2 opens VB-Audio's page in your default browser, and TranslationPortal stays open. In step 3 the browser stays open with its pages each time, while `TranslationPortal.EngineHost.exe` disappears from Task Manager within seconds of TranslationPortal ending.
- **Failure:** the link opens nothing, the browser closes with TranslationPortal, or `TranslationPortal.EngineHost.exe` outlives it. Note which, and which browser is the default.
- **Settles:** S5 (the engine host in the app's job from its first instant, ended with the app) and a web address opened outside that job.

## The local models: size, download, cancel and removal

- **Needs:** a signed-in desktop with a network connection and at least 10 GB free on the drive holding `%LOCALAPPDATA%`; VB-CABLE installed; no `%LOCALAPPDATA%\TranslationPortal\models` folder (remove it while the app is closed if one exists); TranslationPortal not running. Once started, the app has a microphone chosen in Audio, a profile selected, and the local engine selected in Engines (as it is on a fresh install).
- **Do:**
  1. Start the app and open Engines. Write down the size Local engine's detail shows and the free space beside it, compare that free space with the drive's free space in File Explorer's This PC, and read the reference hardware beside them.
  2. Select Download models. Once the arrived size passes 1 GB, select Cancel download and write down the kept size the card then shows. If the card already says Downloaded, select Remove models and repeat this step.
  3. Select Resume download and watch the arrived size it starts from, then leave it until the card says Downloaded. In File Explorer, open `%LOCALAPPDATA%\TranslationPortal\models`, select every file, and open Properties.
  4. On the Session view, switch the outgoing direction to translating, then go back to Engines and select Remove models.
- **Pass:** step 1 shows `Not downloaded · <size> download · <free> free`, the free space within 0.1 GB of File Explorer's, and names the GeForce RTX 4080 (16 GB), the Ryzen 9 9950X3D, 96 GB of memory and NVIDIA's display driver, and says a graphics card is not required. In step 2 the arrived size grows and, after the cancel, the card says `Partly downloaded · <kept> of <size> kept · <free> free`, the kept size at least 1 GB, and offers Resume download without a failure. In step 3 the arrived size starts at the kept size and, once it grows, never falls back to 0 or below the kept size, and the Properties size matches the size written down in step 1 to its one decimal (both count 1024 bytes to a KB), and no file there ends in `.download`. In step 4 the card says `Not downloaded`, the models folder is empty, Task Manager shows no `TranslationPortal.EngineHost.exe`, and the Session view shows the outgoing direction off, naming the local models as missing.
- **Failure:** the sizes differ: the shown size is not the downloaded files' sum (G2). The resumed download starts from 0 or a smaller size: write down both sizes; the download server ignored the resume request, or the kept file was not resumed (State *Models*). The download fails: write down the card's sentence; a network failure with a working connection points at the model addresses in `src/TranslationPortal/Engines/Local/LocalModelManifest.cs`, a disk failure at the free space or the folder's permissions. The removal says Windows refused, or the engine host keeps running: write down which, and whether another program had the folder open (State *Models*).
- **Settles:** G2 (size and free space shown before the download, cancel keeping what arrived, resume, removal), L5 and P5 (the reference hardware beside the size), State *Models* (removal ends the engine host and deletes the files), G21 for the local engine.

## The local engine offline, recorded from the virtual microphone (product check 4)

- **Needs:** a signed-in desktop; VB-CABLE installed; a microphone and headphones; the local models downloaded in Engines (the entry above) and the local engine selected; a Japanese-to-English profile selected; push-to-talk with its hotkey assigned; the outgoing original volume at silent; a second program that records from a recording device, such as Windows' Sound Recorder or Audacity, set to record `CABLE Output (VB-Audio Virtual Cable)`.
- **Do:**
  1. Disconnect the PC from every network (unplug the cable, turn off Wi-Fi) and check in Windows' network settings that it shows no connection.
  2. Start recording `CABLE Output` in the second program.
  3. In TranslationPortal switch the outgoing direction to translating. Hold the push-to-talk hotkey, say a short Japanese sentence such as 「右に敵が二人いる、気をつけて」, and release. Wait until the transcript marks it voiced; on this hardware recognition and translation can take a minute or more.
  4. Repeat step 3 with a sentence holding a number and an English name, such as 「Apexで3人倒した」.
  5. Stop the recording and play it back on the headphones.
- **Pass:** each sentence appears in the transcript with its Japanese as recognized, an English translation, and is marked voiced. The recording holds an English voice saying exactly each translation the transcript shows, the number and the name included, and nothing of your own voice, before or during either hold. The PC stayed disconnected throughout.
- **Failure:** an utterance marked failed: write down the cause the transcript gives (an engine error names no words of the utterance); a failure only while disconnected means the local engine reached for the network (G2). Your own voice in the recording: the outgoing original volume was not silent, or the microphone reached the virtual microphone in translating (G6). A word shown but not heard, or heard but not shown: write down both (G18).
- **Settles:** product Done when 4; G2 (works with the network disconnected), G6, G7, G18 for the local engine, P3.

## The real local engine's separate check on a PC with the models

- **Needs:** the .NET 10 SDK and this repository built with `dotnet build`; the local models downloaded by the app, so `%LOCALAPPDATA%\TranslationPortal\models` holds every file the app's manifest names; about 10 GB of free memory. No network or audio device is needed.
- **Do:** from the repository root in PowerShell, with TranslationPortal closed:
  ```
  [Console]::OutputEncoding = [Text.Encoding]::UTF8
  $env:TRANSLATIONPORTAL_REAL_MODELS = "$env:LOCALAPPDATA\TranslationPortal"
  dotnet test --filter FullyQualifiedName~TranslationPortal.Tests.Engines.RealEngineCheck --logger "console;verbosity=detailed"
  Remove-Item Env:TRANSLATIONPORTAL_REAL_MODELS
  ```
  The first line lets the terminal show the Japanese and Mandarin text. Without the variable the real check is reported skipped, as in every other `dotnet test` run; the same filter also runs its seven quick checks of how it tells the languages apart, with or without the variable.
- **Pass:** every check passes, the real one included. Its printed lines give five sentences spoken by the engine's own voice, one each in English, Japanese, Mandarin, Spanish and Japanese again, then the text recognized, its translation into Mandarin, English, Japanese, English and Spanish, and the length of the voiced translation, each step with the seconds it took. So each of the four languages is both recognized and translated into. Read the printed text for sense: each recognition is close to the sentence spoken, and each translation means the same in its language. The check tells Spanish from English by its accented letters and inverted marks or its commonest words, and asserts no fixed translation.
- **Failure:** "do not match the built-in manifest": download the models again in Engines. A step that failed prints its cause. A step that returns text in the wrong language, or text that reads as nonsense, names the model at fault: recognition (Whisper), translation (Hy-MT2) or voicing (Kokoro and its front ends).
- **Settles:** R8's separate check; G4 and P3 for the local engine on the CPU, its four languages included.

## The local engine's Spanish voices to a native listener

- **Needs:** a signed-in desktop, a chosen microphone and real headphones, and the local models downloaded with the local engine selected. Models downloaded before the local engine offered Spanish show **Partly downloaded**; select **Resume download** to fetch the three Spanish voices. Also needs a native Spanish speaker who listens and judges. Create a Spanish-to-Spanish profile (it only re-voices, so the voice says exactly what the transcript shows) and an English-to-Spanish profile, and select the first with Push-to-talk.
- **Do:**
  1. Open **Settings → Voices**, switch to Spanish, and click **Sample** for each of the three voices: Dora, Alex and Santa.
  2. Choose **Use** for Dora. With outgoing Off, turn on **Test in headphones**. Hold the push-to-talk key and say each of these sentences, one hold each: «El médico medicó al paciente.»; «Quedan 15, no 50.»; «Nos vemos el 12/12/2026.»; «Llego a las 3:15.»; «¿Dónde está Wraith? ¡Ahí, con Ana López!». If the transcript writes a number or date in words, say the next sentence and continue.
  3. Repeat step 2 with Alex and then with Santa in use.
  4. Select the English-to-Spanish profile and, still in the headphone test, say «There are two enemies on the right, watch out.» with each of the three voices in use.
- **Pass:** the listener hears every sample and test sentence as natural Spanish, word for word as the transcript shows it, with nothing left out. «médico» is stressed on its first syllable and «medicó» on its last. «15» and «50» are said as quince and cincuenta, and «no» as no, never número. The date is read as doce de diciembre de dos mil veintiséis and the time as tres y quince, or as the transcript writes them in words. The question and exclamation sound like a question and an exclamation, and the names are said. In step 4 the Spanish translation shown is the one voiced. No sentence is marked failed.
- **Failure:** the listener names the voice, the sentence and the word mispronounced, left out, or read as another word. A word left out or replaced fails G18. A stress on the wrong syllable, a misread number, date or time, or a voice that does not sound Spanish fails the front end (S11). A test marked failed: write down the cause it gives; such a sentence held a word the Spanish voice cannot say.
- **Settles:** G7, G18 and G29 for Spanish on the local engine; P3 for the local engine's Spanish; S11.

## The local engine on the graphics card within four seconds (product check 6)

- **Needs:** the reference PC: a GeForce RTX 4080 (16 GB), a Ryzen 9 9950X3D and 96 GB of memory, with NVIDIA's display driver installed and no CUDA toolkit (in PowerShell, `$env:CUDA_PATH` prints nothing). `TranslationPortal.zip`, made as *Before any check* says, extracted on the reference PC. VB-CABLE, a microphone, headphones and one call app (Discord) in a call; nothing else started by you. In TranslationPortal: the local models downloaded and the local engine selected, a Japanese-to-English profile, push-to-talk with its hotkey assigned, the recent-conversation length at its default (8), the outgoing lag limit at None, the outgoing original volume at silent.
- **Do:**
  1. Run `TranslationPortal.exe` from the extracted folder. Open Task Manager, Details, right-click a column heading, Select columns, and add **Dedicated GPU memory** and **GPU**.
  2. Switch the outgoing direction to translating. Hold the push-to-talk hotkey and say about 10 seconds of Japanese, timing it with a stopwatch (no longer than 10 seconds), such as 「右の建物に敵が二人いるから、回り込んで後ろから一緒に攻めよう、僕が先に行くね」, and release.
  3. While the transcript shows the utterance being recognized and then translated, watch `TranslationPortal.EngineHost.exe` in Task Manager: write down its **Dedicated GPU memory**, and its **CPU** while recognized text is awaited and again while the translation is awaited. Once the transcript marks the utterance voiced, write down the delay it shows.
  4. Choose Open mic, set the maximum utterance length above 10 seconds, and say the same sentence without a pause longer than the pause length; write down the delay the transcript shows.
- **Pass:** both utterances are marked voiced with a delay of 4.0 seconds or less, and the far end hears the English. The host is on the card for both models: its dedicated GPU memory is above 5 GB (Whisper's 0.6 GB file and Hy-MT2's 4.6 GB file with their working memory), and its CPU stays below 10% during both recognition and translation.
- **Failure:** a delay above 4.0 seconds with the host on the card: write down each delay; T1's measurement below decides what changes. A model on the CPU: the host's CPU near 50% while the recognized text is awaited means recognition ran on the CPU; near 50% while the translation is awaited means translation did; dedicated GPU memory under 1 GB means neither model is on the card, and between 1 and 5 GB that translation is not. Write down which, the driver version (`nvidia-smi` in PowerShell), and whether `$env:CUDA_PATH` is empty: the host tries the card once per run and keeps the CPU builds after a failure, so restart TranslationPortal before trying again (Composition *Engines*).
- **Settles:** product Done when 6; G5 on the reference hardware (L5, P5); Composition *Engines* and S10 (the CUDA builds serve from the app folder with only the display driver); T1 together with the entry below.

## Graphics memory and delay beside a running game (T1)

- **Needs:** everything the entry above needs, on the same PC and extracted folder, and a demanding full-screen game such as Apex Legends, running in a match or its firing range.
- **Do:**
  1. With the game running, repeat steps 1 to 3 of the entry above in push-to-talk. Write down the host's dedicated GPU memory, the game's, and Task Manager's Performance, GPU, **Dedicated GPU memory** total of 16 GB.
  2. Repeat the 10-second utterance five times and write down each delay the transcript shows, and whether the game's frame rate visibly dropped while each was translated.
- **Pass:** this measurement has no pass of its own: it gives the numbers T1 is decided by. Keep the current choices (Whisper large-v3-turbo `q5_0`, Hy-MT2-7B `Q4_K_M`, Kokoro at full precision, a translation context of 16,384 tokens) when every delay is 4.0 seconds or less and the game and the host fit in the 16 GB together.
- **Failure:** the total reaches 16 GB, the host falls back to the CPU (see the entry above), or a delay exceeds 4.0 seconds: write down which. Those numbers decide T1's three choices: Hy-MT2-1.8B in place of the 7B model, a smaller quantization of either model, or a shorter translation context, which must still hold a 2,000-character context and a recent conversation of 4,000 characters beside a 10-second utterance (T1, P6, P7).
- **Settles:** T1 (Hy-MT2's size, each model's quantization, the translation context length), measured as G5 requires.

## When the local models load and leave graphics memory (T2)

- **Needs:** the reference PC and the extracted folder as the product check 6 entry needs them, with the same Task Manager columns (**Dedicated GPU memory**, **GPU**, **CPU**), and a stopwatch. VB-CABLE, a microphone and headphones chosen in Audio; nothing else started by you: no call app or game is needed. In TranslationPortal: the local models downloaded; a Gemini key stored and shown as checked, so the cloud engine is ready (a cloud engine without a key would turn translating off when selected); a Japanese-to-English profile; push-to-talk with its hotkey and the pass-through hotkey assigned; the outgoing lag limit at None and the original volume at silent in Settings → Outgoing; the local engine selected; in Settings → General, **When TranslationPortal starts** (under **On this PC**) at **Off** and **Keep running when I close the window** (under **Window**) off; then TranslationPortal closed. Run no test in headphones before step 2: it loads the models early.
- **Do:**
  1. Restart Windows, so the model files are not already in memory. Start `TranslationPortal.exe` from the extracted folder and open Task Manager, Details. Write down whether `TranslationPortal.EngineHost.exe` is listed.
  2. On the Session view, with the outgoing direction off, press the pass-through hotkey and start the stopwatch. Stop it when the Session view shows Translating (the translating sound plays then too). Write down the time: the first switch's wait with cold files.
  3. With nothing being said, write down the host's **Dedicated GPU memory**, and Task Manager's Performance, GPU, **Dedicated GPU memory** total.
  4. Hold the push-to-talk hotkey, say a Japanese sentence of about 5 seconds, and release. The transcript shows Capturing from the press; after the release, while it shows Recognizing, and again while it shows Translating, write down the host's **Dedicated GPU memory** and **CPU**. Wait until it is marked voiced.
  5. Close TranslationPortal, start it again from the same folder (Windows not restarted), and repeat steps 2 and 3: the first switch's wait with warm files.
  6. With the outgoing direction translating and nothing being said, write down the Performance total again, then open Engines and select Gemini. Watch the host in Details for 10 seconds; write down how many seconds it stays listed, and the Performance total once it has gone.
  7. Choose **Local engine** in the list and select **Select**, starting the stopwatch. Stop it when it shows **Selected** and the Engine chip at the top shows Local engine, Local. Write down the time: the selection's wait. While it runs, watch the button, the Engine chip and the new host's **Dedicated GPU memory**.
  8. Hold the push-to-talk hotkey and keep saying Japanese; after about 3 seconds, while still holding it, choose **Gemini** in the list and select **Select** with the mouse, check that the Engine chip shows Gemini, Cloud, keep speaking for about 3 seconds more and release. After the release, while the transcript shows that utterance Recognizing and then Translating, write down the host's **Dedicated GPU memory** and **CPU**. Watch the host in Details until 10 seconds after the transcript marks the utterance voiced, and write down the seconds from the voiced mark until the host is no longer listed.
  9. Choose **Local engine** in the list, select **Select** and wait until it shows **Selected**, then switch the outgoing direction to off with the header switch and start the stopwatch, leaving TranslationPortal alone. Write down whether the host is listed at 9 minutes, and the minutes until it is no longer listed. Then press the pass-through hotkey and time the wait as in step 2: the first switch after a rest.
- **Pass:** step 1 lists no host: the saved engine loads at the first switch, not at start. After each of the waits of steps 2, 5 and 7 the host is listed with dedicated GPU memory above 5 GB (Whisper's 0.6 GB file and Hy-MT2's 4.6 GB file with their working memory): the load served, on the card. In step 7 the button reads Preparing… and the Engine chip shows Gemini, Cloud while the new host's memory climbs, and both change only once it has reached about step 3's amount. The models are on the card in steps 4 and 8, as the product check 6 entry tells it, for recognition and for translation each: the host's CPU below 10% after the release while the utterance shows Recognizing, and while it shows Translating. In step 6 the host leaves within a few seconds and the Performance total falls by about the host's memory written down in step 5. In step 8 the host stays, with its memory, while the utterance shows Recognizing and Translating, the utterance is marked voiced, and the host leaves within a few seconds after. In step 9 the host is still listed at 9 minutes and leaves at about 10 minutes, and the switch after the rest shows Translating once a new host's memory has reached about step 3's amount.
- **Failure:** the host's CPU near 50% after the release while the utterance shows Recognizing means recognition ran on the CPU, near 50% while it shows Translating that translation did, and dedicated GPU memory under 1 GB that neither model is on the card: the waits then measure the CPU builds and decide nothing; write down which, the driver version (`nvidia-smi`) and whether `$env:CUDA_PATH` is empty, and restart TranslationPortal before trying again, since the host keeps the CPU builds for the rest of a run once the card fails (Composition *Engines*). A wait that ends with no host listed, or with the next utterance marked failed with "The local engine could not load its models.", timed a failed load: write down the cause, and its time decides nothing. A host listed in step 1: the models load at start. The host still listed 10 seconds after step 6, or after step 8's voiced mark: the models are not released (T2). In step 8 the utterance marked failed with "The engine stopped with an error.", or the host gone while the utterance still shows Recognizing or Translating: the engine was released while an utterance stamped with it remained (the stamp entry). In step 7 the button reading Selected, or the Engine chip showing Local engine, while the new host's memory is still well below step 3's amount: the selection took effect before the models loaded (the G5 entry). In step 9 the host gone before 9 minutes, or still listed at 11: the rest before release is wrong (T2); the switch after the rest showing Translating before the new host's memory climbs: it took effect before the models loaded (the G5 entry).
- **Settles:** T2, by these numbers. Loading stays when the local engine is selected and at the first switch into translating after a start, as built, while the first switch's waits (steps 2 and 5) are each 5 seconds or less; when either is longer, the saved local engine's models load at start, in the background. Release stays when another engine is selected and no utterance stamped with the local engine remains, as built, unless the selection's wait (step 7) is longer than 5 seconds and the T1 entry shows the host's memory (step 3) fitting beside the game within the card's 16 GB; then the models stay loaded while the cloud engine is selected. Release also comes 10 minutes after the last route, test, utterance or voice sample using the selected local engine ends, as built, while the switch after the rest (step 9) waits about as long as step 5. Any change keeps a selection or switch taking effect only once the models are loaded (the G5 entry) and no release while an utterance stamped with the local engine remains (the stamp entry of G1, G16, G24).

## Assigning hotkeys on a real keyboard

- **Needs:** the reference PC with the headphones and microphone chosen in Audio, a running call app chosen in Audio under Your call app (in a call with a friend for step 7), a profile selected, a ready engine, and a game installed that takes keyboard input and can run in a window (any game that runs as your own user, not as administrator). Start from the default hotkeys: push-to-talk F8, pass-through F9, off, cancel, and incoming not assigned.
- **Do:**
  1. Open **Settings → Hotkeys & sounds**. Check the five rows: Push-to-talk shows F8, **Translate on/off** shows F9, Off, Cancel, and Incoming **Not assigned**.
  2. Press Tab until **Assign** beside Off has the keyboard focus, press Space to select it, and watch the rows while Off waits: its row shows a prompt and **Stop** in place of its key. Then press F7.
  3. Select **Assign** beside Cancel and press Ctrl+Shift+K (hold Ctrl and Shift, then press K). Select **Assign** beside Incoming and press Ctrl+Shift+I.
  4. Select **Change** beside Off and press F9. Press F9 once more, then press Escape. Select **Change** beside Off again, press Escape, then press F9.
  5. Select **Change** beside **Translate on/off**, then select **Stop** in that row. Do the same once more and, instead of Stop, open another view; then come back.
  6. Start the game in a window beside TranslationPortal. Select **Change** beside **Translate on/off**, click inside the game's window so it has the focus, press F6 there, and click back into TranslationPortal.
  7. Have someone listen at the far end of a call set to the virtual microphone, or record `CABLE Output` in another program, and set **Hear the translation** in **Settings → Outgoing** to 50% (or watch the first entry's delay appear in the transcript). With the game in focus: press Ctrl+Shift+I to turn Incoming on, then press F6 (Translate on/off); hold F8, say a long sentence of about ten words and release; at once hold F8 again, say a short second sentence and release, before the first one's voice ends, while the friend speaks a sentence in the call so their translation plays in your headphones. While you still hear the first outgoing sentence (its transcript entry shows its delay once its voice starts, and the second entry already shows its recognized words with no delay yet) and the friend's incoming translation is playing, press Ctrl+Shift+K; if either ends before you can, repeat with longer sentences. Then hold F8 for a third sentence and let it be voiced. Press Ctrl+Shift+I again to turn Incoming off, and press F7.
  8. Select **Clear** beside Off. Press F7 in the game. Close and restart TranslationPortal and open **Settings → Hotkeys & sounds**.
- **Pass:** in step 2 the Assign buttons are unavailable while it waits, no row moves when the prompt appears, and pressing F7 neither presses a button nor starts a second assignment: Off shows F7, a short-lived "The off hotkey is now F7" appears above the view, and the row no longer waits. Step 3 shows the keys in your keyboard's own words ("Ctrl + Shift + K" and "Ctrl + Shift + I"). Step 4: F9 is refused: the Off row says in red, under its key, that F9 is already the Translate on/off hotkey and Off still uses F7, nothing above that row moves, and the row keeps waiting with **Stop** shown; F9 pressed again switches no mode. Escape ends the wait with Off still F7 and nothing saved, and the second time Escape is not assigned to anything and F9 switches the mode. Step 5: after Stop, and after leaving the view, F9 switches the mode at once. Step 6: **Translate on/off** shows F6, and from then on F9 does nothing and F6 switches the mode. Step 7: Ctrl+Shift+I turns Incoming on with its sound; F6 enters translating with its sound; Ctrl+Shift+K stops the first outgoing sentence's voice (after the little already on its way), the second outgoing sentence is never heard, the transcript marks the first Cut short and the second Not voiced (or leaves no entry if cancelled before recognition returned words), the friend's incoming translation plays on whole in your headphones, and the outgoing mode stays translating with no mode sound; the third outgoing sentence is voiced; Ctrl+Shift+I turns Incoming off with its sound; F7 switches outgoing to off with its sound. Step 8: F7 no longer does anything and Off shows **Not assigned**; after the restart the view shows Push-to-talk F8, **Translate on/off** F6, Off **Not assigned**, Cancel Ctrl + Shift + K, and Incoming Ctrl + Shift + I.
- **Failure:** the key pressed for the assignment presses a button or starts a second assignment; the new key does not act until a restart, or the old one still acts; a refused key changes either hotkey, ends the wait, or switches the mode while the row waits; Escape is assigned; a hotkey stays dead after Stop or after leaving the view; the key pressed in the game is not taken; a cleared hotkey still acts; in step 7 the first outgoing sentence plays on after the cancel, the second is heard, the cancel interrupts the friend's incoming translation, the Incoming hotkey fails to toggle Incoming, or the mode leaves translating; or the restart shows other hotkeys. Write down the step, the keys pressed and what the view said.
- **Settles:** G11, G12, G13, G23, G30, product check 10 (cancel hotkey with incoming playing on and incoming hotkey), Composition *Hotkeys* ("reports the next combination pressed", "Settings refuses a hotkey equal to another"), S3.

## The silenced mode sounds keep the warning (product check 10, last part)

- **Needs:** the reference PC with VB-CABLE installed, a microphone and headphones chosen in Audio, a profile selected, a stored Gemini key, and Gemini selected in Engines. Outgoing off.
- **Do:**
  1. In **Settings → Hotkeys & sounds**, with **Sound effects** on, turn off **Mode & cancel cues**. With a game in focus, press the pass-through hotkey twice, then select **Off** in the window.
  2. In Engines choose Gemini in the list, then **Remove** under its key in Gemini's detail, and confirm its question. With the game in focus, press the pass-through hotkey.
  3. Turn **Mode & cancel cues** back on and press the pass-through hotkey again.
- **Pass:** in step 1 the mode changes to translating, pass-through and off with no sound in the headphones. In step 2 the warning plays in the headphones and the mode stays off. In step 3 the warning plays again; nothing reaches the call in any step.
- **Failure:** a mode sound plays while silenced (G30), the warning does not play in step 2, or the mode leaves off. Write down which sound played or was missing.
- **Settles:** product check 10's last sentence, G11, G21, G30.

## The theme follows Windows until chosen (product check 13)

- **Needs:** a signed-in Windows 11 desktop. No `settings.json` in `%LOCALAPPDATA%\TranslationPortal` (rename it aside first, and back afterwards), so the app starts as if for the first time. Windows' **Settings > Personalization > Colors > Choose your mode** at **Light**.
- **Do:**
  1. Start `TranslationPortal.exe`. Look at the window.
  2. While it runs, set Windows' mode to **Dark**, then back to **Light**, then to **Dark** again.
  3. In **Settings → General** choose **Light**. Set Windows' mode to **Light**, then **Dark**.
  4. In **Settings → General** choose **Dark**. Set Windows' mode to **Light**.
  5. In **Settings → General** choose **Match Windows**. Set Windows' mode to **Dark**, then **Light**.
  6. Close the app and look in `%LOCALAPPDATA%\TranslationPortal\settings.json` for `"theme"`.
- **Pass:** in step 1 the window and its native title bar are light. In step 2 both turn dark, light and dark with each change, within a moment, with no restart. In step 3 both are light and stay light. In step 4 both are dark and stay dark. In step 5 both are light at once, as Windows is, then follow each change. In every theme each view's text is readable on its background, and the lists, number fields, scrollbars and the microphone meter take the window's theme. `settings.json` says `"theme": "match-windows"`; before step 3 no `settings.json` was written by the start or by Windows' changes.
- **Failure:** the first window does not match Windows' mode, or a change of Windows' mode while matching leaves the window as it was (G32, S8): write down the mode Windows showed and the window's theme. A chosen light or dark theme moves with Windows, or some text or control keeps the other theme's colours: write down the view and the control.
- **Settles:** product check 13, G32, G23, the technical specification's G32 entry, S8.

## Copying the transcript and one entry into another program

- **Needs:** a signed-in Windows 11 desktop; the app ready to translate with a two-language profile (such as Japanese-to-English, a ready engine, the microphone and the virtual microphone present, as in *Fresh setup, Gemini translation in a call, and provider failure*); chosen headphones for the spoken test; Notepad.
- **Do:**
  1. Start `TranslationPortal.exe`. In **Settings → Outgoing**, set the capture style to **Push-to-talk**. In **Session**, with outgoing Off and an empty transcript, choose **Test in headphones**, then hold push-to-talk, speak one sentence and release. Wait until the test has played in your headphones.
  2. Switch outgoing to translating. Hold push-to-talk and say one sentence; let it be voiced. Hold push-to-talk again and say nothing, then release.
  3. Press the voiced entry's copy icon, at the end of the line with its delay (pointing at it shows **Copy this entry**), and choose **Both lines**. In Notepad press Ctrl+V.
  4. Press **Copy** in the transcript header and choose **As shown**. In Notepad press Ctrl+V on a new line.
  5. Open **Settings → General**, then press **Copy** in the docked transcript header and choose **As shown**, and paste once more.
- **Pass:** in step 2 the silent hold leaves no transcript entry and Outgoing's card says **No speech heard**. Step 3 pastes that entry's recognized and translated lines, the translated words exactly as heard. Step 4 pastes every entry the window shows, in its order, separated by blank lines: the test's first line says `Outgoing · Test`, the voiced entry's says `Outgoing`, each has `Recognized:` and `Translated:` lines and `Voiced · ` with the delay the window shows, and there is no entry for the silent hold. After step 3 the entry's copy icon shows a check mark in place, and pointing at it shows **Copied**; after steps 4 and 5 the header's button reads **Copied**. Step 5 pastes the same text as step 4. Nothing new appears in `%LOCALAPPDATA%\TranslationPortal` (compare the folder's listing before and after).
- **Failure:** the paste is empty or older than the window, or the window says nothing was copied: Windows refused the clipboard to the window (G18); write down the message. A pasted entry lacks a line the window shows, holds a line it does not, or its translated text differs from what was heard (G18). A new file holding transcript words appears (N3).
- **Settles:** G18 ("copy it, or any one entry, to the clipboard as text"), N3, R4.

## Exporting and importing everything saved (product check 12)

- **Needs:** a signed-in Windows 11 desktop; the app with at least two profiles, one of them selected, a chosen call app in **Audio** under **Your call app**, a Gemini API key stored and shown in **Engines**, the Gemini engine selected, and switching into translating working with your microphone and headphones (as in *Fresh setup, Gemini translation in a call, and provider failure*); Notepad. For steps 9 and 10, a second Windows 11 PC (or a second Windows account on this PC) where TranslationPortal has never stored a Gemini key, with a microphone whose name differs from this PC's and without that call app running, and a USB stick or shared folder to carry the file.
- **Do:**
  1. Start `TranslationPortal.exe`. In **Settings → General**, press **Export…**. In the dialog, choose your Documents folder, keep the suggested name, and press **Cancel**.
  2. Press **Export…** again and this time press **Save**.
  3. Press **Export…** again, browse to `%LOCALAPPDATA%\TranslationPortal`, switch the file-type list to **All files (*.*)**, pick `settings.json` and press **Save** (confirm replacing it if Windows asks).
  4. Open the saved `TranslationPortal settings.tpsettings` in Notepad. Use Notepad's **Find** to search for the key's first eight characters, then its last four. Close Notepad without saving.
  5. In **Profiles**, delete a profile that is not selected. In **Settings → Hotkeys & sounds**, give **Translate on/off** another key. In **Settings → General**, set the theme to the one the window is not showing.
  6. In **Settings → General**, press **Import…**, pick the file from step 2, and read what the window shows. Press **Cancel**.
  7. Press **Import…** again, pick the same file, and press **Replace and import**. Then open **Profiles**, **Settings → Hotkeys & sounds** and **Settings → General**, and press the pass-through key you assigned in step 5, then the one from before it.
  8. Close TranslationPortal and start it again; look at the same three views.
  9. In File Explorer, copy the file to `cut.tpsettings`, open the copy in Notepad, delete its last line, and save. In **Settings → General**, press **Import…** and pick `cut.tpsettings`.
  10. On the second PC, start TranslationPortal, press **Import…** in **Settings → General**, pick the file from step 2, and press **Replace and import**. Open **Session** and **Audio**, press the pass-through hotkey, and try turning **Incoming** **On**.
- **Pass:** step 1 writes no file and the window shows nothing beside the button. Step 2 shows a toast saying everything saved was exported, naming the file, and the file is in Documents. Step 3 says the file was not exported and asks for another place; the app's profiles are all still there after closing and starting it again. In step 4 the file shows the profiles, hotkeys, devices, call app, incoming settings, engine, voices and theme as text, ends with one line of 64 letters and digits, and neither search finds anything. In step 6 the window names the file and shows a grouped table listing the deleted profile as added back, the Translate on/off hotkey with your new key on this PC and the old one from the file, and the theme as changed; after **Cancel** nothing is changed. In step 7 the window says everything saved was replaced: the deleted profile is back, pass-through shows its old key, the theme is as exported and the window shows it at once; the old pass-through key switches the mode and the step 5 key does nothing. Step 8 shows the same. Step 9 says the file is damaged or cut short and nothing was imported, and nothing changes in the three views. In step 10 the profiles, hotkeys, call app and theme arrive; the window names the cloud key, this PC's microphone by the first PC's microphone's name, and the absent call app by its saved name as missing; both switching into translating and turning Incoming on are refused and the window says why.
- **Failure:** a cancel writes a file or reports an error, or step 2 reports success with no file there (G31): write down what the window said. Step 3 replaces `settings.json` or loses a profile (R5, G23). Either search finds part of the key (G3). Step 6 changes anything before **Replace and import**, or does not list a difference you made (G31): write down what it listed. After step 7 or 8 a profile, hotkey or the theme differs from the export, or the step 5 key still acts (G31, G23, G11). Step 9 imports anything (G31). On the second PC the import is refused, or a device, the absent call app, or the key is not named as missing (G31, G21).
- **Settles:** product check 12, G31, G3, G23, G21, R5, the State *Export and import* file form and its import, the real file dialogs.

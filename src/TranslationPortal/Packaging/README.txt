TranslationPortal
=================

TranslationPortal lets you speak one language in a voice call while the call hears another, and optionally hear the
call translated into your own language in your headphones. You speak Japanese, for example, and your call app hears a
synthesized English voice saying what you said; when the incoming direction is on, your friend's English also plays in
your headphones in Japanese beside their own voice. It runs on 64-bit Windows 11 and works with any call app that lets
you choose its microphone, such as Discord.


Start
-----

TranslationPortal comes in two packages holding the same files: an installer, TranslationPortal-<version>-win-x64.msi,
and a portable archive, TranslationPortal-<version>-win-x64.zip, which needs nothing installed. Use one of them.

1. With the installer: open the .msi file. Windows may warn that it protected your PC from an unrecognized app (choose
   More info, then Run anyway) or that the publisher could not be verified (choose Run): TranslationPortal is not
   code-signed. Read the licence and terms, tick that you accept them, and choose Install. It installs for your Windows
   account only, into %LOCALAPPDATA%\Programs\TranslationPortal, asks for no administrator rights, and adds
   TranslationPortal to the Start menu.
   With the archive: extract the whole archive into a folder you can write to, such as one in your Documents folder,
   and keep the files and folders in it together.
2. Start TranslationPortal from the Start menu (installer), or start TranslationPortal.exe from the folder you extracted
   (archive). If Windows says it protected your PC from an unrecognized app, choose More info, then Run anyway.
3. The window opens on Session with both the outgoing and incoming directions off. Later, for your call, choose the
   virtual microphone line at the foot of the navigation rail to open Audio, which shows the call input name or where
   to get VB-CABLE if it is missing.

From the archive's folder, to start it next time without opening the folder, right-click TranslationPortal.exe and
choose Pin to Start, or Show more options, then Pin to taskbar. Starting TranslationPortal again while it runs brings
its window forward instead of starting a second copy.


Try it in your headphones first
-------------------------------

You can hear your translations privately before you install anything: the headphone test needs no VB-CABLE and no call
app, and only you hear it. Until everything is ready, Session's empty transcript shows Set up your session with four
rows, Engine, Microphone & headphones, Profile and Virtual microphone. Some row buttons act right on Session (Download
Standard or Download High quality, Use Windows defaults, and Get VB-CABLE when VB-CABLE is missing); the rest open
Engines, Audio or Profiles. Whenever you finish a step on another view, the strip at the top offers Next for the next
unfinished step (passing over a download that is already running) or Back to Session. Steps 1 to 3 follow the first
three rows; once they are ready, step 4 tries the test. If you stop a test while a row is still missing, Remaining setup
keeps showing it above the transcript.

1. Engine. On Session's Engine row, Local engine is selected first. The row says in one line each what Local engine and
   Gemini mean (their languages, where your speech goes, their cost and what readies them), and shows the model set's
   download size and reference hardware: choose its Download button, Download Standard or Download High quality after
   the chosen model set, at first the one recommended for this PC, right there to start downloading while you finish the
   other steps, and the local models then run on this PC without sending your speech, the call's speech, recognized text
   or profile context off it. To use Gemini instead, choose Use Gemini on the Engine row to jump to Gemini's key field
   in Engines (or open Engines from the navigation rail or the Engine menu in the header). Engines lists Local engine
   under On this PC and Gemini under Cloud providers; choosing one in the list shows its detail beside it, where Local
   engine also offers both model sets to choose and download. In Gemini's detail, choose Open Google AI Studio to make a
   key in your browser, paste it as the Google AI Studio API key and choose Check and save key. Saving the key selects
   Gemini if the selected Local engine is unready; otherwise choose Select at the top of Gemini's detail. Gemini sends
   your speech, the call app's speech while Incoming or Listening is on, recognized text, profile context and recent
   conversation to Google.
   The engines differ in languages: every engine offers English, Japanese and Mandarin Chinese, and a cloud engine
   such as Gemini offers more. Each engine's detail lists the languages it offers, and Compare all, at the top of
   Engines, shows every engine side by side. A profile in a language the selected engine lacks stays saved; Session
   then names that language and the engine that offers it.
2. Microphone & headphones. On Session's Microphone & headphones row, choose Use Windows defaults to pick Windows'
   default microphone and headphones at once (when usable defaults exist), or choose Audio to pick them yourself. In
   Audio, under On this PC, choose your microphone and headphones, watch the level move as you speak, and choose Play
   test sound. While a download runs, Session's main button moves on to this step and then the profile.
3. Profile. Choose Profiles on the Profile row. In Profiles, choose Create your first profile. Enter a Profile name,
   set Your language and Call's language, add any Context, and choose Save profile. Your first profile is selected
   automatically.
4. Test in headphones. With outgoing Off, choose Test in headphones on Session's empty transcript; while only the
   virtual microphone is still missing it is Session's main button, and the strip at the top of the view where you
   finished your last step offers Try in headphones, which goes back to Session and starts the test. Until your
   engine, microphone, headphones and profile are ready, the line under the button lists what is still needed. Once
   a test is on, or once the transcript has entries while outgoing is Off, the Test in headphones switch at the top of
   the transcript appears so you can turn the test off or start another. Hold F8, say a sentence and release it: you
   hear its translation in your headphones only, and the call hears nothing. The test stays on until you turn that
   switch off, leave Off, or your microphone, headphones, engine or profile stops being ready, and works without
   VB-CABLE.


Install VB-CABLE for your call
------------------------------

VB-CABLE, VB-Audio's virtual audio device: https://vb-audio.com/Cable/

Install it as that page says. TranslationPortal plays its outgoing voice into VB-CABLE, and your call app records from
it as if it were a microphone. Nothing else needs to be installed: everything else TranslationPortal runs on is in
this folder, and TranslationPortal itself needs no administrator rights.


To make your first call
-----------------------

5. Virtual microphone and your call app. On Session's Virtual microphone row, if VB-CABLE is missing, choose Get
   VB-CABLE to open its download page in your browser (or Audio if VB-CABLE is installed but disabled). Once VB-CABLE is
   installed, open Audio (choose Set up call app beside Start translating on Session, Call app steps on that row while
   the setup list is open, or Audio in the navigation rail). In Audio, under Your call app, choose your running call
   app. Then, in that call app's voice or audio settings:
   - choose the virtual microphone Audio names, "CABLE Output (VB-Audio Virtual Cable)" as VB-CABLE installs it,
     as the microphone (input device) — Audio has a Copy name button beside it;
   - set it to transmit on voice activity, not its own push-to-talk, because a translation is voiced after you stop
     speaking;
   - keep your headphones as its speaker (output device).
   The last step's Pass-through button switches to Pass-through so you can check that the call hears you; afterwards
   choose Off under Outgoing in the header and return to Session.
6. Start translating. Once your engine, microphone, profile and virtual microphone are ready, choose Start translating
   on Session (shown on the empty transcript and kept above the transcript after a headphone test once the test is off;
   if your chosen call app is running and Incoming can start too, it reads Start call · Translating + Incoming and
   starts both). You can also press F9, the Translate on/off key, in any program, or choose Translating under Outgoing
   in the header. Hold F8 while speaking and release it to translate. Press F9 again for pass-through, where the call
   hears your own voice.

Each time TranslationPortal starts, both the outgoing and incoming directions are off, unless you choose Pass-through
under When TranslationPortal starts (see Optional): then outgoing starts in Pass-through whenever your microphone and
the virtual microphone are both ready. When you quit TranslationPortal, a call app still set to CABLE Output hears
nothing: set it back to your own microphone, or leave TranslationPortal running in Pass-through.


Optional
--------

- Hear the call translated: turn Incoming on from the header, or with the Incoming hotkey, to hear your call app's
  speech translated in your headphones beside its unchanged sound. Settings → Incoming sets its voice volume,
  speech-detection timing and lag limit. With Listening turned on there while Incoming is off, TranslationPortal
  recognizes the call app's speech after your first direction switch in a run, marks it Heard in the transcript
  without voicing it, and keeps it in Conversation memory so your replies keep context.
- Conversation memory: Session shows how many recent utterances translations draw on; Clear empties it.
- On Session or in Settings → Outgoing, Your mic in the call lets the call hear your own voice beside the translation.
  Use Hear the translation for your monitor. Hear each translation when it plays to the call, at your own headphone volume.
- Settings → Outgoing chooses push-to-talk or open mic, voice volumes and a lag limit.
- Settings → Hotkeys & sounds changes the default F8 push-to-talk and F9 Translate on/off keys or assigns Off,
  Cancel and Incoming hotkeys: select Assign or Change and, while the row shows Stop, press the key or combination,
  or a mouse's middle or side button (Mouse 4, Mouse 5), alone or with Ctrl, Alt, Shift or Win; the left and right
  buttons are never hotkeys. A key or button another hotkey already has is refused, with the reason under that row,
  which waits for another; Escape leaves the hotkey as it was. Hotkeys work while another program, such as a game,
  has the keyboard, unless that program runs as administrator, and a mouse button still does its usual job there.
- While Translating or a headphone test, the Cancel hotkey, Cancel speech on Session, or two quick taps of the
  push-to-talk key drop what you said that is still waiting or being voiced, and the mode stays as it was. Turn the
  taps off with Tap twice to cancel, under Push-to-talk in Settings → Hotkeys & sounds; Cancel and Cancel speech
  still work.
- Settings → Hotkeys & sounds' Sounds card sets how loud the short cues in your headphones play (Cue volume) and
  turns them off: Sound effects turns off every one, and three switches each turn off one group: the mode and cancel
  cues, the push-to-talk press outside Translating, and warnings and failures. The transcript still marks every
  failure. Play test sound in Audio and voice samples always play.
- Settings → Voices lets you listen to the voices and choose one for each language.
- Settings → General's Window card: Keep running when I close the window hides TranslationPortal to the notification
  area instead of quitting, so its hotkeys keep working. The first close on this PC asks in the window, showing what is
  still running, before hiding.
- Settings → General's On this PC card: Start with Windows starts TranslationPortal in the notification area when
  you sign in, unless Windows' Startup apps settings, Safe Mode or a policy stops it; also in the notification-area
  icon's menu. When TranslationPortal starts chooses whether outgoing starts Off or in Pass-through. Both stay on this
  PC and are in no export. If you move this folder, start TranslationPortal.exe once from its new place, and Start
  with Windows follows it there, unless the new path is too long for a Windows startup entry.
- In Profiles, Select switches profiles, Edit changes one, and each row's More actions button duplicates or deletes
  it. With Separate profile for Incoming turned on in Active profiles, choose each direction's profile in Active
  profiles, or use Use for Outgoing and Use for Incoming in a row's More actions menu for whichever direction it does
  not already govern.


Licence, notices and terms
--------------------------

TranslationPortal's own code is under the MIT licence in LICENSE.txt in this folder.

THIRD-PARTY-NOTICES.txt in this folder names every third-party component in this folder and every model
TranslationPortal downloads, with each one's licence. The licence texts it names are in this folder.

Some files in this folder are Microsoft's and NVIDIA's, which they let TranslationPortal include only for people who
agree to their terms: MICROSOFT-AND-NVIDIA-TERMS.txt names those files and sets out the terms. By installing,
extracting, starting or passing on TranslationPortal you agree to those terms for those files. They govern only those
files and add nothing to the MIT licence.


Update an existing copy
-----------------------

Your settings, profiles, Gemini key and downloaded models are in %LOCALAPPDATA%\TranslationPortal, not in this folder:
keep that folder, and a new version picks them up, whichever package either version came from.

If you installed TranslationPortal:

1. Quit TranslationPortal: close its window, or, while Keep running when I close the window is on in Settings →
   General, right-click its icon in the notification area and choose Quit TranslationPortal. Quit any copy you
   extracted from an archive too.
2. Open the new version's installer and choose Install. It replaces the installed version in the same place, and Start
   with Windows keeps starting it. If a copy of TranslationPortal is still running, the installer says to quit it and
   changes nothing. If the update fails or you cancel it, the version you had stays installed, unless the new one was
   already in place: that one then stays, and Installed apps may still list the old version beside it. Uninstall the
   old one there, answering No about your data, then turn Start with Windows back on if you use it.

If you extracted the archive:

1. Quit TranslationPortal, as above.
2. Extract the new archive into a new, empty folder beside this one, not inside it.
3. Delete this folder, then move the new folder to this folder's exact place and name. Do not copy the new files into
   this folder: files left from the old version can stop the new one from working. Start with Windows then keeps
   starting the new version, since it starts TranslationPortal.exe from the same place.
4. Start TranslationPortal.exe there.

Either way, check the version under About in Settings → General.


Remove TranslationPortal
------------------------

If you installed TranslationPortal: to keep your profiles and settings for another PC, use Export in Settings →
General first. Quit TranslationPortal, and any copy you extracted from an archive, then in Windows Settings → Apps →
Installed apps choose the ... button beside TranslationPortal, then Uninstall. While a copy runs, uninstalling says to
quit it and changes nothing. Uninstalling removes the installed files and the Start menu entry, Start with Windows if
it starts the installed copy, and both Windows Error Reporting entries described in step 5 below (a copy you keep
adds them again when it starts). It then asks whether to delete %LOCALAPPDATA%\TranslationPortal as well, which holds
the settings, profiles, Gemini key and downloaded models of every copy on your Windows account: No, the default, keeps
it. If you cancel uninstalling, or it fails, the files are put back, unless all of them had already gone. Either way
TranslationPortal stays listed there: uninstall it again, or open its installer to keep it. Data you chose to delete,
Start with Windows and the two Windows Error Reporting entries are not put back. If an uninstall finishes and
TranslationPortal is no longer listed there, but %LOCALAPPDATA%\Programs\TranslationPortal is still there, delete that
folder and TranslationPortal in the Start menu: an update from 0.1.0 that was cancelled at its very end can leave them.

If you extracted the archive:

1. In Settings → General, turn off Start with Windows, so Windows no longer tries to start it when you sign in.
2. To keep your profiles and settings, use Export in Settings → General. Quit TranslationPortal: close its window,
   or, while Keep running when I close the window is on in Settings → General, right-click its icon in the
   notification area and choose Quit TranslationPortal.
3. Delete this folder.
4. If no other copy of TranslationPortal stays on this PC, an installed one included, delete the folder
   %LOCALAPPDATA%\TranslationPortal (paste that into File Explorer's address bar). It holds the settings and profiles,
   the Gemini key, the downloaded models, and the window's own data of every copy.
5. When TranslationPortal starts, it asks Windows Error Reporting, for your Windows account, not to report crashes of
   TranslationPortal.exe, and, once it first tries to start the local models, of TranslationPortal.EngineHost.exe. To
   remove whichever of those entries it added, run this in PowerShell. It prints nothing when it is done:

   Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications' -Name 'TranslationPortal.exe','TranslationPortal.EngineHost.exe' -ErrorAction SilentlyContinue

VB-CABLE is VB-Audio's product: if you installed it only for TranslationPortal, remove it as its own page says.

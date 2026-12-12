TranslationPortal
=================

TranslationPortal lets you speak one language in a voice call while the call hears another, and optionally hear the
call translated into your own language in your headphones. You speak Japanese, for example, and your call app hears a
synthesized English voice saying what you said; when the incoming direction is on, your friend's English also plays in
your headphones in Japanese beside their own voice. It runs on 64-bit Windows 11 and works with any call app that lets
you choose its microphone, such as Discord.


Install first
-------------

VB-CABLE, VB-Audio's virtual audio device: https://vb-audio.com/Cable/

Install it as that page says. TranslationPortal plays its outgoing voice into VB-CABLE, and your call app records from
it as if it were a microphone. Nothing else needs to be installed: everything else TranslationPortal runs on is in
this folder, and TranslationPortal itself needs no administrator rights.


Start
-----

1. Extract the whole archive into a folder you can write to, such as one in your Documents folder, and keep the
   files and folders in it together.
2. Start TranslationPortal.exe from that folder. If Windows says it protected your PC from an unrecognized app,
   choose More info, then Run anyway.
3. The window opens on Session with both the outgoing and incoming directions off. Choose the virtual microphone line
   at the foot of the navigation rail to open Audio, which shows the call input name or where to get VB-CABLE if it
   is missing.

To start it next time without opening the folder, right-click TranslationPortal.exe and choose Pin to Start, or
Show more options, then Pin to taskbar. Starting TranslationPortal.exe again while it runs brings its window forward
instead of starting a second copy.


To make your first call
-----------------------

Until everything is ready, Session's empty transcript shows Set up your session with four rows, Engine, Microphone &
headphones, Profile and Virtual microphone, each opening the view that fixes it. Steps 1 to 4 follow those rows; the
list closes once all four are ready.

1. Engine. Engines lists the engines, Local engine under On this PC and Gemini under Cloud providers; choosing one in
   the list shows its detail beside it. In Local engine's detail, which shows the download size and reference
   hardware, choose Download models; the models then run on this PC. To use Gemini instead, choose Gemini in the list,
   enter a Google AI Studio API key in its detail and choose Check and save key. Saving the key selects Gemini if the
   selected Local engine is unready; otherwise choose Select at the top of Gemini's detail. Gemini sends your speech,
   and the call app's speech while Incoming or Listening is on, to Google.
   The engines differ in languages: every engine offers English, Japanese and Mandarin Chinese, and a cloud engine
   such as Gemini offers more. Each engine's detail lists the languages it offers, and Compare all, at the top of
   Engines, shows every engine side by side. A profile in a language the selected engine lacks stays saved; Session
   then names that language and the engine that offers it.
2. Microphone & headphones. In Audio, under On this PC, choose your microphone and headphones. Watch the level move
   as you speak, then choose Play test sound.
3. Profile. In Profiles, choose Create your first profile. Enter a Profile name, set your language and the call's
   language, add any context, and choose Save profile. Your first profile is selected automatically.
4. Virtual microphone and your call app. In Audio, under Your call app, choose your running call app. Then, in that
   call app's voice or audio settings:
   - choose the virtual microphone Audio names, "CABLE Output (VB-Audio Virtual Cable)" as VB-CABLE installs it,
     as the microphone (input device);
   - set it to transmit on voice activity, not its own push-to-talk, because a translation is voiced after you stop
     speaking;
   - keep your headphones as its speaker (output device).
   The card's last step switches to Pass-through so you can check that the call hears you; afterwards choose Off
   under Outgoing in the header.
5. Test in headphones. With outgoing Off, choose Test in headphones on Session's empty transcript, or turn on the
   Test in headphones switch at the top of the transcript. Hold F8, say a sentence and release it: you hear its
   translation in your headphones only, and the call hears nothing. The test stays on until you turn it off, leave
   Off, or your microphone, headphones, engine or profile stops being ready, and works without VB-CABLE.
6. Start translating. Press F9, the Translate on/off key, in any program, or choose Translating under Outgoing in
   the header. Hold F8 while speaking and release it to translate. Press F9 again for pass-through, where the call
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
- Your mic in the call and Hear the translation, on Session or in Settings → Outgoing, let the call hear your own
  voice beside the translation and let you hear the translation as the call does.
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
  it. With Use a separate profile for Incoming turned on, Select reads Use for Outgoing and More actions also offers
  Use for Incoming.


Third-party notices
-------------------

THIRD-PARTY-NOTICES.txt in this folder names every third-party component in this folder and every model
TranslationPortal downloads, with each one's licence. The licence texts it names are in this folder.


Remove TranslationPortal
------------------------

1. In Settings → General, turn off Start with Windows, so Windows no longer tries to start it when you sign in.
2. To keep your profiles and settings, use Export in Settings → General. Quit TranslationPortal: close its window,
   or, while Keep running when I close the window is on in Settings → General, right-click its icon in the
   notification area and choose Quit TranslationPortal.
3. Delete this folder.
4. Delete the folder %LOCALAPPDATA%\TranslationPortal (paste that into File Explorer's address bar). It holds your
   settings and profiles, your Gemini key, the downloaded models, and the window's own data.
5. When TranslationPortal starts, it asks Windows Error Reporting, for your Windows account, not to report crashes of
   TranslationPortal.exe, and, once it first tries to start the local models, of TranslationPortal.EngineHost.exe. To
   remove whichever of those entries it added, run this in PowerShell. It prints nothing when it is done:

   Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications' -Name 'TranslationPortal.exe','TranslationPortal.EngineHost.exe' -ErrorAction SilentlyContinue

VB-CABLE is VB-Audio's product: if you installed it only for TranslationPortal, remove it as its own page says.

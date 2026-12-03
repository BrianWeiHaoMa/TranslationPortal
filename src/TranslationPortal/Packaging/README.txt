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
3. The window opens on Session with both the outgoing and incoming directions off. Choose the virtual microphone tile at the foot
   of the navigation rail to open Audio. Audio shows the call input name or where to get VB-CABLE if it is missing.

Starting TranslationPortal.exe again while it runs brings its window forward instead of starting a second copy.


Set up
------

With outgoing Off and an empty transcript, Session shows Set up your session if anything still needs attention.
The Virtual microphone and Microphone & headphones rows open Audio. The Engine row opens Engines for a missing key
or models, or Profiles for unsupported languages. The Profile row opens Profiles. When all four are ready, the
list closes and Session shows the speaking instructions.

- In Audio, choose your microphone and headphones. Watch the level move as you speak, then choose Play test sound.
- In Engines, choose Download models on the Local engine card. The card shows the download size and reference
  hardware. The models run on this PC. To use Gemini, enter a Google AI Studio API key and choose Check and save key.
  Saving the key selects Gemini if the selected Local engine is unready. If Local is ready, choose Select on the
  Gemini card to switch. The header shows the selected engine and whether it is Local or Cloud. It also shows
  Not ready if the selected engine is unready. Gemini sends your speech and speech it captures from the call app
  when Incoming or Listening is on to Google.
- In Profiles, choose New profile. Enter a Profile name, set your language and the call's language, add any context,
  and choose Save profile. The first profile you create is selected automatically. To switch to another profile,
  choose Select, or Use for Outgoing if you have selected a separate incoming profile.
- In Settings, use Outgoing to choose push-to-talk or open mic, and set voice volumes or a lag limit if wanted.
- In Settings, use Incoming to choose your running call app so TranslationPortal can capture its speech while leaving
  its own sound unchanged. Set the incoming voice volume, speech-detection timing, and lag limit, and optionally
  turn on Listening.
- In Settings, use Hotkeys & sounds to change the default F8 push-to-talk and F9 pass-through keys or assign Off,
  Cancel, and Incoming hotkeys: select Assign or Change and press the key or combination while the row shows Stop.
  A key another hotkey already has is refused, with the reason under that row. Hotkeys work while another program,
  such as a game, has the keyboard, unless that program runs as administrator.
- In Settings, use Voices to listen to the voices and choose one for each language.

With outgoing Off, choose Test without a call on Session when the transcript is empty, or Test in headphones above
an existing transcript. The test needs your microphone, headphones, a ready engine, and a selected profile whose
languages the engine offers. You can run it without VB-CABLE. Speak one utterance as prompted to hear its translation
only in your headphones.


Point your call app at TranslationPortal
----------------------------------------

In your call app's voice or audio settings:

- choose the virtual microphone Audio names, "CABLE Output (VB-Audio Virtual Cable)" as VB-CABLE installs it,
  as the microphone (input device);
- set it to transmit on voice activity, not its own push-to-talk, because a translation is voiced after you stop
  speaking;
- keep your headphones as its speaker (output device).

Each time TranslationPortal starts, both the outgoing and incoming directions are off. Press F9, or choose Translating
on Session, to start outgoing translation, then hold F8 while speaking and release it to translate (in push-to-talk);
press F9 again for pass-through, where the call hears your own voice. Turn
Incoming on from the header or with the Incoming hotkey to hear the chosen call app's speech translated in your
headphones beside its unchanged sound. With Listening turned on in Incoming while Incoming is off, TranslationPortal
recognizes the chosen call app's speech after your first direction switch in a run, marks it Heard in the transcript
without voicing it, and includes it in the recent conversation so your replies keep context. When you close
TranslationPortal, a call app still set to CABLE Output hears nothing: set it back to your own microphone.


Third-party notices
-------------------

THIRD-PARTY-NOTICES.txt in this folder names every third-party component in this folder and every model
TranslationPortal downloads, with each one's licence. The licence texts it names are in this folder.


Remove TranslationPortal
------------------------

1. To keep your profiles and settings, use Export in Settings under General. Close TranslationPortal.
2. Delete this folder.
3. Delete the folder %LOCALAPPDATA%\TranslationPortal (paste that into File Explorer's address bar). It holds your
   settings and profiles, your Gemini key, the downloaded models, and the window's own data.
4. When TranslationPortal starts, it asks Windows Error Reporting, for your Windows account, not to report crashes of
   TranslationPortal.exe, and, once it first tries to start the local models, of TranslationPortal.EngineHost.exe. To
   remove whichever of those entries it added, run this in PowerShell. It prints nothing when it is done:

   Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications' -Name 'TranslationPortal.exe','TranslationPortal.EngineHost.exe' -ErrorAction SilentlyContinue

VB-CABLE is VB-Audio's product: if you installed it only for TranslationPortal, remove it as its own page says.

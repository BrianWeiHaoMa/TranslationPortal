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
3. The window opens on Session with both the outgoing and incoming directions off. It names the virtual microphone,
   "CABLE Output (VB-Audio Virtual Cable)", or says that no VB-CABLE was found and where to get it.

Starting TranslationPortal.exe again while it runs brings its window forward instead of starting a second copy.


Set up
------

- Audio Devices: choose your microphone and headphones. Watch the level move as you speak, and play the test sound.
- Engines: download the local models (the size and reference hardware are shown first; they run on this PC), or enter
  an API key from Google AI Studio to use Gemini (what you say, and what Gemini hears from the call app when Incoming
  or Listening is on, is then sent to Google).
- Profiles: create a profile with your language, the call's language, and a few words about the situation, and select
  it. One profile governs both directions unless you select a second profile for the incoming direction.
- Outgoing: choose push-to-talk or open mic, and set voice volumes or a lag limit if wanted.
- Incoming: choose your running call app so TranslationPortal can capture its speech while leaving its own sound
  unchanged, set the incoming voice volume, speech-detection timing, and lag limit, and optionally turn on Listening.
- Hotkeys & sounds: push-to-talk is F8 and pass-through is F9 until you change them; Off, Cancel, and Incoming hotkeys
  can also be assigned. They work while another program, such as a game, has the keyboard, unless that program runs as
  administrator.
- Voices: listen to the voices and choose one for each language.

With the outgoing direction off, Test in headphones on Session lets you hear a translation in your own headphones
before anyone else does.


Point your call app at TranslationPortal
----------------------------------------

In your call app's voice or audio settings:

- choose the virtual microphone Session names, "CABLE Output (VB-Audio Virtual Cable)" as VB-CABLE installs it,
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

1. Close TranslationPortal.
2. Delete this folder.
3. Delete the folder %LOCALAPPDATA%\TranslationPortal (paste that into File Explorer's address bar). It holds your
   settings and profiles, your Gemini key, the downloaded models, and the window's own data. To keep your profiles
   and settings, first use Export on General.
4. When TranslationPortal starts, it asks Windows Error Reporting, for your Windows account, not to report crashes of
   TranslationPortal.exe, and, once it first tries to start the local models, of TranslationPortal.EngineHost.exe. To
   remove whichever of those entries it added, run this in PowerShell. It prints nothing when it is done:

   Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications' -Name 'TranslationPortal.exe','TranslationPortal.EngineHost.exe' -ErrorAction SilentlyContinue

VB-CABLE is VB-Audio's product: if you installed it only for TranslationPortal, remove it as its own page says.

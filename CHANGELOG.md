# Changelog

What changed in each release of TranslationPortal, newest first, in the
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) shape. A release renames `Unreleased` to its version and date
and starts a new, empty `Unreleased` above it.

## [Unreleased]

### Added

- Match my volume, beside Translated voice in Settings → Outgoing and after a spoken headphone test in Session: say one
  sentence in your headphones and get a level for the translated voice that sits with your own, to preview, apply and
  undo.

### Fixed

- The local engine no longer invents a phrase, such as "Thanks for watching!", for a recording that holds only room
  noise, hiss or a cough: nothing is voiced and Session says "No speech heard". Quiet speech is still recognized.
- Uninstalling or updating, TranslationPortal's own messages, to quit it first and whether to delete your data, open in
  front of the installer's window instead of behind it. The installed version shows them, so updating from 0.1.0 can still
  open its message behind.
- An uninstall that is cancelled or fails partway puts TranslationPortal's files back, unless all of them had already
  gone, and leaves it listed in Installed apps, where you can uninstall it again. Before, its files stayed but it left
  the list, and uninstalling or installing it again asked for administrator rights. An update that fails partway did the
  same and now keeps the version you had, 0.1.0 included, unless the new version was already in place. Uninstalling 0.1.0
  itself still has the fault: update it first.

## [0.1.0] - 2026-12-17

The first release.

### Added

- Speak your language in any Windows voice call and the call hears a synthesized voice in theirs, through VB-CABLE's
  virtual microphone: push-to-talk or open mic, Pass-through for your own voice, cancel, and typing a line to speak.
- Hear the call translated into your language in your headphones beside its own sound, with one call app chosen.
- A local engine that runs on your PC and works offline once its models are downloaded: English, Japanese, Mandarin
  Chinese and Spanish, with a Standard and a High quality model set, on an NVIDIA graphics card or the processor.
- Google's Gemini as a cloud engine with your own API key: 18 languages and an optional voice style.
- Profiles with your language, the call's language, a context, names and terms, and a voice style, and an optional
  separate profile for what you hear.
- A transcript of the current run showing what was heard, what was voiced and how late, with copy and replay;
  conversation memory so translations follow the conversation.
- A headphone test that only you hear, hotkeys on keys or mouse buttons that work in games, sounds for every switch,
  light and dark themes, start with Windows, and keeping running in the notification area.
- Export and import of profiles and settings between PCs.
- A per-user `.msi` installer and a portable `.zip`, each carrying TranslationPortal's MIT licence, the third-party
  notices, and Microsoft's and NVIDIA's terms for their runtime files.

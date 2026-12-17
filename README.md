# TranslationPortal

Speak your own language in any voice call while the call hears theirs. **TranslationPortal** is a Windows 11 app that
sits between your microphone and a call app such as Discord or WeChat: you say 「右に敵が二人いる」 and your friends
hear a synthesized voice say "Two enemies on the right". Turn on Incoming and you also hear them in your language, in
your headphones, beside their own voices.

It works with any call app that lets you choose its microphone, through a virtual microphone, and its transcript
shows every translation and whether it was voiced, cut short or not voiced.

<img src="docs/screenshots/session.png" width="840" alt="TranslationPortal's Session view during an example call: Outgoing is Translating and Incoming is On for Discord. The transcript shows Japanese said by the user voiced in English, and English from the call voiced in Japanese, each with its delay of about two to three seconds.">

## Install

Download one package from the [latest release](https://github.com/BrianWeiHaoMa/TranslationPortal/releases/latest)
(Windows 11, 64-bit). Both hold the same files.

- **`TranslationPortal-<version>-win-x64.msi`**: recommended. Installs for your Windows account only, with no
  administrator rights, and adds TranslationPortal to the Start menu.
- **`TranslationPortal-<version>-win-x64.zip`**: portable, nothing to install. Extract the whole archive into a folder
  you can write to and start `TranslationPortal.exe`.

Either way your settings, profiles, key and downloaded models are kept in `%LOCALAPPDATA%\TranslationPortal`.

> **Windows warnings:** TranslationPortal is not code-signed. If Windows says it protected your PC from an
> unrecognized app, choose **More info**, then **Run anyway**; if it says the publisher could not be verified, choose
> **Run**.

Then install **[VB-CABLE](https://vb-audio.com/Cable/)**, VB-Audio's virtual audio device, as its page says: its setup
needs administrator rights and a restart. It is a separate download: TranslationPortal plays its translations into it,
and your call app records from it as a microphone. Without it, no call hears a translation; the headphone test still
works.

Each package carries Microsoft's and NVIDIA's terms for their runtime files in
[`MICROSOFT-AND-NVIDIA-TERMS.txt`](src/TranslationPortal/Notices/MICROSOFT-AND-NVIDIA-TERMS.txt): installing,
extracting, starting or passing on TranslationPortal accepts them for those files.

## Your first call

1. Start TranslationPortal. Until everything is ready, **Session** lists four rows under **Set up your session**:
   Engine, Microphone & headphones, Profile and Virtual microphone.
2. **Engine:** for the free local engine, choose **Download Standard** or **Download High quality**, as the button
   names the model set recommended for this PC; or set up Gemini with your own Google AI Studio API key (see
   [Engines](#engines)).
3. **Microphone & headphones:** choose **Use Windows defaults**, or pick them in **Audio**.
4. **Profile:** in **Profiles**, choose **Create your first profile**: your language, the call's language, and a
   context that tells the translator who you are talking to and how you speak.
5. **Try it privately:** choose **Test in headphones**, hold **F8**, say a sentence and let go. Only you hear the
   translation.
6. **Your call app:** with it running, choose it in **Audio** under **Your call app**, which Incoming needs. In its
   own voice settings, choose `CABLE Output (VB-Audio Virtual Cable)` as the microphone (input device), set it to
   transmit on **voice activity**, not its own push-to-talk, because the translation is voiced after you stop speaking,
   and keep your **headphones** as its output: your microphone must not hear the translations.
7. **Translate:** turn the headphone test off, then choose **Start translating** (**Start call · Translating +
   Incoming** once Incoming can start too) or press **F9**, and hold **F8** while you speak. **F9** again switches to
   Pass-through, where the call hears your own voice.

When you quit TranslationPortal, a call app still set to CABLE Output hears nothing: set it back to your own
microphone, or leave TranslationPortal running in Pass-through. The full guide is `README.txt` in either package.

| Profiles: languages and a context | Engines: local or cloud |
|---|---|
| <img src="docs/screenshots/profiles.png" width="410" alt="The Edit profile dialog for the profile Apex – Japanese: your language Japanese, the call's language English, and a context saying the user is playing Apex Legends, speaks casual Japanese, and that their friend ミカ is called Captain M in English."> | <img src="docs/screenshots/engines.png" width="410" alt="The Engines view: the local engine is selected and not yet downloaded, offering English, Japanese, Mandarin Chinese and Spanish, with model sets Standard at 2.1 GB and High quality at 5.2 GB, recommended for this PC's 16 GB graphics card, and the reference hardware shown above Download High quality. Gemini is listed under Cloud providers with no key and 18 languages."> |

## Engines

| | Local engine | Gemini |
|---|---|---|
| Languages | English, Japanese, Mandarin Chinese, Spanish | 18, those four included |
| Speech and text | Stay on this PC once the models are downloaded, and work offline | Your speech and the call's, their text, your profile's context and voice style, and the recent conversation go to Google under your own API key; Google keeps them as its terms say |
| Cost | Free | Google's charges for your key, if any |
| Needs | A 2.1 GB (Standard) or 5.2 GB (High quality) download; an NVIDIA graphics card is fastest, and without one the models run on the processor, more slowly | An API key from Google AI Studio |

## Good to know

- **Seconds behind.** A translation is voiced after you stop speaking. On a model set's reference hardware, shown
  before you download it (High quality: a GeForce RTX 4080 16 GB, a Ryzen 9 9950X3D and 96 GB of memory; Standard: an
  8 GB NVIDIA card such as a GeForce RTX 4060, an 8-core processor and 16 GB of memory, each with NVIDIA's display
  driver), with the local engine on Automatic, default settings, nothing else started but TranslationPortal and one call
  app, and nothing else being translated, a spoken sentence of up to 10 seconds starts being voiced within 4 seconds of
  its end. Other PCs, the processor, a busy game, or Gemini can be slower.
- **Nothing kept.** TranslationPortal writes no audio, text or translation to a file; the transcript lasts for the
  current run. There is no account and no telemetry.
- **Mistakes happen.** Recognition and translation can be wrong; the transcript shows what was voiced.
- **Updates are manual.** Quit TranslationPortal, then install a newer `.msi` over the old one, or replace the
  extracted folder as `README.txt` says. Your settings and models stay.
- **Uninstalling** from Windows Settings → Apps → Installed apps asks whether to delete
  `%LOCALAPPDATA%\TranslationPortal` too; keeping it is the default.

## Build from source

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 11 x64:

```powershell
git clone https://github.com/BrianWeiHaoMa/TranslationPortal.git
cd TranslationPortal
dotnet build
.\src\TranslationPortal\bin\Debug\net10.0-windows\win-x64\TranslationPortal.exe
```

A plain clone builds without Microsoft's and NVIDIA's runtime files: the app then needs the Microsoft Visual C++
Redistributable (x64) installed in Windows, and runs the local models on the processor only. `dotnet test` runs the checks in
about 11 minutes; the checks of the app folder's runtime files fail without the two folders below.

The release packages need both folders, which
[`TranslationPortal.csproj`](src/TranslationPortal/TranslationPortal.csproj) pins by version and hash: the x64
`Microsoft.VC143.CRT` folder of the Visual C++ 14.44.35211 redistributable from a licensed Visual Studio 2022, with its
sibling `Microsoft.VC143.OpenMP`, and a folder holding NVIDIA's two CUDA 12.9 archives, extracted. This writes
`TranslationPortal-<version>-win-x64.msi` and `.zip` to `src/TranslationPortal/bin/Release/`:

```powershell
dotnet publish src/TranslationPortal -c Release --self-contained true "-p:VisualCppRuntimeDirectory=<CRT folder>" "-p:CudaRuntimeDirectory=<CUDA folder>"
```

## More

- [`PRODUCT_SPECIFICATION.md`](PRODUCT_SPECIFICATION.md): everything TranslationPortal does and promises.
- [`TECHNICAL_SPECIFICATION.md`](TECHNICAL_SPECIFICATION.md): how it works.
- [`CHANGELOG.md`](CHANGELOG.md): what changed in each release.

## Licence

MIT: see [`LICENSE`](LICENSE). The third-party components TranslationPortal ships and the models it downloads keep their
own licences, listed in `THIRD-PARTY-NOTICES.txt` in every package; [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)
says where to find them here. VB-CABLE is VB-Audio's product and is not included.

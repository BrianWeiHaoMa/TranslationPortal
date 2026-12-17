# Third-party notices

TranslationPortal's own code is under the MIT licence in [`LICENSE`](LICENSE). The third-party components it is built
with and ships keep their own licences, and this file says where to find them.

## In every build

Every TranslationPortal folder that `dotnet build` or `dotnet publish` makes, and every package made from one, carries
`THIRD-PARTY-NOTICES.txt`. It names every third-party file in the folder and every model the app downloads, with each
one's licence and the files beside it that hold the licence texts and notices. The build assembles it from the
`notices-index*.txt` files in [`src/TranslationPortal/Notices/`](src/TranslationPortal/Notices/); they are the one list
of components, and this file does not repeat it.

The build copies each licence text from the package that ships it, or from where this repository keeps it because its
package ships none:

- [`src/TranslationPortal/Notices/`](src/TranslationPortal/Notices/)
- [`src/TranslationPortal/Directions/SpeechDetector/`](src/TranslationPortal/Directions/SpeechDetector/)
- [`src/TranslationPortal.EngineHost/`](src/TranslationPortal.EngineHost/)

## Terms for Microsoft's and NVIDIA's files

A published folder, and every package made from one, also carries Microsoft's Visual C++ runtime, two files of
Microsoft's .NET runtime and NVIDIA's CUDA libraries, whose licences let them be passed on only to people who agree to
terms protecting them; `dotnet build` copies the first and the last only where it finds them, and the .NET files never.
[`MICROSOFT-AND-NVIDIA-TERMS.txt`](src/TranslationPortal/Notices/MICROSOFT-AND-NVIDIA-TERMS.txt) names those files and
sets out those terms. It governs only those files and adds nothing to the MIT licence.

## Third-party files in this repository

- [`src/TranslationPortal.EngineHost/Misaki/`](src/TranslationPortal.EngineHost/Misaki/): source copied from MisakiSharp,
  with its licence, its notice and the licences of the sources its code and tables derive from. The head of each copied
  file says what changed.
- [`src/TranslationPortal/Directions/SpeechDetector/`](src/TranslationPortal/Directions/SpeechDetector/): the Silero VAD
  model, with its licence.
- [`tests/TranslationPortal.Tests/Support/EngineHostFiles/`](tests/TranslationPortal.Tests/Support/EngineHostFiles/):
  two small models that only the checks use, each with its licence beside it.

global using GeminiKeyChange = TranslationPortal.Engines.CloudKeyChange;
global using GeminiKeyCheckResult = TranslationPortal.Engines.CloudKeyCheckResult;
global using GeminiKeyEntryResult = TranslationPortal.Engines.CloudKeyEntryResult;
global using GeminiKeyStatus = TranslationPortal.Engines.CloudKeyStatus;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

// The key's types are every provider's now; the Gemini names above stay for the checks and the tools built on Support.

/// <summary>Gemini's key owner as the app opens it over a data folder, optionally with the provider's replies supplied by the check.</summary>
internal static class GeminiKeys
{
    public static CloudKeys Open(string folder) => CloudKeys.Open(folder, GeminiProvider.Keys);

    public static CloudKeys Open(string folder, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        CloudKeys.Open(folder, GeminiProvider.Keys, send);
}

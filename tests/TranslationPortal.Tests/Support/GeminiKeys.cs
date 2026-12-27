global using GeminiKeyChange = TranslationPortal.Engines.CloudKeyChange;
global using GeminiKeyCheckResult = TranslationPortal.Engines.CloudKeyCheckResult;
global using GeminiKeyEntryResult = TranslationPortal.Engines.CloudKeyEntryResult;
global using GeminiKeyStatus = TranslationPortal.Engines.CloudKeyStatus;
using TranslationPortal.Engines;
using System.Security.Cryptography;

namespace TranslationPortal.Tests.Support;

// The key's types are every provider's now; the Gemini names above stay for the checks and the tools built on Support.

/// <summary>Gemini's key owner as the app opens it over a data folder, optionally with the provider's replies supplied by the check.</summary>
internal static class GeminiKeys
{
    public static CloudKeys Open(string folder) => CloudKeys.Open(folder, GeminiProvider.Keys);

    public static CloudKeys Open(string folder, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        CloudKeys.Open(folder, GeminiProvider.Keys, send);
}

/// <summary>Only the Windows protection boundary is replaced. File operations and payload validation stay real.</summary>
internal sealed class KeyProtection : ICloudKeyProtection
{
    public bool Fails { get; set; } = true;
    public int Reads { get; private set; }
    public byte[] Protect(byte[] plaintext) => Fails ? throw new CryptographicException() : [0xA5, plaintext[1]];

    public byte[] Unprotect(byte[] protectedKey)
    {
        Reads++;
        if (Fails)
        {
            throw new CryptographicException();
        }

        return protectedKey is [0xA5, var mark] ? [1, mark, .. "synthetic-recovered-1234"u8] : [0];
    }
}

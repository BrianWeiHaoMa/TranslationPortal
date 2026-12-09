using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

[assembly: InternalsVisibleTo("TranslationPortal.Tests")]

namespace TranslationPortal.Engines;

/// <summary>The stored-key information that can be shown in the window.</summary>
public readonly record struct GeminiKeyStatus(bool IsStored, bool IsChecked, string? LastFour)
{
    internal static GeminiKeyStatus Saved(string key, bool isChecked) =>
        new(true, isChecked, key.Length > 4 ? key[^4..] : null);
}

public enum GeminiKeyCheckResult
{
    InvalidEntry,
    Accepted,
    Unchecked,
    Rejected,
}

public enum GeminiKeyChange
{
    Unchanged,
    Saved,
    SaveFailed,
    Removed,
    RemovalFailed,
}

/// <summary>The provider verdict and the result of applying it to the saved key.</summary>
public readonly record struct GeminiKeyEntryResult(GeminiKeyCheckResult Check, GeminiKeyChange Change);

/// <summary>Owns the Gemini key and its check mark. The app opens one owner for its data folder.</summary>
public sealed class GeminiKeys
{
    private const byte FormatVersion = 1;
    private const int KeyOffset = 2;
    private readonly GeminiKeyFile file;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send;
    private readonly SemaphoreSlim changes = new(1);
    private StoredKey? current;

    private GeminiKeys(string folder, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        file = new GeminiKeyFile(folder);
        this.send = send;

        try
        {
            if (file.Read() is { } protectedKey)
            {
                current = Unprotect(protectedKey);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new IOException("The saved Gemini key could not be opened.");
        }
    }

    public static GeminiKeys Open(string folder) => Open(folder, null);

    // Offline checks inspect the unsent request and supply only the provider's reply.
    internal static GeminiKeys Open(string folder, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send) =>
        new(Path.GetFullPath(folder), send);

    public GeminiKeyStatus Status => Volatile.Read(ref current)?.Status ?? default;

    // Publish inline so listeners can observe this transition before another key change begins.
    internal event Action? PresenceChanged;

    /// <summary>Sends an authorized operation using the saved key, or returns null when none is stored.</summary>
    internal async Task<HttpResponseMessage?> SendAsync(
        HttpMethod method, string resource, Func<HttpContent> createContent, CancellationToken cancel)
    {
        if (Volatile.Read(ref current) is not { } key)
        {
            return null;
        }

        using var request = GeminiTransport.CreateRequest(method, resource, key.Value);
        request.Content = createContent();
        var response = await GeminiTransport.SendAsync(request, cancel, send).ConfigureAwait(false);
        response.RequestMessage = null;
        return response;
    }

    public async Task<GeminiKeyEntryResult> EnterAsync(string candidate)
    {
        if (!IsHeaderValue(candidate))
        {
            return new(GeminiKeyCheckResult.InvalidEntry, GeminiKeyChange.Unchanged);
        }

        // A removal requested during a check must also remove what that check saves.
        await changes.WaitAsync().ConfigureAwait(false);
        try
        {
            var check = await GeminiKeyCheck.CheckAsync(candidate, send).ConfigureAwait(false);
            if (check == GeminiKeyCheckResult.Rejected)
            {
                // Re-entering the same key can establish that the saved credential is invalid.
                var change = GeminiKeyChange.Unchanged;
                if (current?.Value == candidate)
                {
                    change = TryRemove() ? GeminiKeyChange.Removed : GeminiKeyChange.RemovalFailed;
                }

                return new(check, change);
            }

            var next = new StoredKey(candidate, check == GeminiKeyCheckResult.Accepted);
            if (!TryReplace(next))
            {
                return new(check, GeminiKeyChange.SaveFailed);
            }

            Publish(next);
            return new(check, GeminiKeyChange.Saved);
        }
        finally
        {
            changes.Release();
        }
    }

    /// <summary>
    /// Checks the stored unchecked key with the provider again, sending nothing of any utterance (G3). Acceptance marks
    /// it checked; any other answer, a rejection included, keeps it stored and unchecked, because only the user removes a
    /// stored key. Null when no unchecked key is stored.
    /// </summary>
    public async Task<GeminiKeyEntryResult?> RecheckAsync()
    {
        await changes.WaitAsync().ConfigureAwait(false);
        try
        {
            if (current is not { Status.IsChecked: false } stored)
            {
                return null;
            }

            var check = await GeminiKeyCheck.CheckAsync(stored.Value, send).ConfigureAwait(false);
            if (check != GeminiKeyCheckResult.Accepted)
            {
                return new(check, GeminiKeyChange.Unchanged);
            }

            var next = new StoredKey(stored.Value, isChecked: true);
            if (!TryReplace(next))
            {
                return new(check, GeminiKeyChange.SaveFailed);
            }

            Publish(next);
            return new(check, GeminiKeyChange.Saved);
        }
        finally
        {
            changes.Release();
        }
    }

    public async Task<bool> RemoveAsync()
    {
        await changes.WaitAsync().ConfigureAwait(false);
        try
        {
            return TryRemove();
        }
        finally
        {
            changes.Release();
        }
    }

    private bool TryRemove()
    {
        if (!file.TryRemove())
        {
            return false;
        }

        Publish(null);
        return true;
    }

    private void Publish(StoredKey? key)
    {
        var presenceChanged = (current is null) != (key is null);
        Volatile.Write(ref current, key);
        if (presenceChanged)
        {
            PresenceChanged?.Invoke();
        }
    }

    private bool TryReplace(StoredKey next)
    {
        try
        {
            return file.TryReplace(Protect(next));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static StoredKey Unprotect(byte[] protectedKey)
    {
        var plaintext = ProtectedData.Unprotect(protectedKey, null, DataProtectionScope.CurrentUser);
        try
        {
            if (plaintext.Length <= KeyOffset || plaintext[0] != FormatVersion || plaintext[1] > 1)
            {
                throw new IOException("The saved Gemini key has an invalid format.");
            }

            var key = Encoding.UTF8.GetString(plaintext.AsSpan(KeyOffset));
            if (!IsHeaderValue(key))
            {
                throw new IOException("The saved Gemini key has an invalid format.");
            }

            return new StoredKey(key, plaintext[1] == 1);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] Protect(StoredKey key)
    {
        var plaintext = new byte[KeyOffset + key.Value.Length];
        try
        {
            plaintext[0] = FormatVersion;
            plaintext[1] = key.Status.IsChecked ? (byte)1 : (byte)0;
            Encoding.UTF8.GetBytes(key.Value.AsSpan(), plaintext.AsSpan(KeyOffset));
            return ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static bool IsHeaderValue(string key) => key.Length > 0 && key.All(c => c is >= '!' and <= '~');

    private sealed class StoredKey(string value, bool isChecked)
    {
        public string Value { get; } = value;
        public GeminiKeyStatus Status { get; } = GeminiKeyStatus.Saved(value, isChecked);
    }
}

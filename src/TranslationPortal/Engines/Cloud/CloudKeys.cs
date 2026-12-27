using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

[assembly: InternalsVisibleTo("TranslationPortal.Tests")]

namespace TranslationPortal.Engines;

/// <summary>The stored-key information that can be shown in the window.</summary>
public readonly record struct CloudKeyStatus(bool IsStored, bool IsChecked, string? LastFour)
{
    internal bool IsUnreadable { get; init; }

    internal static CloudKeyStatus Saved(string key, bool isChecked) =>
        new(true, isChecked, key.Length > 4 ? key[^4..] : null);
}

public enum CloudKeyCheckResult
{
    InvalidEntry,
    Accepted,
    Unchecked,
    Rejected,
}

public enum CloudKeyChange
{
    Unchanged,
    Saved,
    SaveFailed,
    Removed,
    RemovalFailed,
}

/// <summary>The provider verdict and the result of applying it to the saved key.</summary>
public readonly record struct CloudKeyEntryResult(CloudKeyCheckResult Check, CloudKeyChange Change);

/// <summary>
/// Owns one cloud provider's key and its check mark: protection for the Windows user, the key file, entering, checking
/// again, removing, and sending with the stored key, for every provider alike. The app opens one owner per registered
/// provider over its data folder; each keeps only its own provider's file and sends only to its provider.
/// </summary>
public sealed class CloudKeys
{
    private const byte FormatVersion = 1;
    private const int KeyOffset = 2;
    private readonly CloudProvider provider;
    private readonly CloudKeyFile file;
    private readonly ICloudKeyProtection protection;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send;
    private readonly SemaphoreSlim changes = new(1);
    private StoredKey? current;

    private CloudKeys(string folder, CloudProvider provider, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send,
        ICloudKeyProtection? protection)
    {
        this.provider = provider;
        file = new CloudKeyFile(folder, provider);
        this.protection = protection ?? new WindowsKeyProtection();
        this.send = send;
        current = ReadKey(starting: true);
    }

    private StoredKey? ReadKey(bool starting)
    {
        try
        {
            var bytes = starting ? file.Read() : file.ReadCommitted();
            return bytes is null ? null : Unprotect(bytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return StoredKey.Unreadable;
        }
    }

    public static CloudKeys Open(string folder, CloudProvider provider) => Open(folder, provider, null);

    // Offline checks inspect the unsent request and supply only the provider's reply.
    internal static CloudKeys Open(
        string folder, CloudProvider provider, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send,
        ICloudKeyProtection? protection = null) =>
        new(Path.GetFullPath(folder), provider, send, protection);

    public CloudKeyStatus Status => Volatile.Read(ref current)?.Status ?? default;

    /// <summary>Whether this owner keeps <paramref name="provider"/>'s key, and so sends only to its destination.</summary>
    internal bool IsFor(CloudProvider provider) => ReferenceEquals(this.provider, provider);

    // Publish inline so listeners can observe this transition before another key change begins.
    internal event Action? PresenceChanged;

    /// <summary>Sends an authorized operation using the saved key, or returns null when none is stored.</summary>
    internal async Task<HttpResponseMessage?> SendAsync(
        HttpMethod method, string resource, Func<HttpContent> createContent, CancellationToken cancel)
    {
        if (Volatile.Read(ref current)?.Value is not { } key)
        {
            return null;
        }

        // The request is made and sent for this owner's own provider: a key reaches no other destination (G3).
        using var request = CloudTransport.CreateRequest(provider, method, resource, key);
        request.Content = createContent();
        var response = await CloudTransport.SendAsync(provider, request, cancel, send).ConfigureAwait(false);
        response.RequestMessage = null;
        return response;
    }

    internal async Task<bool> RetryReadAsync()
    {
        await changes.WaitAsync().ConfigureAwait(false);
        try
        {
            // Even a transient absence must not turn a failed read into permission to overwrite a saved key.
            if (!Status.IsUnreadable || ReadKey(starting: false) is not { Status.IsStored: true } restored)
            {
                return false;
            }

            Publish(restored);
            return true;
        }
        finally
        {
            changes.Release();
        }
    }

    public Task<CloudKeyEntryResult> EnterAsync(string candidate) => EnterAsync(candidate, replaceUnreadable: false);

    internal async Task<CloudKeyEntryResult> EnterAsync(string candidate, bool replaceUnreadable)
    {
        if (!IsHeaderValue(candidate))
        {
            return new(CloudKeyCheckResult.InvalidEntry, CloudKeyChange.Unchanged);
        }

        // A removal requested during a check must also remove what that check saves.
        await changes.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Status.IsUnreadable != replaceUnreadable)
            {
                return new(CloudKeyCheckResult.InvalidEntry, CloudKeyChange.Unchanged);
            }

            var check = await CloudKeyCheck.CheckAsync(provider, candidate, send).ConfigureAwait(false);
            if (check == CloudKeyCheckResult.Rejected)
            {
                // Re-entering the same key can establish that the saved credential is invalid.
                var change = CloudKeyChange.Unchanged;
                if (current?.Value == candidate)
                {
                    change = TryRemove() ? CloudKeyChange.Removed : CloudKeyChange.RemovalFailed;
                }

                return new(check, change);
            }

            var next = new StoredKey(candidate, check == CloudKeyCheckResult.Accepted);
            if (!TryReplace(next))
            {
                return new(check, CloudKeyChange.SaveFailed);
            }

            Publish(next);
            return new(check, CloudKeyChange.Saved);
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
    public async Task<CloudKeyEntryResult?> RecheckAsync()
    {
        await changes.WaitAsync().ConfigureAwait(false);
        try
        {
            if (current is not { Value: { } value, Status.IsChecked: false })
            {
                return null;
            }

            var check = await CloudKeyCheck.CheckAsync(provider, value, send).ConfigureAwait(false);
            if (check != CloudKeyCheckResult.Accepted)
            {
                return new(check, CloudKeyChange.Unchanged);
            }

            var next = new StoredKey(value, isChecked: true);
            if (!TryReplace(next))
            {
                return new(check, CloudKeyChange.SaveFailed);
            }

            Publish(next);
            return new(check, CloudKeyChange.Saved);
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
        var presenceChanged = (current is null) != (key is null) || Status.IsUnreadable;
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

    private StoredKey Unprotect(byte[] protectedKey)
    {
        var plaintext = protection.Unprotect(protectedKey);
        try
        {
            if (plaintext.Length <= KeyOffset || plaintext[0] != FormatVersion || plaintext[1] > 1)
            {
                throw new IOException($"The saved {provider.Label} key has an invalid format.");
            }

            var key = Encoding.UTF8.GetString(plaintext.AsSpan(KeyOffset));
            if (!IsHeaderValue(key))
            {
                throw new IOException($"The saved {provider.Label} key has an invalid format.");
            }

            return new StoredKey(key, plaintext[1] == 1);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private byte[] Protect(StoredKey key)
    {
        var value = key.Value ?? throw new InvalidOperationException();
        var plaintext = new byte[KeyOffset + value.Length];
        try
        {
            plaintext[0] = FormatVersion;
            plaintext[1] = key.Status.IsChecked ? (byte)1 : (byte)0;
            Encoding.UTF8.GetBytes(value.AsSpan(), plaintext.AsSpan(KeyOffset));
            return protection.Protect(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static bool IsHeaderValue(string key) => key.Length > 0 && key.All(c => c is >= '!' and <= '~');

    private sealed class StoredKey(string? value, bool isChecked)
    {
        internal static readonly StoredKey Unreadable = new(null, false);
        public string? Value { get; } = value;
        public CloudKeyStatus Status { get; } = value is null
            ? new() { IsUnreadable = true }
            : CloudKeyStatus.Saved(value, isChecked);
    }
}

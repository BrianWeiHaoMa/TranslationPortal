namespace TranslationPortal.Engines;

/// <summary>The window's operations on a cloud provider's key, offered by the engine that uses the key.</summary>
internal interface ICloudKeyControls
{
    CloudKeyStatus KeyStatus { get; }
    Task<CloudKeyEntryResult> EnterKeyAsync(string candidate, bool replaceUnreadable);
    Task<bool> RetryReadAsync();
    Task<bool> RemoveKeyAsync();

    /// <summary>Checks the stored unchecked key again without ever removing it; null when no unchecked key is stored.</summary>
    Task<CloudKeyEntryResult?> RecheckKeyAsync();
}

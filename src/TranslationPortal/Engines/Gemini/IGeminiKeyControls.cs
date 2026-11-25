namespace TranslationPortal.Engines;

/// <summary>The window's Gemini credential operations, offered by the engine that uses the credential.</summary>
internal interface IGeminiKeyControls
{
    GeminiKeyStatus KeyStatus { get; }
    Task<GeminiKeyEntryResult> EnterKeyAsync(string candidate);
    Task<bool> RemoveKeyAsync();
}

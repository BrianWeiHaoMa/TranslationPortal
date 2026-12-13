namespace TranslationPortal.Engines;

/// <summary>
/// An engine whose loaded models can lag a choice made for its next load (TECHNICAL_SPECIFICATION T2): Directions,
/// which alone knows when no utterance or sample needs the engine, decides when to reload it or let it go.
/// </summary>
internal interface IEngineReloads
{
    /// <summary>Whether the loaded models are another model set's than the one chosen, which a reload between utterances brings in.</summary>
    bool SetSwitchPending { get; }

    /// <summary>Whether anything chosen for the next load (model set, processing preference, a graphics-card attempt) differs from what is loaded.</summary>
    bool ReloadPending { get; }

    /// <summary>Ends the loaded models once what they hold has answered and starts loading the chosen set at once.</summary>
    void Reload();

    /// <summary>Raised, on any thread, after either pending state may have changed.</summary>
    event Action? ReloadsChanged;
}

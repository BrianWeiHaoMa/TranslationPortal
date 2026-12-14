namespace TranslationPortal.Engines;

/// <summary>
/// What the host says of one engine, kept in the engine's own directory and read wherever the host names or words it
/// (G1, G21): words and facts only, never a control or a key.
/// </summary>
/// <param name="Label">What the window calls the engine.</param>
/// <param name="SentenceSubject">The engine named at the start of a sentence, as Voices says it.</param>
/// <param name="About">What the engine is and where what is said goes, as its detail in Engines opens.</param>
/// <param name="NotReady">That the engine is not ready, and why (G21).</param>
/// <param name="ReadiedBy">What the user does to ready it (G21).</param>
/// <param name="SelectRefused">The refusal to select it while it is not ready (G21).</param>
/// <param name="Rows">What the Engines view says of it at a glance.</param>
/// <param name="Provider">For a cloud engine, its provider; null for the engine that runs on this PC (G1).</param>
/// <param name="VoiceDetails">
/// What Voices says under a voice's name, by the engine's own name for the voice; null where the engine describes none.
/// </param>
public sealed record EngineDescription(
    string Label, string SentenceSubject, string About, string NotReady, string ReadiedBy, string SelectRefused, EngineRows Rows, ProviderDescription? Provider,
    IReadOnlyDictionary<string, string>? VoiceDetails = null)
{
    /// <summary>Whether the engine runs on this PC rather than at a provider (G1).</summary>
    public bool RunsOnThisPc => Provider is null;
}

/// <summary>What the host says of a cloud engine's provider (G3).</summary>
/// <param name="Maker">Who makes the provider's service.</param>
/// <param name="KeySource">Where the user gets the provider's API key.</param>
/// <param name="RejectedKeyHelp">How the user replaces a key the provider rejected.</param>
/// <param name="KeyHowTo">How the user gets a key at <paramref name="KeySource"/>, beside its field.</param>
/// <param name="KeyAddress">The web page at <paramref name="KeySource"/> where a key is made, opened in the user's own browser.</param>
public sealed record ProviderDescription(string Maker, string KeySource, string RejectedKeyHelp, string KeyHowTo, Uri KeyAddress);

/// <summary>What the Engines view says of an engine at a glance, row by row, and its cost in a word or two for the list.</summary>
/// <param name="Privacy">What of an utterance leaves this PC, and where it goes (G2, G3).</param>
/// <param name="PrivacyInBrief">Where an utterance goes, in a few words, for the choice between engines.</param>
/// <param name="Models">For an engine served by a provider's named models, which serve each step; null where none is named.</param>
public sealed record EngineRows(
    string GetReady, string Speed, string Cost, string Privacy, string CostInBrief, string PrivacyInBrief, string? Models = null);

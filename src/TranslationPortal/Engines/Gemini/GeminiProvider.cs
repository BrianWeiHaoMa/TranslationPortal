namespace TranslationPortal.Engines;

/// <summary>Gemini as a cloud provider (P4): what the host says of it, and what its key needs of the one key owner.</summary>
internal static class GeminiProvider
{
    internal static readonly EngineDescription Description = new(
        Label: "Gemini",
        SentenceSubject: "Gemini",
        NotReady: "Gemini is not ready: no API key is stored.",
        ReadiedBy: "Enter an API key from Google AI Studio in the Gemini card in Engines.",
        SelectRefused: "Save a Gemini API key before selecting Gemini. The change was not saved.",
        Provider: new(
            Maker: "Google",
            KeySource: "Google AI Studio",
            RejectedKeyHelp: "In Google AI Studio, open Get API key, copy the whole key, and paste it here."));

    // The file name and its bytes are what earlier builds stored; renaming either would lose a saved key (G23).
    internal static readonly CloudProvider Keys = new(
        Description.Label,
        KeyFileName: "gemini.key",
        Destination: new Uri("https://generativelanguage.googleapis.com/v1beta/"),
        KeyHeader: "x-goog-api-key",
        KeyCheckResource: "models",
        IsKeyRejection: GeminiKeyCheck.IsRejected);

    internal static readonly RegisteredProvider Registered = new(EngineName.Gemini, Description, Keys, keys => new GeminiEngine(keys));
}

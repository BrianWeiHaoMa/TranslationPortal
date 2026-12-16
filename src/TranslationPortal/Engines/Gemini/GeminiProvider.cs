namespace TranslationPortal.Engines;

/// <summary>Gemini as a cloud provider (P4): what the host says of it, and what its key needs of the one key owner.</summary>
internal static class GeminiProvider
{
    // Cost: free-tier limits differ by model and project, so voice can run out before recognition or translation; the
    // hourly figure is an estimate of the three models' paid prices for an hour of talk both ways.
    internal static readonly EngineDescription Description = new(
        Label: "Gemini",
        SentenceSubject: "Gemini",
        About: "Google’s Gemini API, reached with your own key. Anything sent from an utterance goes only to Google, and any charges Google makes are yours.",
        NotReady: "Gemini is not ready: no API key is stored.",
        ReadiedBy: "Enter an API key from Google AI Studio under Gemini in Engines.",
        SelectRefused: "Save a Gemini API key before selecting Gemini. The change was not saved.",
        Rows: new(
            GetReady: "Paste an API key from Google AI Studio",
            Speed: "Depends on your network and Google’s service",
            Cost: "Free tier: limited per model (voice can run out first); Google shows your current limits in Google AI Studio. "
                + "With billing turned on: roughly $0.40 an hour of two-way talk, charged by Google",
            Privacy: "To Google only: your microphone’s audio; other callers’ voices while Incoming or Listening is on; recognized and "
                + "translated text; the profile’s context and voice style; recent conversation turns; voice-sample text. Google keeps them "
                + "for a limited time to check for misuse; with billing turned on, it does not train on them. On the free tier outside the "
                + "EEA, the UK and Switzerland, people at Google may read them and use them to improve its products: send nothing personal there",
            CostInBrief: "Free tier or paid",
            PrivacyInBrief: "Sent to Google",
            Models: $"Recognition {GeminiCatalogue.RecognitionModel}, translation {GeminiCatalogue.TranslationModel}, voice {GeminiCatalogue.SynthesisModel}"),
        Provider: new(
            Maker: "Google",
            KeySource: "Google AI Studio",
            RejectedKeyHelp: "In Google AI Studio, open Get API key, copy the whole key, and paste it here.",
            KeyHowTo: "Signed in with a Google account, create a key at aistudio.google.com under Get API key.",
            KeyAddress: new Uri("https://aistudio.google.com/apikey")),
        VoiceDetails: GeminiCatalogue.VoiceDetails);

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

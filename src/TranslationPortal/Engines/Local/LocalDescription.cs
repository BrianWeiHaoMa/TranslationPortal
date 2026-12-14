namespace TranslationPortal.Engines;

/// <summary>What the host says of the local engine (P3).</summary>
internal static class LocalDescription
{
    internal static readonly EngineDescription Value = new(
        Label: "Local engine",
        SentenceSubject: "The local engine",
        About: "Works offline after download. Audio, text, context, and voice style from utterances started with this engine stay on this PC.",
        NotReady: "The local engine is not ready: its models are not downloaded.",
        ReadiedBy: "Download the local engine's models in Engines.",
        SelectRefused: "Download the local models before selecting the local engine. The change was not saved.",
        Rows: new(
            GetReady: "Download the models once",
            Speed: "Quickest on an NVIDIA graphics card, slower on the processor",
            Cost: "Free",
            Privacy: "Nothing of what you say: its audio, text, context, and voice style stay on this PC",
            CostInBrief: "Free",
            PrivacyInBrief: "Stays on this PC"),
        Provider: null);
}

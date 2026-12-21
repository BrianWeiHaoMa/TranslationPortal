namespace TranslationPortal.Engines;

/// <summary>What the host says of the local engine (P3).</summary>
internal static class LocalDescription
{
    internal static readonly EngineDescription Value = new(
        Label: "Local engine",
        SentenceSubject: "The local engine",
        About: "Works offline after download. Speech, callers’ voices during Incoming or Listening, conversation memory, context, and voice style from utterances started here stay on this PC.",
        NotReady: "The local engine is not ready: its models are not downloaded.",
        ReadiedBy: "Download the local engine's models in Engines.",
        SelectRefused: "Download the local models before selecting the local engine. The change was not saved.",
        Rows: new(
            GetReady: "Download the models once",
            Speed: "Quickest on an NVIDIA graphics card, slower on the processor",
            Cost: "Free",
            Privacy: "Nothing started here: Incoming or Listening voices, conversation memory, and voice style stay on this PC",
            CostInBrief: "Free",
            PrivacyInBrief: "Stays on this PC"),
        Provider: null);
}

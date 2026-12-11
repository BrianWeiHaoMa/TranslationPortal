namespace TranslationPortal.Engines;

/// <summary>What the host says of the local engine (P3).</summary>
internal static class LocalDescription
{
    internal static readonly EngineDescription Value = new(
        Label: "Local engine",
        SentenceSubject: "The local engine",
        NotReady: "The local engine is not ready: its models are not downloaded.",
        ReadiedBy: "Download the local engine's models in Engines.",
        SelectRefused: "Download the local models before selecting the local engine. The change was not saved.",
        Provider: null);
}

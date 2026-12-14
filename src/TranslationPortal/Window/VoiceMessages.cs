using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The Voices view's part of the view message, beside <see cref="WindowMessages"/>: <c>voices</c>, with the engine whose
/// voices are listed, each language it offers with its voices, how each is shown, the one in use and the default (G7),
/// and the test text its samples say; the sample in progress; and why the latest sample could not play (G29).
/// </summary>
internal static class VoiceMessages
{
    public const string ChooseVoiceName = "choose-voice";

    public static JsonObject Voices(DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var voices = view.Voices;
        return new JsonObject
        {
            ["engine"] = voices.Engine.Name(),
            ["engineLabel"] = WindowMessages.EngineLabel(voices.Engine),
            ["languages"] = new JsonArray([.. voices.Languages.Select(language => (JsonNode)new JsonObject
            {
                ["language"] = language.Language.Name(),
                ["label"] = language.Language.Words(),
                ["voices"] = new JsonArray([.. language.Voices.Select(voice => (JsonNode)JsonValue.Create(voice))]),
                ["names"] = new JsonObject(language.Voices.Distinct().Select(voice => KeyValuePair.Create(voice, (JsonNode?)Name(voices.Engine, voice)))),
                ["inUse"] = language.InUse,
                ["default"] = language.Default,
                ["testText"] = language.TestText,
            })]),
            ["sample"] = voices.Sample is { } sample
                ? new JsonObject
                {
                    ["engine"] = sample.Engine.Name(),
                    ["language"] = sample.Language.Name(),
                    ["voice"] = sample.Voice,
                    ["playing"] = sample.Playing,
                }
                : null,
            ["setback"] = voices.Setback is { } setback ? Setback(setback, view) : null,
        };
    }

    /// <summary>
    /// How the page shows <paramref name="voice"/>: a readable name, and for a voice its engine describes a second line;
    /// the wire and every saved choice keep the engine's own name (Composition Engines). A cloud engine's descriptions come
    /// from its registered description, since only a provider's own directory names it.
    /// </summary>
    internal static (string Name, string? Detail) Shown(EngineName engine, string voice) =>
        engine.IsLocal()
            ? LocalVoices.Describe(voice) is var (name, detail) ? (name, detail) : (voice, null)
            : (voice, EngineRegistry.Describe(engine).VoiceDetails?.GetValueOrDefault(voice));

    private static JsonObject Name(EngineName engine, string voice)
    {
        var (name, detail) = Shown(engine, voice);
        return new JsonObject { ["name"] = name, ["detail"] = detail };
    }

    private static JsonObject Setback(VoiceSampleSetback setback, DirectionsView view)
    {
        var items = new JsonArray();
        if (setback.Failure is { } failure)
        {
            items.Add(new JsonObject { ["says"] = failure, ["remedy"] = "Try the sample again." });
        }

        foreach (var (lack, words, missing) in LackWords.For(setback, view))
        {
            items.Add(new JsonObject
            {
                ["lack"] = WindowMessages.LackName(lack),
                ["missing"] = missing,
                ["says"] = words.Says,
                ["remedy"] = words.Remedy,
            });
        }

        return new JsonObject
        {
            ["language"] = setback.Language.Name(),
            ["voice"] = setback.Voice,
            ["occurrence"] = view.Voices.SetbackOccurrence,
            ["title"] = $"The sample of {Shown(setback.Engine, setback.Voice).Name} could not play",
            ["items"] = items,
        };
    }
}

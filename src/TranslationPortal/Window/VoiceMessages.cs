using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The Voices view's part of the view message, beside <see cref="WindowMessages"/>: <c>voices</c>, with the engine whose
/// voices are listed, each language it offers with its voices, the one in use and the default (G7); the sample in
/// progress; and why the latest sample could not play (G29).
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
                ["label"] = WindowMessages.LanguageLabel(language.Language),
                ["voices"] = new JsonArray([.. language.Voices.Select(voice => (JsonNode)JsonValue.Create(voice))]),
                ["inUse"] = language.InUse,
                ["default"] = language.Default,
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
            ["title"] = $"The sample of {setback.Voice} could not play",
            ["items"] = items,
        };
    }
}

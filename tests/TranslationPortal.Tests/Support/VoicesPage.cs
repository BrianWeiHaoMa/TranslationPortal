using System.Text.Json.Nodes;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>The Voices view's intents and its part of the view message, as the page sends and reads them, through the composed app.</summary>
internal static class VoicesPage
{
    /// <summary>The page asks to choose <paramref name="voice"/> of <paramref name="engine"/> for <paramref name="language"/>; returns the answer.</summary>
    public static JsonObject Choose(AppRig app, string engine, string language, string voice, long id) =>
        HotkeysPage.Ask(app, "choose-voice", id, Arguments(engine, language, voice));

    /// <summary>The page asks for a sample of <paramref name="voice"/>; returns the answer.</summary>
    public static JsonObject Sample(AppRig app, string engine, string language, string voice, long id) =>
        HotkeysPage.Ask(app, "sample-voice", id, Arguments(engine, language, voice));

    public static bool Accepted(JsonObject answer) => (bool)answer["accepted"]!;

    /// <summary>The latest view's <c>voices</c>.</summary>
    public static JsonObject Voices(AppRig app)
    {
        app.Settle();
        return app.View["voices"]!.AsObject();
    }

    /// <summary>The voice the latest view marks in use for <paramref name="language"/>.</summary>
    public static string InUse(AppRig app, Language language) => InUse(Voices(app), language);

    /// <summary>The voice <paramref name="voices"/> marks in use for <paramref name="language"/>.</summary>
    public static string InUse(JsonObject voices, Language language) => (string)Language(voices, language)["inUse"]!;

    /// <summary>The voices the latest view lists for <paramref name="language"/>.</summary>
    public static List<string> Listed(AppRig app, Language language) =>
        [.. Language(Voices(app), language)["voices"]!.AsArray().Select(voice => (string)voice!)];

    public static void WaitForVoices(AppRig app, Func<JsonObject, bool> matches) =>
        app.WaitForView(view => view["voices"] is JsonObject voices && matches(voices));

    /// <summary>The setback's words, each said thing then its remedy, or empty with none.</summary>
    public static string SetbackWords(AppRig app) => Voices(app)["setback"] is JsonObject setback
        ? string.Join(" ", setback["items"]!.AsArray().SelectMany(item => new[] { (string?)item!["says"], (string?)item["remedy"] }))
        : "";

    private static JsonObject Language(JsonObject voices, Language language) =>
        voices["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == language.Name())!.AsObject();

    private static JsonObject Arguments(string engine, string language, string voice) => new()
    {
        ["engine"] = engine,
        ["language"] = language,
        ["voice"] = voice,
    };
}

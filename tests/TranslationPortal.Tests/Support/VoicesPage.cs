using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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

    /// <summary>The sample state a page shows on the Sample control with <paramref name="id"/> (empty at rest), and its accessible name.</summary>
    public static (string State, string Name) SampleState(PageRun page, string id)
    {
        var tag = Regex.Match(page.Dom, $@"<button[^>]*\bid=""{Regex.Escape(id)}""[^>]*>");
        Assert.True(tag.Success, $"No Sample control #{id}.");
        return (Attribute(tag.Value, "data-state"), Attribute(tag.Value, "aria-label"));
    }

    /// <summary>The words a page shows in the element with <paramref name="id"/>, its markup left out (Used now's lines hold a button).</summary>
    public static string WordsOf(PageRun page, string id) => WebUtility.HtmlDecode(Regex.Replace(page.TextOf(id), "<[^>]+>", ""));

    /// <summary>The ids of the Sample controls showing a sample in progress.</summary>
    public static List<string> SampledControls(PageRun page) =>
        [.. Regex.Matches(page.Dom, "<button[^>]*>").Select(tag => tag.Value)
            .Where(tag => tag.Contains("voice-sample", StringComparison.Ordinal) && Attribute(tag, "data-state").Length > 0)
            .Select(tag => Attribute(tag, "id"))];

    private static string Attribute(string tag, string name) =>
        WebUtility.HtmlDecode(Regex.Match(tag, $@"\s{name}=""([^""]*)""").Groups[1].Value);

    private static JsonObject Language(JsonObject voices, Language language) =>
        voices["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == language.Name())!.AsObject();

    private static JsonObject Arguments(string engine, string language, string voice) => new()
    {
        ["engine"] = engine,
        ["language"] = language,
        ["voice"] = voice,
    };
}

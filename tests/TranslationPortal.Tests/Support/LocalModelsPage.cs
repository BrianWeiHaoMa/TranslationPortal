using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The local models' intents and state message as the page sends and reads them, through the composed app over
/// <see cref="ScriptedModelSource"/>'s files.
/// </summary>
internal static class LocalModelsPage
{
    private static readonly TimeSpan WaitLimit = EventWait.Limit;

    // The scripted files, with the first as the recognition model the local engine needs a path for, and the source's free space.
    public static LocalModels Open(string path, ScriptedModelSource source) =>
        LocalModels.Open(path, new LocalModelManifest(source.Manifest.Files, recognitionModel: "recognition.bin"), source.Send, source.FreeSpace);

    public static bool Ask(AppRig app, string name, long id, string arguments = "{}")
    {
        app.PageSays($$"""{"type":"intent","id":{{id}},"name":"{{name}}","arguments":{{arguments}}}""");
        app.Settle();
        var answer = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
        return (bool)answer["accepted"]!;
    }

    public static bool IsModels(string text) => (string?)JsonNode.Parse(text)!["type"] == WindowMessages.LocalModelsType;

    public static List<JsonObject> Messages(AppRig app) =>
        [.. app.Sent.Where(IsModels).Select(text => JsonNode.Parse(text)!.AsObject())];

    public static JsonObject Latest(AppRig app)
    {
        app.Settle();
        return Messages(app)[^1];
    }

    public static JsonObject WaitFor(AppRig app, Func<JsonObject, bool> matches)
    {
        JsonObject? found = null;
        Assert.True(SpinWait.SpinUntil(() => matches(found = Latest(app)), WaitLimit), $"Last sent: {found?.ToJsonString()}");
        return found!;
    }
}

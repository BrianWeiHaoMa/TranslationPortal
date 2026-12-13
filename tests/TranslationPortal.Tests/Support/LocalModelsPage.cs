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

    /// <summary>Standard's and High quality's own translation models; every other file both sets share.</summary>
    public const string StandardModel = "standard.gguf";
    public const string HighQualityModel = "high-quality.gguf";

    /// <summary>
    /// Small stand-ins for both built-in sets, under their ids, over one source: each its own translation model, sharing
    /// the recognition and voice files, as the built-in sets do. High quality's model is long enough to hold mid-file.
    /// </summary>
    public static ScriptedModelSource TwoSetSource() =>
        new(0, ("recognition.bin", 40_000), (StandardModel, 60_000), (HighQualityModel, 2_621_440), ("voice.onnx", 30_000));

    /// <summary>
    /// Both sets over the real engine host's files for checks: whisper.cpp's tiny model shared, each set's translation
    /// model llama.cpp's test model under its own name, so a host loads either at once.
    /// </summary>
    public static ScriptedModelSource RealTwoSetSource()
    {
        var translation = File.ReadAllBytes(RealEngineHost.TestTranslationModel);
        return new(("recognition.bin", File.ReadAllBytes(RealEngineHost.TestModel)), (StandardModel, translation), (HighQualityModel, translation));
    }

    /// <summary>The store serving both sets from <paramref name="source"/>, High quality active until the start applies this PC's set.</summary>
    public static LocalModels OpenTwoSets(string path, ScriptedModelSource source)
    {
        var voice = source.Names.Contains("voice.onnx") ? "voice.onnx" : null;
        LocalModelSet Set(LocalModelSet preset, string translation)
        {
            var other = translation == StandardModel ? HighQualityModel : StandardModel;
            var files = source.Manifest.Files.Where(file => file.Name != other).ToList();
            return new(preset.Id, preset.Name, preset.ReferenceHardware, new LocalModelManifest(files, "recognition.bin", translation, voice));
        }

        var highQuality = Set(LocalModelPresets.HighQuality, HighQualityModel);
        return LocalModels.Open(path, [Set(LocalModelPresets.Standard, StandardModel), highQuality], highQuality, source.Send, source.FreeSpace);
    }

    /// <summary>Puts <paramref name="names"/>' files verified in <paramref name="dataFolder"/>'s models folder, as a finished download leaves them.</summary>
    public static void Place(ScriptedModelSource source, string dataFolder, params string[] names)
    {
        Directory.CreateDirectory(Path.Combine(dataFolder, "models"));
        foreach (var name in names)
        {
            File.WriteAllBytes(source.Stored(dataFolder, name), source.Bytes(name));
        }
    }

    /// <summary>Every file of Standard's or High quality's stand-in in <paramref name="source"/>.</summary>
    public static string[] FilesOf(ScriptedModelSource source, string translation) =>
        [.. source.Names.Where(name => name == translation || name is not (StandardModel or HighQualityModel))];

    /// <summary>The set <paramref name="id"/> as the latest message lists it.</summary>
    public static JsonObject SetIn(JsonObject state, string id) =>
        state["sets"]!.AsArray().Select(set => set!.AsObject()).Single(set => (string?)set["id"] == id);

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

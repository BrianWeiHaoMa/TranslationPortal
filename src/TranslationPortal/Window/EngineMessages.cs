using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The engines' part of the wire, beside <see cref="WindowMessages"/>. In the view, <c>engines</c>: every registered
/// engine by its stored name, with what the window calls it, whether it runs on this PC, whether it is ready, the codes
/// of the languages it offers (G4, G21), and its description's words, a provider's maker and key help among them. And
/// <c>cloud-key</c>, one provider's key state by its engine's name: whether a key is usable or unreadable, its mark, its last four
/// characters, whether a change is running, and the last change's answer; never more of a key (G3).
/// </summary>
internal static class EngineMessages
{
    public const string CloudKeyType = "cloud-key";
    public const string ReadyEngineType = "ready-engine";

    /// <summary>Asks the page to open Engines at <paramref name="engine"/>'s readying control, as the Engine menu does.</summary>
    public static string ReadyEngine(string engine) => new JsonObject
    {
        ["type"] = ReadyEngineType,
        ["engine"] = engine,
    }.ToJsonString();

    /// <summary>Whether <paramref name="engine"/> is ready in <paramref name="view"/>: the engine in effect reads its own lacks (G21).</summary>
    public static bool IsEngineReady(DirectionsView view, EngineLanguages engine) =>
        engine.Engine == view.Engine ? !view.TranslatingLacks.HasFlag(OutgoingLacks.EngineNotReady) : engine.IsReady;

    /// <summary>Every engine in <paramref name="view"/>, the one in effect as ready as the view's own lacks say.</summary>
    public static JsonArray Engines(DirectionsView view) => new([.. view.Profiles.Engines.Select(engine => (JsonNode)Engine(
        engine with { IsReady = IsEngineReady(view, engine) }))]);

    private static JsonObject Engine(EngineLanguages engine)
    {
        var description = EngineRegistry.Describe(engine.Engine);
        var unready = LackWords.EngineNotReady(description, engine.KeyUnreadable);
        return new JsonObject
        {
            ["name"] = engine.Engine.Name(),
            ["label"] = description.Label,
            ["isLocal"] = description.RunsOnThisPc,
            ["ready"] = engine.IsReady,
            ["languages"] = new JsonArray([.. engine.Languages.Select(language => (JsonNode)JsonValue.Create(language.Name()))]),
            ["about"] = description.About,
            ["notReady"] = unready.Says,
            ["readiedBy"] = unready.Remedy,
            ["rows"] = new JsonObject
            {
                ["getReady"] = engine.KeyUnreadable ? unready.Remedy : description.Rows.GetReady,
                ["speed"] = description.Rows.Speed,
                ["cost"] = description.Rows.Cost,
                ["privacy"] = description.Rows.Privacy,
                ["costInBrief"] = description.Rows.CostInBrief,
                ["privacyInBrief"] = description.Rows.PrivacyInBrief,
                ["models"] = description.Rows.Models,
            },
            ["provider"] = description.Provider is not { } provider ? null : new JsonObject
            {
                ["maker"] = provider.Maker,
                ["keySource"] = provider.KeySource,
                ["rejectedKeyHelp"] = provider.RejectedKeyHelp,
                ["keyHowTo"] = provider.KeyHowTo,
                ["keyAddress"] = provider.KeyAddress.AbsoluteUri,
            },
        };
    }

    public static string CloudKey(EngineName engine, CloudKeyStatus status, bool busy, IntentAnswer? feedback) => new JsonObject
    {
        ["type"] = CloudKeyType,
        ["engine"] = engine.Name(),
        ["stored"] = status.IsStored,
        ["unreadable"] = status.IsUnreadable,
        ["checked"] = status.IsChecked,
        ["lastFour"] = status.LastFour,
        ["busy"] = busy,
        ["feedback"] = feedback is null ? null : new JsonObject
        {
            ["accepted"] = feedback.Accepted,
            ["text"] = feedback.Reason,
        },
    }.ToJsonString();
}

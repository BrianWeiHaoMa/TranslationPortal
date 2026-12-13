using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A cloud key on the wire by its engine's name (G3): every key change names the provider whose key it is, one naming
/// none is refused before any key is touched, and nothing sent to the page carries more of a key than its last four
/// characters, under that provider's name alone.
/// </summary>
public sealed class CloudKeyWireTests
{
    // No run of five of its characters occurs in any message for another reason.
    private const string Candidate = "Qx7Vb2Lm9Wp4Tz8Nk3Rj6Hd5";

    private static JsonObject Parse(string text) => JsonNode.Parse(text)!.AsObject();

    private static List<JsonObject> KeyStates(AppRig app) =>
        [.. app.Sent.Select(Parse).Where(message => (string?)message["type"] == EngineMessages.CloudKeyType)];

    private static JsonObject Answer(AppRig app, long id) =>
        app.Sent.Select(Parse).Single(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);

    private static string Intent(long id, string name, JsonObject arguments) => new JsonObject
    {
        ["type"] = WindowMessages.IntentType,
        ["id"] = id,
        ["name"] = name,
        ["arguments"] = arguments,
    }.ToJsonString();

    [Theory]
    [InlineData(GeminiKeyCheckResult.Accepted)]
    [InlineData(GeminiKeyCheckResult.Unchecked)]
    [InlineData(GeminiKeyCheckResult.Rejected)]
    public void No_message_to_the_page_holds_more_of_a_key_than_its_last_four_and_those_only_under_its_provider(GeminiKeyCheckResult verdict)
    {
        var engine = new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(
                verdict, verdict == GeminiKeyCheckResult.Rejected ? GeminiKeyChange.Unchanged : GeminiKeyChange.Saved)),
        };
        using var app = new AppRig(gemini: engine);
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        app.PageFails();
        app.PageLoaded();
        app.Settle();

        var runs = Enumerable.Range(0, Candidate.Length - 4).Select(start => Candidate.Substring(start, 5)).ToArray();
        Assert.All(app.Sent, text => Assert.DoesNotContain(runs, text.Contains));
        var lastFour = Candidate[^4..];
        var carrying = app.Sent.Where(text => text.Contains(lastFour, StringComparison.Ordinal)).Select(Parse).ToList();
        Assert.All(carrying, message =>
        {
            Assert.Equal(EngineMessages.CloudKeyType, (string?)message["type"]);
            Assert.Equal("gemini", (string?)message["engine"]);
            Assert.Equal(lastFour, (string?)message["lastFour"]);
        });
        Assert.Equal(verdict != GeminiKeyCheckResult.Rejected, carrying.Count > 0);
        Assert.All(KeyStates(app), state => Assert.Equal("gemini", (string?)state["engine"]));
    }

    [Fact]
    public void Each_key_intent_naming_Gemini_answers_as_before()
    {
        var engine = new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved)),
        };
        using var app = new AppRig(gemini: engine);
        // A ready local engine stays selected, so each answer is the key's alone.
        app.Local.SetReady(true);
        app.PageLoaded();

        app.PageSays(AppRig.EnterGeminiKey(901, Candidate));
        Assert.Equal("The API key was saved as unchecked. Gemini could not confirm it.", (string?)Answer(app, 901)["reason"]);
        app.PageSays(Intent(902, CloudKeyIntents.CheckName, new JsonObject { ["engine"] = "gemini" }));
        Assert.Equal("Google accepted the API key. It is now checked.", (string?)Answer(app, 902)["reason"]);
        app.PageSays(Intent(903, CloudKeyIntents.RemoveName, new JsonObject { ["engine"] = "gemini" }));
        Assert.Equal("The Gemini API key was removed.", (string?)Answer(app, 903)["reason"]);
        Assert.False(engine.KeyStatus.IsStored);
    }

    public static TheoryData<string, string?> NotAProvider => new()
    {
        { CloudKeyIntents.EnterName, "local" },
        { CloudKeyIntents.EnterName, "openai" },
        { CloudKeyIntents.EnterName, null },
        { CloudKeyIntents.CheckName, "local" },
        { CloudKeyIntents.CheckName, null },
        { CloudKeyIntents.RemoveName, "local" },
        { CloudKeyIntents.RemoveName, "Gemini" },
        { CloudKeyIntents.RemoveName, null },
    };

    [Theory]
    [MemberData(nameof(NotAProvider))]
    public void A_key_intent_naming_no_registered_provider_is_refused_and_touches_no_key(string name, string? engineName)
    {
        var entered = 0;
        var engine = new ScriptedGeminiEngine
        {
            Check = _ =>
            {
                Interlocked.Increment(ref entered);
                return Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved));
            },
        };
        using var app = new AppRig(gemini: engine);
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        var before = engine.KeyStatus;
        var statesBefore = KeyStates(app).Count;
        var arguments = new JsonObject { ["key"] = "another-synthetic-key-P0O9" };
        if (engineName is not null)
        {
            arguments["engine"] = engineName;
        }

        app.PageSays(Intent(910, name, arguments));
        app.Settle();

        var answer = Answer(app, 910);
        Assert.False((bool)answer["accepted"]!);
        Assert.Equal("Name the cloud provider whose API key this is. Nothing was changed.", (string?)answer["reason"]);
        Assert.Equal(1, entered);
        Assert.Equal(before, engine.KeyStatus);
        Assert.Equal(statesBefore, KeyStates(app).Count);
    }

    [Fact]
    public async Task A_reload_while_a_check_runs_shows_that_provider_busy_and_its_answer_arrives_once()
    {
        using var allowCheckToReturn = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new ScriptedGeminiEngine
        {
            Check = _ =>
            {
                entered.TrySetResult();
                allowCheckToReturn.Wait();
                return Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved));
            },
        };
        using var app = new AppRig(gemini: engine);
        app.Local.SetReady(true);
        app.PageLoaded();
        try
        {
            app.WindowThread.Post(() => app.Host.Receive(AppRig.EnterGeminiKey(900, Candidate)));
            await entered.Task.WaitAsync(EventWait.Limit);
            app.PageFails();
            var replayAt = app.Sent.Count;
            app.PageLoaded();

            var replayed = Assert.Single(app.Sent.Skip(replayAt).Select(Parse), message => (string?)message["type"] == EngineMessages.CloudKeyType);
            Assert.Equal("gemini", (string?)replayed["engine"]);
            Assert.True((bool)replayed["busy"]!);

            allowCheckToReturn.Set();
            Assert.True(SpinWait.SpinUntil(() => KeyStates(app).Last()["feedback"] is not null, EventWait.Limit));
            app.Settle();
            var answered = app.Sent.Skip(replayAt).Select(Parse).Where(message => (string?)message["type"] == EngineMessages.CloudKeyType
                && message["feedback"] is not null).ToList();
            var verdict = Assert.Single(answered);
            Assert.Equal("gemini", (string?)verdict["engine"]);
            Assert.Equal("Gemini accepted the API key. The key was saved.", (string?)verdict["feedback"]!["text"]);
            Assert.DoesNotContain(app.Sent.Skip(replayAt).Select(Parse), message => (string?)message["type"] == WindowMessages.AnswerType);
        }
        finally
        {
            allowCheckToReturn.Set();
        }
    }
    private static (string?, bool)[] Readiness(AppRig app) =>
        [.. app.View["engines"]!.AsArray().Select(engine => ((string?)engine!["name"], (bool)engine["ready"]!))];

    [Fact]
    public void The_views_engines_say_each_engine_ready_as_its_models_or_its_key_stand_with_its_descriptions_words()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.Local.SetReady(true);
        app.PageLoaded();
        Assert.Equal([("local", true), ("gemini", false)], Readiness(app));

        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        app.Settle();
        Assert.Equal([("local", true), ("gemini", true)], Readiness(app));
        app.Local.SetReady(false);
        app.Settle();
        Assert.Equal([("local", false), ("gemini", true)], Readiness(app));
        app.PageSays(Intent(901, CloudKeyIntents.RemoveName, new JsonObject { ["engine"] = "gemini" }));
        app.Settle();
        Assert.Equal([("local", false), ("gemini", false)], Readiness(app));

        var gemini = app.View["engines"]!.AsArray().Single(engine => (string?)engine!["name"] == "gemini")!;
        var described = EngineRegistry.Describe(EngineName.Gemini);
        Assert.Equal(described.Label, (string?)gemini["label"]);
        Assert.False((bool)gemini["isLocal"]!);
        Assert.Equal(described.Provider!.Maker, (string?)gemini["provider"]!["maker"]);
        Assert.Equal(described.Provider.KeySource, (string?)gemini["provider"]!["keySource"]);
        Assert.Equal(described.Rows.Privacy, (string?)gemini["rows"]!["privacy"]);
        Assert.Equal(described.Rows.Models, (string?)gemini["rows"]!["models"]);
        Assert.Null(app.View["engines"]![0]!["rows"]!["models"]);
        Assert.Null(app.View["engines"]![0]!["provider"]);
        Assert.Null(app.View["engineLanguages"]);
    }
}

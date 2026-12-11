using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Checking a stored unchecked Gemini key again from the window: the page sends no key and is sent none back, acceptance
/// marks the key checked, and any other answer keeps it stored and unchecked until the user removes it (G3).
/// </summary>
public sealed class GeminiKeyRecheckTests
{
    private const string Candidate = "synthetic-recheck-key-R5S6";

    private static AppRig UncheckedKey(ScriptedGeminiEngine engine)
    {
        engine.Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved));
        var app = new AppRig(gemini: engine);
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(40, Candidate));
        Assert.False((bool)LastKeyState(app)["checked"]!);
        return app;
    }

    private static string Recheck(long id, string arguments = """{"engine":"gemini"}""") =>
        $$"""{"type":"intent","id":{{id}},"name":"check-cloud-key","arguments":{{arguments}}}""";

    private static JsonObject LastKeyState(AppRig app) => app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
        .Last(message => (string?)message["type"] == EngineMessages.CloudKeyType);

    private static JsonObject Answer(AppRig app, long id) => app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
        .Single(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);

    [Fact]
    public void An_accepted_recheck_marks_the_stored_key_checked()
    {
        using var app = UncheckedKey(new ScriptedGeminiEngine());
        app.PageSays(Recheck(41));

        var answer = Answer(app, 41);
        Assert.True((bool)answer["accepted"]!);
        Assert.Equal("Google accepted the API key. It is now checked.", (string?)answer["reason"]);
        var state = LastKeyState(app);
        Assert.True((bool)state["stored"]!);
        Assert.True((bool)state["checked"]!);
        Assert.False((bool)state["busy"]!);
        Assert.DoesNotContain(app.Sent, text => text.Contains(Candidate, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(GeminiKeyCheckResult.Rejected, true, "Google rejected the stored key. It stays stored as unchecked until you replace or remove it.")]
    [InlineData(GeminiKeyCheckResult.Unchecked, true, "Google could not confirm the key. It stays stored as unchecked.")]
    [InlineData(GeminiKeyCheckResult.Accepted, false, "its checked mark could not be saved. The key stays stored as unchecked.")]
    public void A_recheck_that_is_not_accepted_keeps_the_key_stored_and_unchecked(GeminiKeyCheckResult verdict, bool saves, string words)
    {
        var engine = new ScriptedGeminiEngine();
        using var app = UncheckedKey(engine);
        engine.RecheckVerdict = verdict;
        engine.RecheckSaveSucceeds = saves;
        app.PageSays(Recheck(41));

        var answer = Answer(app, 41);
        Assert.False((bool)answer["accepted"]!);
        Assert.Contains(words, (string?)answer["reason"], StringComparison.Ordinal);
        var state = LastKeyState(app);
        Assert.True((bool)state["stored"]!);
        Assert.False((bool)state["checked"]!);
        Assert.Equal("R5S6", (string?)state["lastFour"]);
        // The refusal stays beside the card, and a page reloaded meanwhile is told it again.
        Assert.Contains(words, (string?)state["feedback"]!["text"], StringComparison.Ordinal);
        Assert.True(engine.IsReady);
        Assert.DoesNotContain(app.Sent, text => text.Contains(Candidate, StringComparison.Ordinal));
    }

    [Fact]
    public void A_rejected_recheck_says_how_to_copy_a_key_from_Google_AI_Studio()
    {
        var engine = new ScriptedGeminiEngine();
        using var app = UncheckedKey(engine);
        engine.RecheckVerdict = GeminiKeyCheckResult.Rejected;
        app.PageSays(Recheck(41));
        Assert.Contains("In Google AI Studio, open Get API key, copy the whole key, and paste it here.",
            (string?)Answer(app, 41)["reason"], StringComparison.Ordinal);
    }

    [Fact]
    public void A_recheck_with_arguments_or_without_an_unchecked_key_is_refused()
    {
        var engine = new ScriptedGeminiEngine();
        using var app = UncheckedKey(engine);
        app.PageSays(Recheck(41, $$"""{"engine":"gemini","key":"{{Candidate}}"}"""));
        Assert.Equal("Checking the Gemini API key again takes nothing but its engine.", (string?)Answer(app, 41)["reason"]);
        Assert.False((bool)LastKeyState(app)["checked"]!);

        app.PageSays(Recheck(42));
        Assert.True((bool)Answer(app, 42)["accepted"]!);
        app.PageSays(Recheck(43));
        Assert.Equal("No unchecked Gemini API key is stored.", (string?)Answer(app, 43)["reason"]);

        using var empty = new AppRig(gemini: new ScriptedGeminiEngine());
        empty.PageLoaded();
        empty.PageSays(Recheck(44));
        Assert.False((bool)Answer(empty, 44)["accepted"]!);
    }
}

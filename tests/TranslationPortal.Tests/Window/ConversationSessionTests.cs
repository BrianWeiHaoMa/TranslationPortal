using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>Recent conversation through the shipped page and running composition (G17, G18, G24, G29, R8).</summary>
public sealed class ConversationSessionTests
{
    private const string ClearButton = "empty-conversation";
    private const string ProfileContext = "We are playing Apex Legends.";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly ConversationTurn First = new(Direction.Outgoing, "北口で待って。", "Wait at the north entrance.");
    private static readonly ConversationTurn SecondTurn = new(Direction.Outgoing, "裏口を開けて！", "Open the back door!");
    private static readonly ConversationTurn Probe = new(Direction.Outgoing, "聞こえる？", "Can you hear me?");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_turn_is_absent_from_context_while_awaiting_the_page_or_still_playing(bool startPlayback)
    {
        using var app = new AppRig();
        LoadSession(app);
        StartTranslatingFromPage(app);
        AssertRequest(Translate(app, First), First);
        Synthesize(app, First, Clip(2 * Second));

        if (startPlayback)
        {
            AcknowledgeFromPage(app, 1, First);
            app.Advance(TimeSpan.FromMilliseconds(100));
        }

        var nextRequest = Translate(app, Probe);
        var page = Render(app);
        Assert.Equal(new[] { 1, 2 }, page.RowNumbers());
        AssertTurn(page, 1, First, startPlayback ? "Voicing" : "Waiting to be voiced");
        if (startPlayback)
        {
            Assert.InRange(app.ClipFrames().Count, 1, 2 * 48_000 - 1);
        }
        else
        {
            Assert.Empty(app.ClipFrames());
        }

        AssertRequest(nextRequest, Probe);
    }

    [Fact]
    public void A_headphone_test_uses_the_voiced_cable_turn_and_recovery_keeps_both_rows_but_only_the_cable_turn_as_context()
    {
        using var app = new AppRig();
        var headphones = app.MakeHeadphonesPresent();
        LoadSession(app);
        StartTranslatingFromPage(app);
        VoiceFirstOnCable(app);
        var cableBeforeTest = app.ClipFrames().Count;
        ChangeMode(app, "off", 10);
        Assert.Equal("off", app.Mode);

        // With entries on the transcript, the head's switch turns the test on (G29).
        Assert.Equal(1, SendIntents(app, Render(app, actions: [Click("headphone-test-switch")]), 11));
        AssertRequest(Translate(app, SecondTurn), SecondTurn, First);
        Synthesize(app, SecondTurn, Clip(TimeSpan.FromMilliseconds(200), -0.25f));
        AcknowledgeFromPage(app, 2, SecondTurn);
        var headphoneStart = (int)headphones.PlayedFrames;

        // The acknowledged test finishes while the page is down.
        app.PageFails();
        Assert.Equal(1, app.LoadsAsked);
        app.Advance(Second);
        var reloadAt = LoadReplacementPage(app);
        var recovered = Render(app, reloadAt);
        Assert.Equal(new[] { 1, 2 }, recovered.RowNumbers());
        AssertTurn(recovered, 1, First, "Voiced");
        AssertTurn(recovered, 2, SecondTurn, "Voiced", isTest: true);
        Assert.Equal("1 of", recovered.TextOf("recent-conversation-count"));
        Assert.Equal("8", recovered.SelectedValues["session-conversation-length"]);
        Assert.Contains(headphones.Handed[headphoneStart..(int)headphones.PlayedFrames], sample => sample < 0);
        Assert.Equal(cableBeforeTest, app.ClipFrames().Count);

        ChangeMode(app, "translating", 12, reloadAt);
        AssertRequest(Translate(app, Probe), Probe, First);
    }

    [Fact]
    public void Clearing_during_playback_empties_context_immediately_and_keeps_the_in_flight_cable_turn_out()
    {
        using var app = new AppRig();
        LoadSession(app);
        StartTranslatingFromPage(app);
        VoiceFirstOnCable(app);
        var firstFrames = app.ClipFrames().Count;

        AssertRequest(Translate(app, SecondTurn), SecondTurn, First);
        Synthesize(app, SecondTurn, Clip(2 * Second));
        AcknowledgeFromPage(app, 2, SecondTurn);
        app.Advance(TimeSpan.FromMilliseconds(100));
        var playing = Render(app);
        AssertTurn(playing, 1, First, "Voiced");
        AssertTurn(playing, 2, SecondTurn, "Voicing");
        Assert.True(app.ClipFrames().Count > firstFrames);

        var cleared = ClearFromPage(app);
        Assert.Equal(new[] { 1, 2 }, cleared.RowNumbers());
        AssertTurn(cleared, 1, First, "Voiced");
        AssertTurn(cleared, 2, SecondTurn, "Voicing");
        Assert.Equal("translating", app.Mode);
        AssertRequest(Translate(app, Probe), Probe);
        Synthesize(app, Probe, ScriptedSteps.ShortClip);
        Assert.Null(app.Entry(2)["outcome"]);

        app.Advance(3 * Second);
        var finished = Render(app);
        AssertTurn(finished, 2, SecondTurn, "Voiced");
        AssertTurn(finished, 3, Probe, "Waiting to be voiced");
        // "Clear advances the generation, so an utterance in flight stays out of memory" (G24 as amended): the turn voiced
        // after the clear began before it.
        var next = new ConversationTurn(Direction.Outgoing, "先に行って。", "Go on ahead.");
        AssertRequest(Translate(app, next), next);
    }

    [Fact]
    public void Clearing_in_off_preserves_the_transcript_and_after_reload_the_next_translation_has_empty_history()
    {
        using var app = new AppRig();
        LoadSession(app);
        StartTranslatingFromPage(app);
        VoiceFirstOnCable(app);
        ChangeMode(app, "off", 10);
        Assert.Equal("off", app.Mode);

        var cleared = ClearFromPage(app);
        Assert.Equal(new[] { 1 }, cleared.RowNumbers());
        AssertTurn(cleared, 1, First, "Voiced");
        Assert.Equal("off", app.Mode);

        app.PageFails();
        Assert.Equal(1, app.LoadsAsked);
        var reloadAt = LoadReplacementPage(app);
        var recovered = Render(app, reloadAt);
        Assert.Equal(new[] { "off" }, recovered.ModesPressed());
        Assert.Equal(new[] { 1 }, recovered.RowNumbers());
        AssertTurn(recovered, 1, First, "Voiced");

        ChangeMode(app, "translating", 12, reloadAt);
        AssertRequest(Translate(app, Probe), Probe);
    }

    [Fact]
    public void Clearing_during_recognition_takes_effect_before_that_utterance_requests_translation()
    {
        using var app = new AppRig();
        LoadSession(app);
        StartTranslatingFromPage(app);
        VoiceFirstOnCable(app);
        app.Hold();
        Assert.True(app.Steps.OpenStep<RecognizeGiven>().IsOpen);

        var cleared = ClearFromPage(app);
        Assert.Equal(new[] { 1, 2 }, cleared.RowNumbers());
        AssertTurn(cleared, 1, First, "Voiced");
        Assert.Equal("Recognizing", cleared.TextOf("entry-2-outcome"));

        app.Steps.EndRecognize(SecondTurn.RecognizedText);
        AssertRequest(app.Steps.EndTranslate(SecondTurn.TranslatedText!), SecondTurn);
        Synthesize(app, SecondTurn, ScriptedSteps.ShortClip);
        AcknowledgeFromPage(app, 2, SecondTurn);
        app.Advance(Second);
        Assert.Equal("voiced", (string?)app.Entry(2)["outcome"]);

        // Begun before the clear, the second utterance stays out of memory though voiced after it (G24 as amended); the
        // probe begun after it enters.
        AssertRequest(Translate(app, Probe), Probe);
        Synthesize(app, Probe, ScriptedSteps.ShortClip);
        AcknowledgeFromPage(app, 3, Probe);
        app.Advance(Second);
        var next = new ConversationTurn(Direction.Outgoing, "先に行って。", "Go on ahead.");
        AssertRequest(Translate(app, next), next, Probe);
    }

    [Fact]
    public void Returning_to_session_to_empty_context_keeps_the_waiting_translation_in_view()
    {
        using var app = new AppRig();
        LoadSession(app);
        StartTranslatingFromPage(app);
        var openedAt = app.Sent.Count;
        app.Hold();
        app.Steps.EndRecognize(First.RecognizedText);
        for (var newer = 0; newer < 12; newer++)
        {
            app.Hold();
        }

        AssertRequest(app.Steps.EndTranslate(First.TranslatedText!), First);
        PageStep[] generalView = [.. app.Sent.Take(openedAt).Select(Deliver), Click("nav-general"),
            .. app.Sent.Skip(openedAt).Select(Deliver)];
        var general = RunAtSize(800, 560, generalView);
        var acknowledgment = general.AcknowledgmentIndex(1, (int)app.Entry(1)["revision"]!);
        Assert.True(general.TranslationVisibleWhenPosted[acknowledgment]);
        app.PageSays(general.Posted[acknowledgment]);

        // Nothing is remembered yet, but the waiting translation could still enter, so Clear is offered (G24 as amended:
        // "Clear advances the generation, so an utterance in flight stays out of memory"); using it keeps the waiting
        // translation in view, and keeps it out of memory once voiced.
        var session = RunAtSize(800, 560, [.. generalView, Click("nav-session"), Click(ClearButton), TextInView("entry-1-translated")]);
        Assert.False(session.IsDisabled("empty-conversation"));
        app.PageSays(Assert.Single(Intents(session)));
        Synthesize(app, First, ScriptedSteps.ShortClip);
        app.Advance(Second);

        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Equal(0, (int)app.View["recentConversation"]!["count"]!);
    }

    private static void LoadSession(AppRig app)
    {
        app.MakeEverythingPresent().Sound = _ => 0.125f;
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.Settle();
        app.PageLoaded();
    }

    private static int LoadReplacementPage(AppRig app)
    {
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        return reloadAt;
    }

    private static PageRun Render(AppRig app, int since = 0, params PageStep[] actions) =>
        Run([.. app.Sent.Skip(since).Select(Deliver), .. actions]);

    private static void ChangeMode(AppRig app, string mode, int intentId, int since = 0) =>
        Assert.Equal(1, SendIntents(app, Render(app, since, ClickMode(mode)), intentId));

    private static PageRun ClearFromPage(AppRig app)
    {
        var before = app.Sent.Select(Deliver).ToArray();
        var session = Run(before);
        Assert.True(session.Has(ClearButton), "The Session page has no #empty-conversation control.");
        Assert.True(session.IsShown(ClearButton));
        Assert.False(session.IsDisabled(ClearButton));

        PageStep[] click = [.. before, RevealNearest(ClearButton), Click(ClearButton)];
        var posted = Assert.Single(Intents(RunAtSize(800, 560, click)));
        var intent = JsonNode.Parse(posted)!.AsObject();
        Assert.Equal("empty-conversation", (string?)intent["name"]);
        Assert.Empty(Assert.IsType<JsonObject>(intent["arguments"]));
        app.PageSays(posted);
        var answer = Answer(app, (long)intent["id"]!);
        Assert.True((bool)answer["accepted"]!, answer.ToJsonString());

        var cleared = Run([.. click, .. app.Sent.Skip(before.Length).Select(Deliver)]);
        // "confirmations as short-lived toasts that push nothing": the accepted Clear confirms in a toast, not in its card.
        Assert.Contains("Conversation memory cleared.", ToastsShown(cleared));
        Assert.Contains("data-key=\"conversation\"", cleared.Dom, StringComparison.Ordinal);
        Assert.True(cleared.IsHidden("conversation-feedback"));
        Assert.Equal("0 of", cleared.TextOf("recent-conversation-count"));
        Assert.Equal("8", cleared.SelectedValues["session-conversation-length"]);
        return cleared;
    }

    private static TranslateGiven Translate(AppRig app, ConversationTurn turn)
    {
        app.Hold();
        app.Steps.EndRecognize(turn.RecognizedText);
        return app.Steps.EndTranslate(turn.TranslatedText!);
    }

    private static void AssertRequest(TranslateGiven request, ConversationTurn turn, params ConversationTurn[] history)
    {
        Assert.Equal(turn.RecognizedText, request.Text);
        Assert.Equal(ProfileContext, request.Context);
        Assert.Equal(history, request.Conversation);
    }

    private static SynthesizedClip Clip(TimeSpan length, float sample = 0.25f) =>
        new(Signals.Constant(sample, length, 48_000), 48_000);

    private static void Synthesize(AppRig app, ConversationTurn turn, SynthesizedClip clip) =>
        Assert.Equal(turn.TranslatedText, app.Steps.EndSynthesize(clip).Text);

    private static void VoiceFirstOnCable(AppRig app)
    {
        AssertRequest(Translate(app, First), First);
        Synthesize(app, First, Clip(TimeSpan.FromMilliseconds(200)));
        AcknowledgeFromPage(app, 1, First);
        app.Advance(Second);
        Assert.NotEmpty(app.ClipFrames());
        var session = Render(app);
        AssertTurn(session, 1, First, "Voiced");
        Assert.Equal("1 of", session.TextOf("recent-conversation-count"));
        Assert.Equal("8", session.SelectedValues["session-conversation-length"]);
    }

    private static void AcknowledgeFromPage(AppRig app, int number, ConversationTurn turn)
    {
        var page = Render(app);
        Assert.Equal(turn.TranslatedText, page.TextOf($"entry-{number}-translated"));
        var post = page.AcknowledgmentIndex(number, (int)app.Entry(number)["revision"]!);
        Assert.True(page.TranslationVisibleWhenPosted[post]);
        app.PageSays(page.Posted[post]);
    }

    private static void AssertTurn(PageRun page, int number, ConversationTurn turn, string outcome, bool isTest = false)
    {
        var id = $"entry-{number}";
        Assert.Equal(turn.RecognizedText, page.TextOf(id + "-recognized"));
        Assert.Equal(turn.TranslatedText, page.TextOf(id + "-translated"));
        Assert.Equal(outcome, page.TextOf(id + "-outcome"));
        if (isTest)
        {
            Assert.Equal("Test", page.TextOf(id + "-test"));
        }
        else
        {
            Assert.False(page.Has(id + "-test"));
        }
    }
}

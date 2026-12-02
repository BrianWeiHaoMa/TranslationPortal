using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

public sealed class ConversationCountTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const string CallAppPath = @"C:\Apps\Discord\Discord.exe";

    [Theory]
    [InlineData(3997, 2)]
    [InlineData(3998, 1)]
    public void Incoming_recognition_counts_while_translation_is_open_and_its_text_can_trim_the_oldest_turn(
        int translatedLength, int retainedAfterTranslation)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        StartOutgoing(app);
        app.MakeHeadphonesPresent();
        var callApp = ChooseCallApp(app);
        Assert.True((bool)app.PageAsksIncoming("on", id: 4)["accepted"]!);

        app.Hold();
        app.Steps.EndRecognize("A");
        app.Steps.EndTranslate("B");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        AssertCount(app.View, 1);

        Speak(app, callApp);
        app.Steps.EndRecognize("C");
        Assert.Equal("C", (string?)app.Entry(2)["recognized"]);
        Assert.True(app.Steps.OpenStep<TranslateGiven>().IsOpen);
        AssertCount(app.View, 2);

        // Three code units are already retained. Translation takes the total to exactly 4000 or one past it.
        app.Steps.EndTranslate(new string('x', translatedLength));
        Assert.True(app.Steps.OpenStep<SynthesizeGiven>().IsOpen);
        AssertCount(app.View, retainedAfterTranslation);
    }

    [Fact]
    public void Listening_counts_heard_speech_and_empty_publishes_zero_before_answering()
    {
        using var app = new AppRig();
        StartOutgoing(app);
        var callApp = ChooseCallApp(app);
        Assert.True((bool)app.PageAsks(4, "set-listening", new() { ["value"] = "true" })["accepted"]!);
        Assert.True((bool)app.View["incoming"]!["listeningActive"]!);

        Speak(app, callApp);
        app.Steps.EndRecognize("Can you hear me?");
        Assert.Equal("heard", (string?)app.Entry(1)["outcome"]);
        AssertCount(app.View, 1);

        var at = app.Sent.Count;
        Assert.True((bool)app.PageAsks(5, "empty-conversation")["accepted"]!);
        var beforeAnswer = app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!)
            .TakeWhile(message => (string?)message["type"] != WindowMessages.AnswerType);
        var view = Assert.Single(beforeAnswer, message => (string?)message["type"] == WindowMessages.ViewType);
        AssertCount(view, 0);
        Assert.Equal("heard", (string?)app.Entry(1)["outcome"]);
    }

    [Fact]
    public void Outgoing_counts_only_when_voiced_and_length_zero_keeps_it_empty()
    {
        using var app = new AppRig();
        StartOutgoing(app);
        AssertCount(app.View, 0);
        PrepareOutgoingClip(app);
        Assert.Null(app.Entry(1)["outcome"]);
        AssertCount(app.View, 0);
        FinishOutgoingClip(app, 1);
        AssertCount(app.View, 1);

        Assert.True((bool)app.PageAsks(2, "set-recent-conversation-length", new() { ["value"] = "0" })["accepted"]!);
        Assert.Equal(0, (int)app.View["recentConversation"]!["length"]!);
        AssertCount(app.View, 0);
        PrepareOutgoingClip(app);
        FinishOutgoingClip(app, 2);
        AssertCount(app.View, 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changing_the_governing_profile_or_effective_engine_clears_retained_turns(bool changeEngine)
    {
        using var app = new AppRig();
        StartOutgoing(app);
        app.Gemini.SetReady(true);
        var nextProfile = app.Settings.CreateProfile("Other", Language.Japanese, Language.English, "").ProfileId;

        PrepareOutgoingClip(app);
        FinishOutgoingClip(app, 1);
        AssertCount(app.View, 1);
        PrepareOutgoingClip(app);

        if (changeEngine)
        {
            app.PageChoosesEngine(EngineName.Gemini, 2);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        }
        else
        {
            Assert.True((bool)app.PageAsks(2, "select-profile", new() { ["id"] = nextProfile })["accepted"]!);
            Assert.Equal(nextProfile, (string?)app.View["profiles"]!["selectedId"]);
        }

        AssertCount(app.View, 0);
        FinishOutgoingClip(app, 2);
        AssertCount(app.View, 0);
    }

    private static void StartOutgoing(AppRig app)
    {
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
    }

    private static StandInProcess ChooseCallApp(AppRig app)
    {
        var callApp = app.Edge.AddProcess(100, 0, 200, CallAppPath, "Discord", "Discord Inc.", format: new(Rate, 1));
        app.Settle();
        Assert.True((bool)app.PageAsks(2, "choose-call-app", new() { ["path"] = CallAppPath })["accepted"]!);
        Assert.True((bool)app.PageAsks(3, "set-incoming-pause", new() { ["value"] = "200" })["accepted"]!);
        return callApp;
    }

    private static void Speak(AppRig app, StandInProcess callApp)
    {
        Assert.NotNull(callApp.LoopbackEndpoint);
        callApp.LoopbackEndpoint.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
    }

    private static void PrepareOutgoingClip(AppRig app)
    {
        app.Hold();
        app.Steps.EndRecognize("Hello");
        app.Steps.EndTranslate("Hi");
        app.Steps.EndSynthesize();
    }

    private static void FinishOutgoingClip(AppRig app, int entryNumber)
    {
        app.Acknowledge(entryNumber);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(entryNumber)["outcome"]);
    }

    private static void AssertCount(JsonNode view, int expected)
    {
        var count = view["recentConversation"]?["count"];
        Assert.True(count is JsonValue, "The Window view is missing recentConversation.count.");
        Assert.Equal(expected, count.GetValue<int>());
    }
}

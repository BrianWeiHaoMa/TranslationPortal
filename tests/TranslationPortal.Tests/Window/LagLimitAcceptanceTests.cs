using System.Text.Json.Nodes;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The lag limit chosen in the shipped page governs what the composed app voices on the cable and the monitor, and a
/// refused save leaves the old choice governing (G7, G24, G27, G28, State *Settings*).
/// </summary>
public sealed class LagLimitAcceptanceTests
{
    private const int Shortest = 2000;

    [Fact]
    public void Back_to_back_holds_under_the_shortest_page_choice_voice_only_the_on_time_translations()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(1).IsSaved);
        app.PageLoaded();
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseOption(LagLimit, "2000"))));
        Assert.Equal(Shortest, (int)app.View["outgoingSettings"]!["lagLimitMilliseconds"]!);
        StartTranslatingFromPage(app);

        // The first starts on time and plays on past its limit.
        HoldAndRelease(app);
        Synthesize(app, "一つ目。", "First.", Clip(0.25f, 3000));
        app.Acknowledge(1);
        app.Advance(Ms(100));
        Assert.NotNull(app.Entry(1)["delayMilliseconds"]);

        // The second waits behind it until its start would be late.
        var secondReleased = HoldAndRelease(app);
        Synthesize(app, "二つ目。", "Second.", Clip(0.5f, 200));
        app.Acknowledge(2);
        app.Advance(secondReleased + Ms(Shortest + 10) - app.Clock.Now);
        Assert.Equal("not-voiced", (string?)app.Entry(2)["outcome"]);
        Assert.Null(app.Entry(1)["outcome"]);
        app.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);

        // The third is handed over in time, but the cable's render-ahead puts its first frame past the limit.
        var thirdReleased = HoldAndRelease(app);
        Synthesize(app, "三つ目。", "Third.", Clip(0.125f, 200));
        app.Advance(thirdReleased + Ms(Shortest - 10) - app.Clock.Now);
        app.Acknowledge(3);
        app.Advance(Ms(500));
        Assert.Equal("not-voiced", (string?)app.Entry(3)["outcome"]);
        Assert.Null(app.Entry(3)["delayMilliseconds"]);

        HoldAndRelease(app);
        Synthesize(app, "四つ目。", "Fourth.", Clip(0.0625f, 200));
        app.Acknowledge(4);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(4)["outcome"]);

        Assert.Equal([.. Enumerable.Repeat(0.25f, 144_000), .. Enumerable.Repeat(0.0625f, 9600)], app.ClipFrames());
        var monitor = Signals.NonSilent(headphones.HandedToEveryStream);
        Assert.Contains(0.25f, monitor);
        Assert.Contains(0.0625f, monitor);
        Assert.DoesNotContain(monitor, sample => sample is 0.5f or 0.125f);

        HoldAndRelease(app);
        app.Steps.EndRecognize("五つ目。");
        Assert.Equal(
            [new ConversationTurn(Direction.Outgoing, "一つ目。", "First."), new ConversationTurn(Direction.Outgoing, "四つ目。", "Fourth.")],
            app.Steps.EndTranslate("Fifth.").Conversation);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_refused_change_keeps_none_on_the_page_on_disk_and_in_playback_until_a_save_succeeds(bool denyCreate)
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.MakeEverythingPresent();
        app.PageLoaded();
        var path = storage.File(SettingsStore.FileName);
        var savedBefore = File.ReadAllBytes(path);
        var shown = Show(app);
        var before = app.Sent.Count;
        var posted = Assert.Single(Intents(Run(shown, Click(Outgoing), ChooseOption(LagLimit, "2000"))));
        using (denyCreate ? app.DenyCreatingSettingsFiles() : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            app.PageSays(posted);
        }

        Assert.False((bool)Answer(app, 1)["accepted"]!);
        Assert.Equal(savedBefore, File.ReadAllBytes(path));
        Assert.Null(app.Settings.Current.OutgoingLagLimitMilliseconds);
        var replies = app.Sent.Skip(before).ToArray();
        Assert.DoesNotContain(replies, reply => (string?)JsonNode.Parse(reply)!["type"] == WindowMessages.ViewType);
        var replay = Run([shown, Click(Outgoing), ChooseOption(LagLimit, "2000"), .. replies.Select(Deliver)]);
        Assert.Equal("none", replay.SelectedValues[LagLimit]);
        Assert.Equal("The change could not be saved.", replay.TextOf("save-feedback-text"));

        StartTranslatingFromPage(app);
        var released = HoldAndRelease(app);
        Synthesize(app, "一つ目。", "First.", Clip(0.25f, 200));
        app.Advance(released + Ms(Shortest + 500) - app.Clock.Now);
        Assert.Null(app.Entry(1)["outcome"]);
        app.Acknowledge(1);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Equal(9600, app.ClipFrames().Count);

        // Once a save succeeds, the next capture follows it.
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseOption(LagLimit, "2000")), 20));
        released = HoldAndRelease(app);
        Synthesize(app, "二つ目。", "Second.", Clip(0.5f, 200));
        app.Advance(released + Ms(Shortest + 500) - app.Clock.Now);
        Assert.Equal("not-voiced", (string?)app.Entry(2)["outcome"]);
        app.Acknowledge(2);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(9600, app.ClipFrames().Count);
    }

    [Fact]
    public void An_entry_that_expires_while_the_page_is_gone_replays_not_voiced_and_stays_silent()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseOption(LagLimit, "2000"))));
        StartTranslatingFromPage(app);
        var released = HoldAndRelease(app);
        Synthesize(app, "一つ目。", "First.", Clip(0.25f, 200));

        app.PageFails();
        app.Advance(released + Ms(Shortest + 500) - app.Clock.Now);
        app.PageLoaded();
        var entry = app.Entry(1);
        Assert.Equal("not-voiced", (string?)entry["outcome"]);
        var page = Run(Show(app), Deliver(entry.ToJsonString()));
        Assert.Equal("Not voiced", page.TextOf("entry-1-outcome"));
        Assert.Equal(("一つ目。", "First."), (page.TextOf("entry-1-recognized"), page.TextOf("entry-1-translated")));
        Assert.False(page.Has("entry-1-delay"));

        app.PageSays(page.Posted[page.AcknowledgmentIndex(1, (int)entry["revision"]!)]);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(app.ClipFrames());
        Assert.Equal("not-voiced", (string?)app.Entry(1)["outcome"]);
    }

    [Fact]
    public void A_headphone_test_as_late_as_the_page_limit_plays_on_the_headphones_alone()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.PageLoaded();
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseOption(LagLimit, "2000"))));
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click("start-headphone-test")), 10));
        var released = HoldAndRelease(app);
        Synthesize(app, "一つ目。", "First.", Clip(0.25f, 200));

        app.Advance(released + Ms(Shortest + 1000) - app.Clock.Now);
        Assert.Null(app.Entry(1)["outcome"]);
        app.Acknowledge(1);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.True((bool)app.Entry(1)["isTest"]!);
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Contains(0.25f, Signals.NonSilent(headphones.HandedToEveryStream));
        Assert.Empty(app.ClipFrames());
    }

    [Fact]
    public void In_open_mic_the_page_limit_skips_a_late_utterance_and_voices_an_on_time_one()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal(2, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"), ChooseOption(LagLimit, "2000"))));
        StartTranslatingFromPage(app);

        SayOpenMicSentence(app, microphone);
        Synthesize(app, "一つ目。", "First.", Clip(0.25f, 200));
        app.Advance(Ms(Shortest + 500));
        Assert.Equal("not-voiced", (string?)app.Entry(1)["outcome"]);
        app.Acknowledge(1);

        SayOpenMicSentence(app, microphone);
        Synthesize(app, "二つ目。", "Second.", Clip(0.5f, 200));
        app.Acknowledge(2);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(2)["outcome"]);
        Assert.Equal(Enumerable.Repeat(0.5f, 9600), app.ClipFrames());
    }

    [Fact]
    public void After_a_restart_playback_follows_the_choice_the_page_shows()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseOption(LagLimit, "2000"))));
        }

        using (var restarted = new AppRig(storage: storage))
        {
            Reopen(restarted);
            Assert.Equal("2000", Run(Show(restarted), Click(Outgoing)).SelectedValues[LagLimit]);
            LateUtteranceIs(restarted, notVoiced: true);
            Assert.Equal(1, SendIntents(restarted, Run(Show(restarted), Click(Outgoing), ChooseOption(LagLimit, "none")), 30));
        }

        using var again = new AppRig(storage: storage);
        Reopen(again);
        Assert.Equal("none", Run(Show(again), Click(Outgoing)).SelectedValues[LagLimit]);
        LateUtteranceIs(again, notVoiced: false);
    }

    // Translating from the page, one held sentence whose page acknowledgment comes half a second after the shortest limit.
    private static void LateUtteranceIs(AppRig app, bool notVoiced)
    {
        StartTranslatingFromPage(app);
        var released = HoldAndRelease(app);
        Synthesize(app, "一つ目。", "First.", Clip(0.25f, 200));
        app.Advance(released + Ms(Shortest + 500) - app.Clock.Now);
        app.Acknowledge(1);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(notVoiced ? "not-voiced" : "voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Equal(notVoiced ? 0 : 9600, app.ClipFrames().Count);
    }

    // The saved microphone choice and profile came back from the file; the new run's devices and engine are the rig's.
    private static void Reopen(AppRig app)
    {
        app.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        app.Local.SetReady(true);
        app.Settle();
        app.PageLoaded();
    }

    private static Instant HoldAndRelease(AppRig app)
    {
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(Ms(300));
        var released = app.Clock.Now;
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();

        // Recognition starts once the microphone blocks through the release have arrived.
        app.Advance(Ms(50));
        return released;
    }

    // Speech, then a pause longer than the default pause length, so open mic ends the utterance at the pause.
    private static void SayOpenMicSentence(AppRig app, StandInEndpoint microphone)
    {
        microphone.Feed(Signals.Stereo(SpeechSamples.Vowels(12_288).SelectMany(sample => Enumerable.Repeat(sample, 3)).ToArray()));
        app.Advance(Ms(770));
        Assert.True((bool)app.View["microphoneMeter"]!["capturing"]!);
        app.Advance(Ms(1100));
        Assert.False((bool)app.View["microphoneMeter"]!["capturing"]!);
    }

    private static void Synthesize(AppRig app, string recognized, string translated, SynthesizedClip clip)
    {
        app.Steps.EndRecognize(recognized);
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize(clip);
    }

    private static SynthesizedClip Clip(float level, int milliseconds) => new(Signals.Constant(level, Ms(milliseconds), 48_000), 48_000);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}

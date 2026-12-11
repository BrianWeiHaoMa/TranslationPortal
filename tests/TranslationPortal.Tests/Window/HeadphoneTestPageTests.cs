using System.Text.Json.Nodes;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

public sealed class HeadphoneTestPageTests
{
    [Theory]
    [InlineData(384, 310, true, false)]
    [InlineData(384, 310, true, true)]
    [InlineData(384, 384, true, false)]
    [InlineData(384, 384, true, true)]
    [InlineData(667, 325, true, false)]
    [InlineData(667, 325, true, true)]
    [InlineData(680, 480, true, false)]
    [InlineData(680, 480, true, true)]
    [InlineData(800, 580, true, false)]
    [InlineData(800, 580, true, true)]
    [InlineData(667, 325, false, false)]
    [InlineData(800, 580, false, false)]
    public void Spoken_test_in_the_profiles_dock_is_readable_before_playback(int width, int height, bool edit, bool oversized)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var ready = ShowView(rig);
        var start = HeadlessPage.RunInFrame(width, height, ready, HeadlessPage.Click("start-headphone-test"));
        rig.PageSays(IntentPost(start, "start-headphone-test"));
        var armed = ShowView(rig);
        var beforeHold = rig.Sent.Count;
        rig.Hold();
        rig.Steps.EndRecognize("Good morning");
        var translation = oversized ? string.Join("\n", Enumerable.Range(1, 40).Select(n => $"Line {n}")) : "Hello";
        rig.Steps.EndTranslate(translation);
        rig.Steps.EndSynthesize();
        rig.Settle();

        PageStep[] openEditor = edit
            ? [HeadlessPage.Click("edit-profile-0"), HeadlessPage.Reveal("profile-name"), HeadlessPage.Reveal("save-profile")]
            : [];
        PageStep[] editorChrome = edit && height >= 480
            ? [HeadlessPage.TextInView("profile-editor-title"), HeadlessPage.TextInView("cancel-profile-edit"),
                HeadlessPage.TextInView("save-profile")]
            : [];
        var page = HeadlessPage.RunInFrame(width, height, [
            ready, armed, HeadlessPage.Click("nav-profiles"), .. openEditor,
            .. rig.Sent.Skip(beforeHold).Select(HeadlessPage.Deliver),
            .. editorChrome,
            HeadlessPageInspection.ControlsFit("#session-view", "#cancel, #headphone-test-status"),
            HeadlessPageInspection.ScrollToTranslationEnd("entry-1-translated"),
            HeadlessPage.Reveal(edit ? "save-profile" : "edit-profile-0"),
        ]);
        Assert.Equal(!edit, page.IsHidden("profile-editor"));
        Assert.False(page.IsHidden("headphone-test-status"));
        Assert.Equal(translation, page.TextOf("entry-1-translated").ReplaceLineEndings("\n"));
        var ack = page.AcknowledgmentIndex(1, (int)rig.Entry(1)["revision"]!);
        Assert.True(page.TranslationStartVisibleWhenPosted[ack], "Headphone test acknowledged a clipped first line.");
        if (!oversized)
        {
            Assert.True(page.TranslationVisibleWhenPosted[ack], "Headphone test acknowledged a clipped translation.");
        }
        rig.PageSays(page.Posted[ack]);
        rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
    }

    [Fact]
    public void The_session_offers_one_spoken_test_and_replays_its_controls_meter_and_transcript()
    {
        using var rig = new AppRig(withCable: false);
        var microphone = rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();

        var idle = HeadlessPage.Run(ShowView(rig), HeadlessPage.Click("start-headphone-test"));
        Assert.True(idle.IsShown("start-headphone-test"));
        Assert.True(idle.IsDisabled("cancel"));
        rig.PageSays(IntentPost(idle, "start-headphone-test"));
        Assert.Empty(rig.EntriesSent);
        rig.PageFails();
        rig.PageLoaded();
        var armed = HeadlessPage.Run(ShowView(rig));
        Assert.False(armed.IsShown("start-headphone-test"));
        Assert.False(armed.IsShown("session-readiness"));
        Assert.True(armed.IsShown("headphone-test-status"));
        Assert.Contains("push-to-talk", armed.TextOf("headphone-test-status"), StringComparison.OrdinalIgnoreCase);
        // The test is on but holds nothing a cancel could stop (G12).
        Assert.True(armed.IsDisabled("cancel"));

        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        microphone.Sound = _ => 0.5f;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        var peak = rig.MicrophoneLevelsSent.Last().ToJsonString();
        var held = HeadlessPage.Run(ShowView(rig), HeadlessPage.Deliver(peak));
        Assert.True(held.IsShown("session-microphone-level"));
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        var released = HeadlessPage.Run(ShowView(rig), HeadlessPage.Deliver(peak));
        Assert.False(released.IsShown("session-microphone-level"));

        rig.Steps.EndRecognize("こんにちは");
        rig.Steps.EndTranslate("Hello");
        rig.Steps.EndSynthesize();
        rig.PageFails();
        rig.PageLoaded();
        var waiting = HeadlessPage.Run(ShowView(rig), HeadlessPage.Deliver(rig.Entry(1).ToJsonString()));
        var acknowledgement = Assert.Single(waiting.Posted, message => (string?)JsonNode.Parse(message)!["type"] == "acknowledged");
        Assert.Equal("Test", waiting.TextOf("entry-1-test"));
        Assert.False(waiting.IsDisabled("cancel"));
        rig.PageSays(acknowledgement);
        rig.Advance(TimeSpan.FromMilliseconds(500));

        rig.PageFails();
        rig.PageLoaded();
        var finished = HeadlessPage.Run(ShowView(rig), HeadlessPage.Deliver(rig.Entry(1).ToJsonString()));
        Assert.Equal("Test", finished.TextOf("entry-1-test"));
        Assert.Equal("Voiced", finished.TextOf("entry-1-outcome"));
        Assert.Equal("こんにちは", finished.TextOf("entry-1-recognized"));
        Assert.Equal("Hello", finished.TextOf("entry-1-translated"));
        Assert.True(finished.IsShown("entry-1-delay"));
        // The test stays on after its utterance (G29): the head's switch can turn it off; with nothing left to stop,
        // Cancel speech is not offered (G12).
        Assert.True(finished.IsShown("headphone-test-switch"));
        Assert.False(finished.IsShown("start-headphone-test"));
        Assert.True(finished.IsDisabled("cancel"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_test_refusal_names_headphones_and_explains_how_to_resume_after_reload(bool previouslyChosen)
    {
        using var rig = new AppRig(withCable: false);
        rig.MakeEverythingPresent();
        if (previouslyChosen)
        {
            rig.MakeHeadphonesPresent().Remove();
        }

        rig.PageLoaded();
        var page = HeadlessPage.Run(ShowView(rig));
        // Unavailable on the empty transcript, it says what it needs.
        Assert.True(page.IsDisabled("start-headphone-test"));
        Assert.Contains("Headphones", page.TextOf("start-headphone-test-reason"), StringComparison.Ordinal);
        rig.PageSays("""{"type":"intent","id":1,"name":"start-headphone-test","arguments":{}}""");
        rig.PageFails();
        rig.PageLoaded();

        var refused = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), ShowView(rig));
        Assert.True(refused.IsShown("headphone-test-refusal"));
        var words = refused.TextOf("headphone-test-refusal-items");
        Assert.Contains("headphones", words, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(previouslyChosen ? "Connect" : "Choose", words, StringComparison.Ordinal);
        Assert.DoesNotContain("VB-CABLE", words, StringComparison.OrdinalIgnoreCase);

        rig.MakeHeadphonesPresent();
        var ready = HeadlessPage.Run(ShowView(rig), HeadlessPageInspection.PointerClick("#headphone-test-refusal .message-retry:not([hidden])"));
        var retry = JsonNode.Parse(IntentPost(ready, "start-headphone-test"))!.AsObject();
        retry["id"] = 2;
        rig.PageSays(retry.ToJsonString());
        Assert.True((bool)rig.View["headphoneTest"]!["active"]!);
    }

    [Fact]
    public void The_sessions_cancel_button_leaves_a_test_that_has_not_yet_captured_on()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var start = HeadlessPage.Run(ShowView(rig), HeadlessPage.Click("start-headphone-test"));
        rig.PageSays(IntentPost(start, "start-headphone-test"));
        // With nothing to stop or discard the control is not offered, and a cancel that arrives anyway, as the hotkey's
        // can, changes nothing: the test stays on (G12, G29).
        Assert.True(HeadlessPage.Run(ShowView(rig)).IsDisabled("cancel"));
        Assert.True((bool)rig.PageAsks(2, "cancel")["accepted"]!);
        Assert.Empty(rig.EntriesSent);
        var stillOn = HeadlessPage.Run(ShowView(rig));
        Assert.True(stillOn.IsDisabled("cancel"));
        Assert.True(stillOn.IsShown("headphone-test-status"));
        rig.Hold();
        Assert.True((bool)rig.Entry(1)["isTest"]!);
    }

    [Fact]
    public async Task The_transcript_switch_ends_a_test_while_preparation_is_pending()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        using var preparation = rig.Local.HoldPreparation();
        var start = HeadlessPage.Run(ShowView(rig), HeadlessPage.Click("start-headphone-test"));
        rig.PageSays(IntentPost(start, "start-headphone-test"));
        var abandoned = await preparation.Entered.WaitAsync(EventWait.Limit);

        // Until prepared the test is not on, so a cancel leaves its preparation alone (G12); the switch turns it off (G29).
        Assert.True((bool)rig.PageAsks(2, "cancel")["accepted"]!);
        Assert.False(abandoned.IsCancellationRequested);
        var page = HeadlessPage.Run(ShowView(rig), HeadlessPage.Click("headphone-test-switch"));
        Assert.True(page.IsDisabled("cancel"));
        Assert.False(page.IsShown("start-headphone-test"));
        Assert.DoesNotContain("Hold your push-to-talk", page.TextOf("headphone-test-status"), StringComparison.OrdinalIgnoreCase);
        var posted = JsonNode.Parse(IntentPost(page, "stop-headphone-test"))!.AsObject();
        posted["id"] = 3;
        rig.PageSays(posted.ToJsonString());
        Assert.True(abandoned.IsCancellationRequested);
        preparation.Finish();
        rig.Hold();
        Assert.Empty(rig.EntriesSent);
        Assert.False((bool)rig.View["headphoneTest"]!["active"]!);
    }

    [Fact]
    public async Task A_translating_request_ends_the_pending_spoken_test_when_the_mode_changes()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        using var test = rig.Local.HoldPreparation();
        rig.PageSays("""{"type":"intent","id":1,"name":"start-headphone-test","arguments":{}}""");
        var preparing = await test.Entered.WaitAsync(EventWait.Limit);
        using var translating = rig.Local.HoldPreparation();
        Assert.True((bool)rig.PageAsks("translating", id: 2)["accepted"]!);

        Assert.False(preparing.IsCancellationRequested);
        Assert.Equal("off", rig.Mode);
        var page = HeadlessPage.Run(ShowView(rig));
        Assert.True(page.IsShown("headphone-test-status"));
        Assert.False(page.IsShown("start-headphone-test"));
        Assert.True(page.IsDisabled("cancel"));

        test.Finish();
        rig.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
        page = HeadlessPage.Run(ShowView(rig));
        Assert.False(page.IsShown("headphone-test-status"));
        Assert.False(page.IsShown("start-headphone-test"));
    }

    [Fact]
    public void Both_refusals_fit_without_crowding_out_the_session_controls()
    {
        using var rig = new AppRig(withCable: false);
        var longName = string.Concat(Enumerable.Repeat("Disconnected USB audio endpoint ", 8)).TrimEnd();
        Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice("missing-microphone", longName)).IsSaved);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice("missing-headphones", longName)).IsSaved);
        rig.PageLoaded();
        Assert.False((bool)rig.PageAsks("translating")["accepted"]!);
        rig.PageSays("""{"type":"intent","id":2,"name":"start-headphone-test","arguments":{}}""");

        var shown = HeadlessPage.RunAtSize(800, 560, ShowView(rig));
        Assert.False(shown.IsHidden("headphone-test-refusal"));
        Assert.False(shown.IsHidden("refusal"));
        Assert.False(shown.IsShown("start-headphone-test"));
    }

    [Fact]
    public void An_interrupted_test_and_a_refused_switch_are_both_replayed_after_page_recovery()
    {
        using var rig = new AppRig(withCable: false);
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var ready = HeadlessPage.Run(ShowView(rig), HeadlessPage.Click("start-headphone-test"));
        rig.PageSays(IntentPost(ready, "start-headphone-test"));
        rig.PageFails();
        rig.Tap(KeyboardKey.F9);
        headphones.Remove();
        rig.Settle();
        rig.PageLoaded();

        var recovered = HeadlessPage.Run(ShowView(rig));
        Assert.False(recovered.IsHidden("headphone-test-refusal"));
        Assert.False(recovered.IsHidden("refusal"));
        Assert.Contains("headphones", recovered.TextOf("headphone-test-refusal-items"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("VB-CABLE", recovered.TextOf("refusal-items"), StringComparison.Ordinal);

        Assert.True((bool)rig.PageAsks("off", id: 2)["accepted"]!);
        var stillOff = HeadlessPage.Run(ShowView(rig));
        Assert.False(stillOff.IsHidden("headphone-test-refusal"));
    }

    private static PageStep ShowView(AppRig rig) => HeadlessPage.Deliver(rig.View.ToJsonString());

    private static string IntentPost(PageRun page, string name) =>
        Assert.Single(page.Posted, message => (string?)JsonNode.Parse(message)!["name"] == name);
}

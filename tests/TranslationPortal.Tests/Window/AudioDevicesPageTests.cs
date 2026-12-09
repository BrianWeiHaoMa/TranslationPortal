using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class AudioDevicesPageTests
{
    private const string Devices = "audio-devices-view";
    private const string TranscriptPane = "session-view";
    private const string OpenDevices = "nav-audio-devices";
    private const string OpenSession = "nav-session";
    private const string Microphone = "microphone-choice";
    private const string Headphones = "headphones-choice";
    private const string TestSound = "headphone-test";
    private const string Feedback = "headphone-test-feedback";

    [Fact]
    public void Selecting_a_device_posts_its_identifier_and_changes_the_shown_choice_only_when_saved()
    {
        using var rig = new AppRig();
        var old = rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var next = rig.Edge.AddMicrophone("second-mic", old.Endpoint.Name);
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();
        var initial = rig.Sent.Select(Deliver).ToArray();
        PageStep[] select = [.. initial, Click(OpenDevices), ChooseOption(Microphone, next.Endpoint.Id)];

        var pending = Run(select);
        Assert.True(pending.IsShown(Devices));
        // Idle non-Session views use the full view width instead of showing an empty transcript sidebar; live sessions and entries unhide the dock.
        Assert.False(pending.IsShown(TranscriptPane));
        Assert.Equal(old.Endpoint.Id, pending.SelectedValues[Microphone]);
        var ask = Assert.Single(Posts(pending, "intent"));
        Assert.Equal("choose-microphone", (string?)ask["name"]);
        var args = ask["arguments"]!.AsObject();
        Assert.Single(args);
        Assert.Equal(next.Endpoint.Id, (string?)args["endpointId"]);

        var start = rig.Sent.Count;
        rig.PageSays(ask.ToJsonString());
        rig.Settle();
        var saved = Run([.. select, .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.Equal(next.Endpoint.Id, saved.SelectedValues[Microphone]);
        Assert.True(next.Stream!.IsRunning);
        Assert.False(old.Stream!.IsRunning);
        Assert.Equal((string?)rig.View["headphones"]!["endpointId"], saved.SelectedValues[Headphones]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failed_save_keeps_the_previous_selection_on_screen(bool blockReplace)
    {
        using var rig = new AppRig();
        var old = rig.MakeEverythingPresent();
        var next = rig.Edge.AddMicrophone("unsaved-mic", "New microphone");
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();
        PageStep[] select = [.. rig.Sent.Select(Deliver), Click(OpenDevices), ChooseOption(Microphone, next.Endpoint.Id)];
        var ask = Assert.Single(Posts(Run(select), "intent"));
        var start = rig.Sent.Count;
        using (blockReplace
            ? File.Open(Path.Combine(rig.Settings.Folder, SettingsStore.FileName), FileMode.Open, FileAccess.Read, FileShare.Read)
            : rig.DenyCreatingSettingsFiles())
        {
            rig.PageSays(ask.ToJsonString());
        }

        var page = Run([.. select, .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.True(page.IsShown("save-feedback"));
        Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Equal(old.Endpoint.Id, page.SelectedValues[Microphone]);
        Assert.True(old.Stream!.IsRunning);
        Assert.Null(next.Stream);
    }

    [Fact]
    public void A_denied_microphone_save_is_visible_on_session_when_the_user_leaves_devices_before_the_answer()
    {
        using var rig = new AppRig();
        var old = rig.MakeEverythingPresent();
        var next = rig.Edge.AddMicrophone("denied-mic", "Another microphone");
        rig.PageLoaded();
        PageStep[] select = [.. rig.Sent.Select(Deliver), Click(OpenDevices), ChooseOption(Microphone, next.Endpoint.Id)];
        var ask = Assert.Single(Posts(Run(select), "intent"));
        var before = rig.Sent.Count;
        using (rig.DenyCreatingSettingsFiles())
        {
            rig.PageSays(ask.ToJsonString());
        }

        var page = Run([.. select, Click(OpenSession), .. rig.Sent.Skip(before).Select(Deliver)]);
        Assert.True(page.IsShown(TranscriptPane));
        Assert.True(page.IsShown("microphone-name"));
        Assert.False(page.IsShown(Devices));
        Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.True(page.IsShown("save-feedback"));
        Assert.Equal(old.Endpoint.Id, page.SelectedValues[Microphone]);
        Assert.Equal(old.Endpoint.Id, rig.Settings.Current.Microphone?.Id);
    }

    [Fact]
    public void Recovering_before_receipt_shows_the_denied_save_without_answering_or_replaying_the_old_intent()
    {
        using var rig = new AppRig();
        var old = rig.MakeEverythingPresent();
        var next = rig.Edge.AddMicrophone("denied-mic", "Another microphone");
        rig.PageLoaded();
        PageStep[] select = [.. rig.Sent.Select(Deliver), Click(OpenDevices), ChooseOption(Microphone, next.Endpoint.Id)];
        var ask = Assert.Single(Posts(Run(select), "intent"));
        var before = rig.Sent.Count;
        using var deny = rig.DenyCreatingSettingsFiles();
        rig.WindowThread.Run(() =>
        {
            rig.Host.Receive(ask.ToJsonString());
            rig.Host.PageFailed(() => { });
            rig.Host.Receive("""{"type":"loaded"}""");
        });
        rig.Settle();

        Assert.True(SpinWait.SpinUntil(
            () => rig.Sent.Skip(before).Any(text => text.Contains("could not be saved", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(2)), "The recovered page received no save refusal.");
        var page = Run([.. rig.Sent.Skip(before).Select(Deliver)]);
        Assert.True(page.IsShown("save-feedback"));
        Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Empty(Posts(page, "intent"));
        Assert.DoesNotContain(rig.Sent.Skip(before), text => (string?)JsonNode.Parse(text)?["type"] == "answer");
        Assert.Equal(old.Endpoint.Id, rig.Settings.Current.Microphone?.Id);
        Assert.Equal(old.Endpoint.Id, page.SelectedValues[Microphone]);
    }

    [Fact]
    public void Saving_an_engine_does_not_hide_a_denied_device_save_from_the_recovered_page()
    {
        using var rig = new AppRig();
        var old = rig.MakeEverythingPresent();
        var next = rig.Edge.AddMicrophone("denied-mic", "Another microphone");
        rig.PageLoaded();
        PageStep[] select = [.. rig.Sent.Select(Deliver), Click(OpenDevices), ChooseOption(Microphone, next.Endpoint.Id)];
        var ask = Assert.Single(Posts(Run(select), "intent"));
        using (rig.DenyCreatingSettingsFiles())
        {
            rig.PageSays(ask.ToJsonString());
        }

        // Only a ready engine can be chosen from the page.
        rig.Gemini.SetReady(true);
        rig.PageChoosesEngine(EngineName.Gemini, 72);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        rig.PageFails();
        var before = rig.Sent.Count;
        rig.PageLoaded();

        var page = Run([.. rig.Sent.Skip(before).Select(Deliver)]);
        Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
        // "confirmations as short-lived toasts": a reloaded page shows no confirmation of a save made before it.
        Assert.DoesNotContain("Gemini selected", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"toast\"", page.Dom, StringComparison.Ordinal);
        Assert.Equal("Gemini", page.TextOf("engine-name"));
        Assert.Equal(old.Endpoint.Id, page.SelectedValues[Microphone]);
    }

    [Fact]
    public void A_live_option_appears_disappears_and_matches_a_stored_name_only_when_the_match_is_unique()
    {
        using var rig = new AppRig();
        const string name = "Saved microphone <USB>";
        Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice("gone", name)).IsSaved);
        var path = Path.Combine(rig.Settings.Folder, SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();
        var initial = rig.Sent.Select(Deliver).ToArray();
        var start = rig.Sent.Count;
        var missing = Run([.. initial, Click(OpenDevices)]);
        Assert.Contains(name, missing.TextOf(Microphone), StringComparison.Ordinal);
        Assert.Contains("Missing", missing.TextOf("microphone-status"), StringComparison.Ordinal);

        var match = rig.Edge.AddMicrophone("match", name);
        rig.Settle();
        var connected = Run([.. initial, Click(OpenDevices), .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.Equal("match", connected.SelectedValues[Microphone]);
        Assert.True(match.Stream!.IsRunning);
        Assert.True((bool)rig.View["microphone"]!["present"]!);

        match.FailStream();
        rig.Settle();
        var failed = Run([.. initial, Click(OpenDevices), .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.Equal("", failed.SelectedValues[Microphone]);
        Assert.Contains(name + " · not working", failed.TextOf(Microphone), StringComparison.Ordinal);
        Assert.Contains("Missing", failed.TextOf("microphone-status"), StringComparison.Ordinal);
        Assert.False((bool)rig.View["microphone"]!["present"]!);

        match.Remove();
        rig.Settle();
        var lost = Run([.. initial, Click(OpenDevices), .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.DoesNotContain("value=\"match\"", lost.Dom, StringComparison.Ordinal);
        Assert.Contains(name, lost.TextOf(Microphone), StringComparison.Ordinal);
        Assert.Empty(Posts(lost, "intent"));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void The_test_button_plays_only_on_the_chosen_headphones_and_shows_a_refusal_after_removal()
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        var other = rig.MakeHeadphonesPresent();
        var headphones = rig.Edge.AddHeadphones("other-id", "Test headphones", StandInAudioEdge.Mono48k);
        rig.PageLoaded();
        PageStep[] choose = [.. rig.Sent.Select(Deliver), Click(OpenDevices), ChooseOption(Headphones, headphones.Endpoint.Id)];
        var selection = Assert.Single(Posts(Run(choose), "intent"));
        var selectedAt = rig.Sent.Count;
        Assert.Equal("choose-headphones", (string?)selection["name"]);
        rig.PageSays(selection.ToJsonString());
        rig.Settle();

        PageStep[] click = [.. choose, .. rig.Sent.Skip(selectedAt).Select(Deliver), Click(TestSound)];
        var page = Run(click);
        Assert.Equal(headphones.Endpoint.Id, page.SelectedValues[Headphones]);
        var ask = Posts(page, "intent").Last();
        Assert.Equal("play-headphone-test", (string?)ask["name"]);
        var start = rig.Sent.Count;
        rig.PageSays(ask.ToJsonString());
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(Signals.NonSilent(other.HandedToEveryStream));
        Assert.Empty(rig.ClipFrames());

        // The button is offered only while the headphones are present, so the refusal comes from a click made just before
        // they went missing.
        PageStep[] again = [.. click, .. rig.Sent.Skip(start).Select(Deliver), Click(TestSound)];
        var second = Posts(Run(again), "intent").Last();
        Assert.Equal("play-headphone-test", (string?)second["name"]);
        var removed = rig.Sent.Count;
        headphones.Remove();
        rig.Settle();
        rig.PageSays(second.ToJsonString());
        var refused = Run([.. again, .. rig.Sent.Skip(removed).Select(Deliver)]);
        // Beside the button, which the default window shows only after scrolling: AudioFeedbackPageTests sees it in view.
        Assert.Contains("is-error", refused.Dom.Split($"id=\"{Feedback}\"")[0].Split('<')[^1], StringComparison.Ordinal);
        Assert.Contains("headphones", refused.TextOf(Feedback), StringComparison.OrdinalIgnoreCase);
        Assert.True(refused.IsDisabled(TestSound));
        var samplesBeforeReturn = headphones.HandedToEveryStream.Length;
        headphones.Return();
        rig.Advance(TimeSpan.FromSeconds(1));
        var afterReturn = headphones.HandedToEveryStream[samplesBeforeReturn..];
        Assert.NotEmpty(afterReturn);
        Assert.All(afterReturn, sample => Assert.Equal(0, sample));
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public async Task Audio_devices_keeps_the_engine_setback_and_outgoing_status_visible_as_hotkeys_act()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var initial = rig.Sent.Select(Deliver).ToArray();
        var start = rig.Sent.Count;
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Tap(KeyboardKey.F9);

        var off = Run([.. initial, Click(OpenDevices), .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.True(off.IsShown(Devices));
        Assert.True(off.IsShown("virtual-microphone-rail"));
        Assert.True(off.IsShown("engine-name"));
        Assert.True(off.IsShown("engine-kind"));
        Assert.Equal("Gemini", off.TextOf("engine-name"));
        Assert.Equal("Cloud", off.TextOf("engine-kind"));
        Assert.Equal(["off"], off.ModesPressed());
        Assert.True(off.IsShown("refusal"));
        Assert.Contains("Enter an API key", off.TextOf("refusal-items"), StringComparison.Ordinal);

        rig.MakeEverythingPresent();
        using var selectingLocal = rig.Local.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        await selectingLocal.Entered.WaitAsync(EventWait.Limit);
        Assert.Equal("gemini", (string?)rig.View["engine"]!["name"]);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Settle();
        selectingLocal.Finish();
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "local");
        rig.Tap(KeyboardKey.F9);
        var translating = Run([.. initial, Click(OpenDevices), .. rig.Sent.Skip(start).Select(Deliver)]);
        Assert.True(translating.IsShown(Devices));
        Assert.Equal(["translating"], translating.ModesPressed());
        Assert.True(translating.IsShown("outgoing-now"));
        Assert.Contains("your own voice", translating.TextOf("outgoing-now"), StringComparison.Ordinal);
        Assert.False(translating.IsShown("refusal"));
        Assert.Equal("Local", translating.TextOf("engine-kind"));
    }

    [Fact]
    public void Audio_devices_shows_the_words_before_acknowledging_each_translation_even_after_navigation()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        var initial = rig.Sent.Select(Deliver).ToArray();
        var start = rig.Sent.Count;
        rig.Tap(KeyboardKey.F9);
        rig.Hold();
        rig.Steps.EndRecognize("一つ目");
        rig.Steps.EndTranslate("The first");
        rig.Steps.EndSynthesize();
        var startSecond = rig.Sent.Count;
        rig.Hold();
        rig.Steps.EndRecognize("二つ目");
        var translationPending = rig.Sent.Count;
        rig.Steps.EndTranslate("The second");
        rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(rig.ClipFrames());

        PageStep[] throughPending = [
            .. initial, Click(OpenDevices), .. rig.Sent.Skip(start).Take(startSecond - start).Select(Deliver),
            Click(OpenSession), .. rig.Sent.Skip(startSecond).Take(translationPending - startSecond).Select(Deliver),
            Click(OpenDevices),
        ];
        var page = RunAtSize(800, 560, [.. throughPending, .. rig.Sent.Skip(translationPending).Select(Deliver)]);
        Assert.True(page.IsShown(Devices));
        Assert.Equal([1, 2], page.RowNumbers());
        for (var number = 1; number <= 2; number++)
        {
            var latest = rig.Entry(number);
            var acknowledged = page.AcknowledgmentIndex(number, (int)latest["revision"]!);
            Assert.Contains((string)latest["translated"]!, page.ShownWhenPosted[acknowledged], StringComparison.Ordinal);
            rig.PageSays(page.Posted[acknowledged]);
        }
        Assert.True(page.IsShown("entry-2-translated"));

        rig.Advance(TimeSpan.FromSeconds(2));
        Assert.NotEmpty(rig.ClipFrames());
        var back = Run([.. throughPending, .. rig.Sent.Skip(translationPending).Select(Deliver), Click(OpenSession)]);
        Assert.True(back.IsShown(TranscriptPane));
        Assert.False(back.IsShown(Devices));
        Assert.Equal([1, 2], back.RowNumbers());
        Assert.Equal("The first", back.TextOf("entry-1-translated"));
        Assert.Equal("The second", back.TextOf("entry-2-translated"));
        Assert.Equal("Voiced", back.TextOf("entry-1-outcome"));
        Assert.Equal("Voiced", back.TextOf("entry-2-outcome"));
    }

    [Fact]
    public void A_missing_chosen_microphone_reads_not_connected_in_red_and_counts_the_others_connected()
    {
        using var rig = new AppRig();
        var chosen = rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        chosen.Remove();
        rig.Settle();
        rig.PageLoaded();
        var none = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices),
            ReadStyle("#microphone-choice", "border-top-color"), ReadStyle("#headphones-choice", "border-top-color")]);
        Assert.Equal("", none.SelectedValues[Microphone]);
        Assert.Contains(">" + AppRig.MicrophoneName + " · not connected<", none.TextOf(Microphone), StringComparison.Ordinal);
        Assert.Matches("<select[^>]*class=\"[^\"]*is-missing", Regex.Match(none.Dom, "<select[^>]*id=\"microphone-choice\"[^>]*>").Value);
        Assert.NotEqual(none.Styles["#headphones-choice border-top-color"], none.Styles["#microphone-choice border-top-color"]);
        Assert.Equal("No other microphones are connected. Check the connection.", none.TextOf("microphone-missing-hint"));

        var start = rig.Sent.Count;
        rig.Edge.AddMicrophone("other-1", "Desk microphone");
        rig.Settle();
        var one = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices)]);
        Assert.Equal("1 other microphone is connected. Choose it, or check the connection.", one.TextOf("microphone-missing-hint"));
        Assert.Contains(">" + AppRig.MicrophoneName + " · not connected<", one.TextOf(Microphone), StringComparison.Ordinal);

        rig.Edge.AddMicrophone("other-2", "Webcam microphone");
        rig.Settle();
        var two = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices)]);
        Assert.Equal("2 other microphones are connected. Choose one, or check the connection.", two.TextOf("microphone-missing-hint"));
        Assert.True(rig.Sent.Count > start);
    }

    [Fact]
    public void The_disabled_test_sound_says_why_dimmed_and_never_over_a_newer_answer()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        var unchosen = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices),
            ReadStyle("#headphone-test", "border-top-style"), ReadStyle("#headphone-test", "opacity")]);
        Assert.True(unchosen.IsDisabled(TestSound));
        Assert.Equal("Choose headphones first.", unchosen.TextOf(Feedback));
        Assert.Equal("solid", unchosen.Styles["#headphone-test border-top-style"]);
        Assert.Equal("0.5", unchosen.Styles["#headphone-test opacity"]);

        var headphones = rig.MakeHeadphonesPresent();
        var present = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices)]);
        Assert.False(present.IsDisabled(TestSound));
        Assert.Equal("", present.TextOf(Feedback));

        // A refusal answered after the headphones went is newer than the reason, and stays.
        var gone = rig.View.DeepClone();
        gone["headphones"]!["present"] = false;
        var refused = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices), Click(TestSound), Deliver(gone.ToJsonString()),
            Deliver("""{"type":"answer","id":1,"accepted":false,"reason":"The test sound could not play.","coveredBySetback":false}""")]);
        Assert.Equal("The test sound could not play.", refused.TextOf(Feedback));
        Assert.True(refused.IsDisabled(TestSound));

        headphones.Remove();
        rig.Settle();
        var missing = Run([.. rig.Sent.Select(Deliver), Click(OpenDevices)]);
        Assert.True(missing.IsDisabled(TestSound));
        Assert.Equal("Connect your headphones first.", missing.TextOf(Feedback));
    }

    private static IEnumerable<JsonObject> Posts(PageRun page, string type) =>
        page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(post => (string?)post["type"] == type);
}

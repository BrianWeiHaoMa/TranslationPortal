using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class OutgoingPageTests
{
    [Fact]
    public void Outgoing_choices_read_back_in_seconds_and_percent_after_navigation_reload_and_restart()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.PageLoaded();
            var defaults = Run(Show(app), Click(Outgoing));
            AssertValues(defaults, "push-to-talk", "0.8", "15", "100", "0", "0");

            var edit = Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"),
                ChangeValue(Pause, "0.201"), ChangeValue(Maximum, "2.375"),
                ChangeValue(Voice, "71.5"), ChangeValue(Original, "30"), ChangeValue(MonitorVolume, "42"));
            AssertValues(edit, "push-to-talk", "0.8", "15", "100", "0", "0");
            Assert.Equal(6, SendIntents(app, edit));
            var saved = app.Settings.Current;
            Assert.Equal((OutgoingCaptureStyle.OpenMic, 201, 2375),
                (saved.OutgoingCaptureStyle, saved.OpenMicPauseMilliseconds, saved.OpenMicMaximumMilliseconds));
            Assert.Equal((0.715, 0.30, 0.42), (saved.OutgoingVoiceVolume, saved.OutgoingOriginalVolume, saved.MonitorVolume));

            var navigated = Run(Show(app), Click(Outgoing), Click("nav-session"), Click(Outgoing));
            AssertValues(navigated, "open-mic", "0.201", "2.375", "71.5", "30", "42");

            app.PageFails();
            app.PageLoaded();
            AssertValues(Run(Show(app), Click(Outgoing)), "open-mic", "0.201", "2.375", "71.5", "30", "42");
        }

        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        Assert.Equal("off", restarted.Mode);
        Assert.Empty(restarted.EntriesSent);
        AssertValues(Run(Show(restarted), Click(Outgoing)), "open-mic", "0.201", "2.375", "71.5", "30", "42");
    }

    [Fact]
    public void Every_control_fits_or_scrolls_into_view_at_the_minimum_window_size()
    {
        using var app = new AppRig();
        app.PageLoaded();
        string[] ids = [StylePushToTalk, StyleOpenMic, Pause, Maximum, Voice, Original, MonitorVolume];
        var page = RunAtSize(800, 560, [Show(app), Click(Outgoing),
            .. ids.SelectMany(id => new[] { Reveal(id), WithinViewport(id) })]);
        AssertValues(page, "push-to-talk", "0.8", "15", "100", "0", "0");
    }

    [Fact]
    public void A_save_view_preserves_a_newer_timing_edit_until_the_field_is_committed()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var firstView = Show(app);
        var before = app.Sent.Count;
        var save = ChangeValue(Pause, "0.201");
        Assert.Equal(1, SendIntents(app, Run(firstView, Click(Outgoing), save)));

        var page = Run([firstView, Click(Outgoing), save, FocusId(Pause), TypeIn(Pause, "0.350"),
            .. app.Sent.Skip(before).Select(Deliver), CommitValue(Pause)]);
        Assert.Equal(["201", "350"], Intents(page).Select(message => (string?)JsonNode.Parse(message)!["arguments"]!["value"]));
        app.PageSays(Intents(page).Last());
        Assert.True((bool)Answer(app, 2)["accepted"]!);
        Assert.Equal(350, app.Settings.Current.OpenMicPauseMilliseconds);
    }

    [Fact]
    public void Repeated_number_steps_can_be_committed_as_one_edit()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = Run(Show(app), Click(Outgoing), StepValueUp(Pause), StepValueUp(Pause), StepValueUp(Pause), CommitValue(Pause, enter: true));
        Assert.Equal(1, SendIntents(app, page));
        Assert.Equal(803, app.Settings.Current.OpenMicPauseMilliseconds);
    }

    [Fact]
    public void Changing_a_number_without_focus_still_saves_the_value()
    {
        using var app = new AppRig();
        app.PageLoaded();

        // An accessibility value action can dispatch input and change without focusing the field.
        var page = Run(Show(app), Click(Outgoing), SetValueWithoutFocus(Pause, "0.201"));
        Assert.Equal(1, SendIntents(app, page));
        Assert.Equal(201, app.Settings.Current.OpenMicPauseMilliseconds);
    }

    [Fact]
    public void Saving_a_number_while_leaving_a_field_does_not_insert_a_banner_above_the_test_button()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var before = app.Sent.Count;
        PageStep[] edit = [Show(app), Click(Outgoing), ChangeValue(Pause, "0.201")];
        Assert.Equal(1, SendIntents(app, RunAtSize(800, 560, edit)));

        var saved = RunAtSize(800, 560, [.. edit, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.Equal("0.201", saved.FieldValues[Pause]);
        Assert.True(saved.IsHidden("save-feedback"));
        Assert.False(saved.IsDisabled("start-headphone-test"));
    }

    [Fact]
    public void Out_of_range_percentages_are_refused_and_a_correction_can_keep_the_saved_value()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.Equal(2, SendIntents(app, Run(Show(app), Click(Outgoing), ChangeValue(Original, "50"), ChangeValue(Voice, "40")), 10));
        // Out-of-range percentages show their error while focused and revert cleanly on blur.
        var invalidOriginal = Run(Show(app), Click(Outgoing), FocusId(Original), TypeIn(Original, "-1e-322"), CommitValue(Original, enter: true));
        Assert.Empty(Intents(invalidOriginal));
        Assert.True(invalidOriginal.IsShown(Original + "-error"));
        Assert.True(invalidOriginal.IsHidden("save-feedback"));

        var invalidVoice = Run(Show(app), Click(Outgoing), FocusId(Voice), TypeIn(Voice, "100.00000000000001"), CommitValue(Voice, enter: true));
        Assert.Empty(Intents(invalidVoice));
        Assert.True(invalidVoice.IsShown(Voice + "-error"));
        Assert.True(invalidVoice.IsHidden("save-feedback"));

        var blurred = Run(Show(app), Click(Outgoing), ChangeValue(Original, "-1e-322"), ChangeValue(Voice, "100.00000000000001"));
        Assert.Empty(Intents(blurred));
        Assert.Equal("50", blurred.FieldValues[Original]);
        Assert.Equal("40", blurred.FieldValues[Voice]);
        Assert.True(blurred.IsHidden(Original + "-error"));
        Assert.True(blurred.IsHidden(Voice + "-error"));

        var corrected = Run(Show(app), Click(Outgoing),
            FocusId(Original), TypeIn(Original, "-1e-322"), TypeIn(Original, "50.0"), CommitValue(Original),
            FocusId(Voice), TypeIn(Voice, "100.00000000000001"), TypeIn(Voice, "40.0"), CommitValue(Voice));
        Assert.Equal(2, SendIntents(app, corrected, firstId: 20));
        Assert.True(corrected.IsHidden(Original + "-error"));
        Assert.True(corrected.IsHidden(Voice + "-error"));
        Assert.Equal((0.5, 0.4), (app.Settings.Current.OutgoingOriginalVolume, app.Settings.Current.OutgoingVoiceVolume));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_refused_style_save_keeps_push_to_talk_without_a_replacement_view(bool denyCreate)
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        var microphone = app.MakeEverythingPresent(new(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);
        var path = storage.File(SettingsStore.FileName);
        var savedBefore = File.ReadAllBytes(path);
        var shown = Show(app);
        var before = app.Sent.Count;
        var attempt = Run(shown, Click(Outgoing), ChooseCaptureStyle("open-mic"));
        var posted = Assert.Single(Intents(attempt));
        using (denyCreate ? app.DenyCreatingSettingsFiles() : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            app.PageSays(posted);
        }
        Assert.Equal(savedBefore, File.ReadAllBytes(path));
        var refusal = Answer(app, 1);
        Assert.False((bool)refusal["accepted"]!);
        const string saveFailure = "The change could not be saved.";
        Assert.Equal(saveFailure, (string?)refusal["reason"]);
        var replies = app.Sent.Skip(before).ToArray();
        Assert.DoesNotContain(replies, item => (string?)JsonNode.Parse(item)!["type"] == WindowMessages.ViewType);
        var replay = Run([shown, Click(Outgoing), ChooseCaptureStyle("open-mic"), .. replies.Select(Deliver)]);
        Assert.Equal("push-to-talk", SelectedCaptureStyle(replay));
        Assert.True(replay.IsShown("save-feedback"));
        Assert.Equal(saveFailure, replay.TextOf("save-feedback-text"));

        var speech = SpeechSamples.Vowels(2 * CapturedBlock.SampleRate);
        microphone.Feed(speech);
        app.Advance(TimeSpan.FromSeconds(4));
        Assert.Empty(app.EntriesSent);
        app.Keyboard.Down(KeyboardKey.F8);
        app.Advance(TimeSpan.FromMilliseconds(100));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Single(app.Steps.Given<RecognizeGiven>());
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, app.Settings.Current.OutgoingCaptureStyle);
    }

    [Fact]
    public void The_session_reports_the_effective_style_during_a_held_to_open_mic_change()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);
        app.Keyboard.Down(KeyboardKey.F8);
        app.Advance(TimeSpan.FromMilliseconds(100));
        var edit = Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"));
        Assert.Equal(1, SendIntents(app, edit));

        var pending = Run(Show(app), Click(Outgoing), Click("nav-session"));
        Assert.Equal("open-mic", SelectedCaptureStyle(pending));
        Assert.Contains("push-to-talk", pending.TextOf(CaptureStatus), StringComparison.OrdinalIgnoreCase);
        app.Keyboard.Up(KeyboardKey.F8);
        app.Advance(TimeSpan.FromMilliseconds(100));
        var active = Run(Show(app), Click(Outgoing), Click("nav-session"));
        Assert.Contains("open mic", active.TextOf(CaptureStatus), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_armed_test_waits_for_the_capture_handoff_before_prompting_for_a_hold()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"))));
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click("start-headphone-test")), 10));
        Assert.Contains("Speak", Run(Show(app)).TextOf("headphone-test-status"), StringComparison.Ordinal);

        // The armed detector is still waiting for the audio block that reaches the save instant.
        app.Clock.Advance(TimeSpan.FromMilliseconds(5));
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseCaptureStyle("push-to-talk")), 20));
        var waiting = Run(Show(app)).TextOf("headphone-test-status");
        Assert.Contains("Switching to Push-to-talk", waiting, StringComparison.Ordinal);
        Assert.DoesNotContain("speak", waiting, StringComparison.OrdinalIgnoreCase);

        app.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Contains("Hold your push-to-talk key", Run(Show(app)).TextOf("headphone-test-status"), StringComparison.Ordinal);
    }

    private static void AssertValues(PageRun page, string style, string pause, string maximum, string voice, string original, string monitor)
    {
        Assert.Equal(style, SelectedCaptureStyle(page));
        Assert.Equal(pause, page.FieldValues[Pause]);
        Assert.Equal(maximum, page.FieldValues[Maximum]);
        Assert.Equal(voice, page.FieldValues[Voice]);
        Assert.Equal(original, page.FieldValues[Original]);
        Assert.Equal(monitor, page.FieldValues[MonitorVolume]);
    }
}

using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeardCues;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Hotkeys assigned, cleared and the mode sounds silenced through the composed app driven as the page, on the stand-in
/// keyboard (G11, G12, G23, G30, Composition Hotkeys, product check 10).
/// </summary>
public sealed class HotkeyAssignmentTests
{
    private static readonly TimeSpan Observation = TimeSpan.FromSeconds(1);

    [Fact]
    public void A_combination_assigned_through_the_window_acts_at_once_and_the_old_one_no_longer_does()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        Assert.True(Assign(app, "pass-through", id: 1));
        Assert.Equal("pass-through", (string?)Latest(app)["waiting"]);
        var state = PressForAssignment(app, KeyboardKey.F7);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), app.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
        Assert.Equal("Key 41", Words(state, "pass-through"));
        // Confirmed once, never as standing words in the view: "not at the top of the card".
        Assert.Equal(["Key 41 is now the Translate on/off hotkey."], Confirmations(app));
        Assert.Null(Refusal(state));
        Assert.Equal("off", app.Mode);
        app.Tap(KeyboardKey.F7);
        Assert.Equal("translating", app.Mode);
        Press(app, KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
    }

    [Fact]
    public void While_an_assignment_waits_the_pressed_hotkey_switches_nothing_a_second_ask_is_refused_and_a_taken_combination_is_refused_keeping_both()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        Assert.True(Assign(app, "off", id: 1));
        var second = Ask(app, "assign-hotkey", 2, new() { ["hotkey"] = "cancel" });
        Assert.False((bool)second["accepted"]!);
        Assert.Contains("off hotkey is waiting", (string?)second["reason"], StringComparison.Ordinal);
        var state = PressForRefusal(app, KeyboardKey.F9);

        Assert.Equal("off", app.Mode);
        Assert.Equal(("off", "Key 43 is already the Translate on/off hotkey. Off stays unassigned."), Refusal(state));
        // The refused assignment goes on waiting for another combination until it is stopped.
        Assert.Equal("off", (string?)state["waiting"]);
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", 4)["accepted"]!);
        state = WaitFor(app, latest => latest["waiting"] is null);
        Assert.Empty(Confirmations(app));
        Assert.Null(Words(state, "off"));
        Assert.Equal("Key 43", Words(state, "pass-through"));
        Assert.False(app.Settings.Current.Hotkeys.ContainsKey(HotkeyAction.Off));
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);

        // Giving a hotkey the combination it already has is no conflict.
        Assert.True(Assign(app, "pass-through", id: 3));
        state = PressForAssignment(app, KeyboardKey.F9);
        Assert.Null(Refusal(state));
        Assert.Equal(["Key 43 is now the Translate on/off hotkey."], Confirmations(app));
        Assert.Equal("translating", app.Mode);
        app.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", app.Mode);
    }

    [Fact]
    public void A_media_key_is_said_by_its_name_in_its_row_its_confirmation_and_a_refusal()
    {
        using var app = new AppRig();
        app.PageLoaded();

        // Pressed, the key is stored by its scan code, a form the stand-in layout names nothing, as Windows' layouts do.
        Assert.True(Assign(app, "off", id: 1));
        var state = PressForAssignment(app, KeyboardKey.VolumeUp);
        Assert.Equal(Hotkey.FromScanCode(0x30, true, HotkeyModifiers.None), app.Settings.Current.Hotkeys[HotkeyAction.Off]);
        Assert.Equal("Volume Up", Words(state, "off"));
        Assert.Equal(["Volume Up is now the off hotkey."], Confirmations(app));

        Assert.True(Assign(app, "cancel", id: 2));
        state = PressForRefusal(app, KeyboardKey.VolumeUp);
        Assert.Equal(("cancel", "Volume Up is already the off hotkey. Cancel stays unassigned."), Refusal(state));
    }

    [Fact]
    public void A_taken_combination_refused_for_an_assigned_hotkey_names_the_key_it_keeps()
    {
        using var app = new AppRig();
        app.PageLoaded();

        Assert.True(Assign(app, "pass-through", id: 1));
        var state = PressForRefusal(app, KeyboardKey.F8);

        Assert.Equal(("pass-through", "F8 is already the push-to-talk hotkey. Translate on/off still uses Key 43."), Refusal(state));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), app.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
    }

    [Theory]
    [InlineData("stopped")]
    [InlineData("reloaded")]
    [InlineData("page failed")]
    [InlineData("window closed")]
    public void An_assignment_never_finished_leaves_every_hotkey_acting(string ending)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Assign(app, "push-to-talk", id: 1));
        Assert.Equal("push-to-talk", (string?)Latest(app)["waiting"]);

        switch (ending)
        {
            case "stopped":
                Assert.True((bool)Ask(app, "stop-assigning-hotkey", 3)["accepted"]!);
                Assert.Null(Latest(app)["waiting"]);
                break;
            case "reloaded":
                app.PageLoaded();
                Assert.Null(Latest(app)["waiting"]);
                break;
            case "page failed":
                // The key is pressed before any page loads again: the failure alone ends the assignment.
                app.PageFails();
                Press(app, KeyboardKey.F9);
                app.PageLoaded();
                Assert.Null(Latest(app)["waiting"]);
                app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
                return;
            case "window closed":
                app.DisconnectPage();
                Press(app, KeyboardKey.F9);
                // A page connected afterwards is sent the view the key made.
                app.ConnectPage();
                app.PageLoaded();
                app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
                return;
        }

        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8), app.Settings.Current.Hotkeys[HotkeyAction.PushToTalk]);
    }

    [Fact]
    public void Off_and_cancel_assigned_through_the_window_act_as_their_hotkeys()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        var microphone = app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Assign(app, "off", id: 1));
        Assert.Equal("Key 41", Words(PressForAssignment(app, KeyboardKey.F7), "off"));
        Assert.True(Assign(app, "cancel", id: 2));
        Assert.Equal("Key 11", Words(PressForAssignment(app, KeyboardKey.W), "cancel"));

        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        microphone.Sound = _ => 0.125f;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        app.Tap(KeyboardKey.W);
        app.Advance(TimeSpan.FromMilliseconds(300));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Advance(Observation);

        // The cancel ended the hold: nothing of it reached recognition, and the mode stays translating (G12).
        Assert.Equal("translating", app.Mode);
        Assert.Empty(app.Steps.Given<RecognizeGiven>());
        app.Tap(KeyboardKey.F7);
        Assert.Equal("off", app.Mode);
    }

    [Fact]
    public void The_cancel_hotkey_assigned_through_the_window_stops_the_voice_drops_the_waiting_sentence_and_the_next_hold_is_voiced()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Assign(app, "cancel", id: 1));
        Assert.Equal("Key 11", Words(PressForAssignment(app, KeyboardKey.W), "cancel"));
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);

        // One sentence being voiced (a 2 s clip, started), another whole and waiting behind it.
        app.Hold();
        app.Steps.EndRecognize("一つ目");
        app.Steps.EndTranslate("The first");
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip with { Samples = Signals.Constant(0.25f, TimeSpan.FromSeconds(2), 24_000) });
        app.Hold();
        app.Steps.EndRecognize("二つ目");
        app.Steps.EndTranslate("The second");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromMilliseconds(200));
        Assert.NotNull(app.Entry(1)["delayMilliseconds"]);
        Assert.Null(app.Entry(2)["outcome"]);

        app.Tap(KeyboardKey.W);
        app.Advance(TimeSpan.FromMilliseconds(200));
        var framesAfterCancel = app.ClipFrames().Count;
        app.Advance(TimeSpan.FromSeconds(2));

        // Nothing more of the first, and nothing of the second, reached the virtual microphone; the mode stays (G12).
        Assert.Equal(framesAfterCancel, app.ClipFrames().Count);
        Assert.InRange(framesAfterCancel, 1, 48_000);
        Assert.Equal("translating", app.Mode);
        Assert.Equal("cut-short", (string?)app.Entry(1)["outcome"]);
        Assert.Equal("not-voiced", (string?)app.Entry(2)["outcome"]);
        Assert.Null(app.Entry(2)["delayMilliseconds"]);

        app.Hold();
        app.Steps.EndRecognize("三つ目");
        app.Steps.EndTranslate("The third");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(3)["outcome"]);
        Assert.True(app.ClipFrames().Count > framesAfterCancel);
    }

    [Fact]
    public void A_cleared_hotkey_no_longer_acts_and_stays_unassigned_after_a_restart_while_push_to_talk_cannot_be_cleared()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            Assert.True(Assign(app, "off", id: 1));
            PressForAssignment(app, KeyboardKey.F7);
            app.Tap(KeyboardKey.F9);
            Assert.Equal("translating", app.Mode);

            Assert.True(Clear(app, "off", id: 2));
            Assert.Null(Words(Latest(app), "off"));
            Press(app, KeyboardKey.F7);
            Assert.Equal("translating", app.Mode);

            var refused = Ask(app, "clear-hotkey", 3, new() { ["hotkey"] = "push-to-talk" });
            Assert.False((bool)refused["accepted"]!);
            Assert.Contains("always have a hotkey", (string?)refused["reason"], StringComparison.Ordinal);
            Assert.Equal("F8", Words(Latest(app), "push-to-talk"));
        }

        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        var state = Latest(restarted);
        Assert.Null(Words(state, "off"));
        Assert.Equal("F8", Words(state, "push-to-talk"));
    }

    [Fact]
    public void Assignments_and_the_silencing_made_in_the_window_are_shown_as_saved_after_a_restart()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.PageLoaded();
            Assert.True(Assign(app, "cancel", id: 1));
            PressForAssignment(app, KeyboardKey.W);
            Assert.True(Silence(app, true, id: 2));
            Assert.True((bool)Latest(app)["modeSoundsSilenced"]!);
        }

        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        var state = Latest(restarted);
        Assert.Equal("Key 11", Words(state, "cancel"));
        Assert.True((bool)state["modeSoundsSilenced"]!);
        Assert.Null(state["waiting"]);
    }

    [Fact]
    public void The_view_follows_a_document_saved_by_another_route()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.False((bool)Latest(app)["modeSoundsSilenced"]!);

        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        Assert.Equal("Key 41", Words(WaitFor(app, state => Words(state, "off") is not null), "off"));
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        WaitFor(app, state => (bool)state["modeSoundsSilenced"]!);
    }

    [Fact]
    public void Silenced_through_the_window_the_mode_cues_stop_while_the_failure_sound_and_the_warning_still_play()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        var microphone = app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True(Silence(app, true, id: 1));

        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        app.Advance(Observation);
        Assert.Empty(TrimSilence(headphones.Handed));

        microphone.Sound = _ => 0.125f;
        var start = headphones.FramesHanded;
        app.Hold();
        app.Steps.EndRecognize("first utterance");
        app.Steps.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, "The provider could not be reached.");
        app.Advance(Observation);
        AssertCue(ProductSound.Failure, headphones.Handed[start..]);

        app.PageAsks("off", id: 2);
        app.Local.SetReady(false);
        app.Settle();
        app.Advance(Observation);
        start = headphones.FramesHanded;
        app.Tap(KeyboardKey.F9);
        Assert.Equal("off", app.Mode);
        app.Advance(Observation);
        AssertCue(ProductSound.Warning, headphones.Handed[start..]);
    }

    [Fact]
    public void With_the_sounds_silenced_in_the_window_and_the_cloud_key_gone_the_pass_through_hotkey_gives_the_warning_and_stays_off()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.PageLoaded();
        Assert.True(Silence(app, true, id: 1));
        // The selected cloud engine's key removed: the engine is no longer ready (G21).
        app.Gemini.SetReady(false);
        app.Settle();
        app.Advance(Observation);
        Assert.Equal("off", app.Mode);
        var start = headphones.FramesHanded;

        app.Tap(KeyboardKey.F9);
        app.Advance(Observation);

        Assert.Equal("off", app.Mode);
        Assert.Contains("engine-not-ready", app.View["outgoing"]!["setback"]!["lacked"]!.AsArray().Select(item => (string?)item));
        AssertCue(ProductSound.Warning, headphones.Handed[start..]);
    }

    [Fact]
    public void A_refused_assignment_names_its_hotkey_and_is_held_until_any_assignment_starts_each_refusal_a_new_occurrence()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "off", id: 1));
        var first = PressForRefusal(app, KeyboardKey.F9);
        var refused = ("off", "Key 43 is already the Translate on/off hotkey. Off stays unassigned.");
        Assert.Equal(refused, Refusal(first));
        var occurrence = (long)first["refusal"]!["occurrence"]!;

        // A page loaded since ends the wait and is sent the refusal the host still holds, as it was.
        app.PageLoaded();
        Assert.Null(Latest(app)["waiting"]);
        Assert.Equal(refused, Refusal(Latest(app)));
        Assert.Equal(occurrence, (long)Latest(app)["refusal"]!["occurrence"]!);

        // Starting an assignment ends it; the same refusal again is a new occurrence, so a dismissal does not hide it.
        Assert.True(Assign(app, "off", id: 1));
        Assert.Null(Refusal(Latest(app)));
        var again = PressForRefusal(app, KeyboardKey.F9);
        Assert.Equal(refused, Refusal(again));
        Assert.NotEqual(occurrence, (long)again["refusal"]!["occurrence"]!);
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", 4)["accepted"]!);

        // Another hotkey's assignment starting ends it too, even when that one is stopped.
        Assert.True(Assign(app, "cancel", id: 2));
        Assert.Null(Refusal(Latest(app)));
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", 3)["accepted"]!);
        Assert.Null(Refusal(Latest(app)));
    }

    [Fact]
    public void A_save_that_failed_is_refused_on_the_hotkey_being_assigned_with_its_reason()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "incoming", id: 1));
        JsonObject state;
        using (app.DenyCreatingSettingsFiles())
        {
            state = PressForAssignment(app, KeyboardKey.F7);
        }

        // The window says the change was not saved (State, Settings), on the row that was being assigned.
        var refusal = Refusal(state);
        Assert.Equal("incoming", refusal?.Hotkey);
        Assert.StartsWith("The incoming hotkey was not changed. ", refusal?.Text, StringComparison.Ordinal);
        Assert.True(refusal?.Text.Length > "The incoming hotkey was not changed. ".Length);
        Assert.False(app.Settings.Current.Hotkeys.ContainsKey(HotkeyAction.Incoming));
        Assert.Empty(Confirmations(app));
    }

    [Fact]
    public void An_accepted_assignment_is_confirmed_once_to_the_page_that_asked_and_never_to_a_page_loaded_after()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "off", id: 1));
        PressForAssignment(app, KeyboardKey.F7);
        Assert.Equal(["Key 41 is now the off hotkey."], Confirmations(app));

        // A later change of the state, and a page loaded afterwards, are told nothing more of it.
        Assert.True(Silence(app, true, id: 2));
        app.PageLoaded();
        app.Settle();
        Assert.Single(app.Sent, text => text.Contains("is now the off hotkey", StringComparison.Ordinal));
        Assert.Null(Refusal(Latest(app)));
    }

    [Fact]
    public void A_page_loaded_after_the_combination_was_pressed_and_before_its_outcome_reached_the_window_is_not_told_it()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "off", id: 1));
        using (app.WindowThread.Hold())
        {
            // The new page's load is queued at the window before the outcome is decided, and handled after it.
            app.WindowThread.Post(() => app.Host.Receive("""{"type":"loaded"}"""));
            app.Clock.Advance(TimeSpan.FromMilliseconds(10));
            app.Keyboard.Down(KeyboardKey.F7);
            app.Clock.Advance(TimeSpan.FromMilliseconds(10));
            app.Keyboard.Up(KeyboardKey.F7);
            Assert.True(SpinWait.SpinUntil(() => app.Settings.Current.Hotkeys.ContainsKey(HotkeyAction.Off), EventWait.Limit));
        }

        // A stop from the new page waits for the outcome to be recorded, and the state it sends carries anything left to tell.
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", 1)["accepted"]!);
        Assert.Equal("Key 41", Words(Latest(app), "off"));
        Assert.DoesNotContain(app.Sent, text => text.Contains("is now the off hotkey", StringComparison.Ordinal));
    }
}

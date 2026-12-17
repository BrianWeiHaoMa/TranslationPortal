using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class NumericSettingsPageTests
{
    private const string Incoming = "nav-incoming";
    private const string IncomingVoice = "incoming-voice-volume";
    private const int TypingPauseMilliseconds = 1000;

    [Theory]
    [InlineData("set-outgoing-original-volume", "invalid", "Your mic in the call needs a valid value. The change was not saved.")]
    [InlineData("set-monitor-volume", "invalid", "Hear the translation needs a valid value. The change was not saved.")]
    [InlineData("set-outgoing-original-volume", "1.1", "Your mic in the call must be from silent to full.")]
    [InlineData("set-monitor-volume", "1.1", "Hear the translation must be from silent to full.")]
    [InlineData("set-recent-conversation-length", "invalid", "Conversation memory length needs a valid value. The change was not saved.")]
    [InlineData("set-recent-conversation-length", "21", "The conversation memory length must be from 0 to 20 utterances.")]
    public void Refusals_name_the_setting_as_it_appears_in_settings(string intent, string value, string reason)
    {
        using var app = new AppRig();
        app.PageLoaded();

        var answer = app.PageAsks(900, intent, new JsonObject { ["value"] = value });

        Assert.False((bool)answer["accepted"]!);
        Assert.Equal(reason, (string?)answer["reason"]);
    }

    [Fact]
    public void Typing_waits_for_Enter_instead_of_saving_on_a_timer_while_focus_stays_in_the_field()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.PageLoaded();
            PageStep[] edit = [
                Show(app), Click(Outgoing), FocusId(Pause), InstallClock(),
                TypeIn(Pause, "1"), AdvanceClock(TypingPauseMilliseconds, requests: 0),
                TypeIn(Pause, "1.2"), AdvanceClock(TypingPauseMilliseconds, requests: 0),
                TypeIn(Pause, "1.3"), AdvanceClock(TypingPauseMilliseconds, requests: 0),
                CommitValue(Pause, enter: true), AdvanceClock(TypingPauseMilliseconds, requests: 1),
            ];
            var pending = RunAtCssViewport(800, 580, edit, NumericInspection);
            var request = SaveRequest(pending, "set-open-mic-pause", "1300");
            Assert.Equal(Pause, pending.FocusedId);

            var before = app.Sent.Count;
            app.PageSays(request);
            Assert.True((bool)Answer(app, (long)JsonNode.Parse(request)!["id"]!)["accepted"]!);
            var saved = RunAtCssViewport(800, 580,
                [.. edit, .. app.Sent.Skip(before).Select(Deliver), CommitValue(Pause), AdvanceClock(TypingPauseMilliseconds, requests: 1)],
                NumericInspection);
            Assert.Equal("1.3", saved.FieldValues[Pause]);
            Assert.True(saved.IsHidden("save-feedback"));
        }

        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        Assert.Equal("1.3", Run(Show(restarted), Click(Outgoing)).FieldValues[Pause]);
    }

    [Theory]
    [InlineData(true, true, 1920, 1009)]
    [InlineData(true, false, 800, 580)]
    [InlineData(false, false, 800, 580)]
    public void Enter_and_blur_save_immediately_and_own_voice_waits_for_confirmation(
        bool enter, bool saveSucceeds, int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);

        const string ownVoice = "call also hears your own voice";
        PageStep[] edit = [
            Show(app), Click(Outgoing), FocusId(Original), InstallClock(),
            TypeIn(Original, "37.5"), AdvanceClock(0, requests: 0),
            CommitValue(Original, enter), AdvanceClock(0, requests: 1),
            CommitValue(Original, enter), AdvanceClock(TypingPauseMilliseconds, requests: 1),
        ];
        var pending = RunAtCssViewport(width, height, edit, NumericInspection);
        var request = SaveRequest(pending, "set-outgoing-original-volume", "0.375");
        var whenPosted = Assert.Single(pending.Posted.Zip(pending.ShownWhenPosted), post => post.First == request);
        Assert.DoesNotContain(ownVoice, whenPosted.Second, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("0", pending.FieldValues["slider-outgoing-original-volume"]);
        Assert.True(pending.IsHidden("outgoing-original-state"));
        Assert.Empty(pending.TextOf("outgoing-original-state"));
        Assert.DoesNotContain(ownVoice, pending.TextOf("outgoing-now"), StringComparison.OrdinalIgnoreCase);

        var before = app.Sent.Count;
        using (var denied = saveSucceeds ? null : app.DenyCreatingSettingsFiles())
        {
            app.PageSays(request);
        }
        Assert.Equal(saveSucceeds, (bool)Answer(app, (long)JsonNode.Parse(request)!["id"]!)["accepted"]!);
        var settled = RunAtCssViewport(width, height, [
            .. edit, .. app.Sent.Skip(before).Select(Deliver),
            ReadStyle("#outgoing-original-state", "color"), ReadStyle("#outgoing-now", "color"),
        ], NumericInspection);
        if (saveSucceeds)
        {
            Assert.Equal("37.5", settled.FieldValues[Original]);
            Assert.Equal("37.5", settled.FieldValues["slider-outgoing-original-volume"]);
            Assert.Contains(ownVoice, settled.TextOf("outgoing-now"), StringComparison.OrdinalIgnoreCase);
            Assert.True(settled.IsShown("outgoing-original-state"));
            Assert.Contains("Call also hears you", settled.TextOf("outgoing-original-state"), StringComparison.Ordinal);
            Assert.Equal(settled.Styles["#outgoing-now color"], settled.Styles["#outgoing-original-state color"]);
        }
        else
        {
            Assert.Equal("0", settled.FieldValues[Original]);
            Assert.Equal("0", settled.FieldValues["slider-outgoing-original-volume"]);
            Assert.True(settled.IsHidden("outgoing-original-state"));
            Assert.Empty(settled.TextOf("outgoing-original-state"));
            Assert.DoesNotContain(ownVoice, settled.TextOf("outgoing-now"), StringComparison.OrdinalIgnoreCase);
            Assert.False(settled.IsHidden("save-feedback"));
            Assert.Contains("could not be saved", settled.TextOf("save-feedback"), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(Outgoing, Pause, "", "0.1", "5", "0.2", "set-open-mic-pause", "200", 800, 580)]
    [InlineData(Outgoing, Pause, "0.099", "0.1", "5", "0.2", "set-open-mic-pause", "200", 800, 580)]
    [InlineData(Outgoing, Voice, "0", "1", "100", "37.5", "set-outgoing-voice-volume", "0.375", 800, 580)]
    [InlineData(Incoming, IncomingVoice, "0", "1", "100", "73.5", "set-incoming-voice-volume", "0.735", 800, 580)]
    [InlineData(Incoming, IncomingVoice, "100.00000000000001", "1", "100", "73.5", "set-incoming-voice-volume", "0.735", 680, 480)]
    public void An_out_of_range_edit_shows_the_bounds_while_focused_and_reverts_on_blur(
        string tab, string field, string invalid, string minimum, string maximum, string correction,
        string intent, string wireValue, int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunAtCssViewport(width, height, [
            Show(app), Click(tab), Reveal(field), FocusId(field), InstallClock(),
            TypeIn(field, invalid), AdvanceClock(TypingPauseMilliseconds, requests: 0),
            Inspect(new { field, bounds = new[] { minimum, maximum }, errorVisible = true }),
            CommitValue(field, enter: true), AdvanceClock(TypingPauseMilliseconds, requests: 0),
            Inspect(new { field, bounds = new[] { minimum, maximum }, errorVisible = true }),
            CommitValue(field), AdvanceClock(TypingPauseMilliseconds, requests: 0),
            Inspect(new { field, bounds = new[] { minimum, maximum }, errorVisible = false }),
            FocusId(field), TypeIn(field, correction), AdvanceClock(TypingPauseMilliseconds, requests: 0),
            Inspect(new { field, bounds = new[] { minimum, maximum }, errorVisible = false }),
            CommitValue(field), AdvanceClock(TypingPauseMilliseconds, requests: 1),
            Inspect(new { field, bounds = new[] { minimum, maximum }, errorVisible = false }),
        ], NumericInspection);
        SaveRequest(page, intent, wireValue);
    }

    [Fact]
    public void A_successful_Enter_save_preserves_trailing_decimal_places_while_the_user_continues_typing()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] edit = [
            Show(app), Click(Outgoing), FocusId(Pause), InstallClock(), TypeIn(Pause, "1.20"),
            CommitValue(Pause, enter: true), AdvanceClock(TypingPauseMilliseconds, requests: 1),
        ];
        var before = app.Sent.Count;
        var pending = RunAtCssViewport(800, 580, edit, NumericInspection);
        app.PageSays(SaveRequest(pending, "set-open-mic-pause", "1200"));
        var saved = RunAtCssViewport(800, 580, [.. edit, .. app.Sent.Skip(before).Select(Deliver)], NumericInspection);
        Assert.Equal("1.20", saved.FieldValues[Pause]);
        Assert.Equal(Pause, saved.FocusedId);
    }

    [Fact]
    public void A_precise_saved_percentage_identifies_overflow_and_exposes_the_exact_value()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetMonitorVolume(0.0123456789012345).IsSaved);
        app.PageLoaded();
        RunAtCssViewport(800, 580, [Show(app), Click(Outgoing), Inspect(MonitorVolume)], """
            function inspectPage(id) {
              const input = document.getElementById(id);
              if (input.value !== '1.23456789012345' || input.title !== input.value + '%'
                  || getComputedStyle(input).textOverflow !== 'ellipsis') {
                throw new Error('A long saved percentage must disclose its full value and indicate any clipping');
              }
            }
            """);
    }

    [Fact]
    public void A_tiny_confirmed_volume_keeps_its_magnitude_visible_when_clipped()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetMonitorVolume(9.87654321e-9).IsSaved);
        app.PageLoaded();
        RunAtCssViewport(800, 580, [Show(app), Click(Outgoing), Inspect(MonitorVolume)], """
            function inspectPage(id) {
              const input = document.getElementById(id);
              // Text-backed decimal fields keep raw comma drafts intact (G23, G28); check numeric value via Number().
              if (!input.value.startsWith('0.000000') || Number(input.value) !== 9.87654321e-7) {
                throw new Error('Clipping a tiny percentage must retain its leading decimal zeros');
              }
            }
            """);
    }

    [Theory]
    [InlineData(Original, "set-outgoing-original-volume", "slider-outgoing-original-volume")]
    [InlineData(MonitorVolume, "set-monitor-volume", "slider-monitor-volume")]
    public void Returning_to_zero_saves_a_silent_volume(string field, string intent, string slider)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.4).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.4).IsSaved);
        app.PageLoaded();
        var first = Show(app);
        PageStep[] edit = [first, Click(Outgoing), ChangeValue(field, "0")];
        var pending = Run(edit);
        Assert.Equal("40", pending.FieldValues[slider]);
        Assert.False(pending.IsHidden("outgoing-original-state"));

        var before = app.Sent.Count;
        app.PageSays(SaveRequest(pending, intent, "0"));
        var saved = Run([.. edit, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.Equal("0", saved.FieldValues[field]);
        Assert.Equal("0", saved.FieldValues[slider]);
        Assert.Equal(field == Original, saved.IsHidden("outgoing-original-state"));
        if (field == Original)
        {
            Assert.Empty(saved.TextOf("outgoing-original-state"));
        }
    }

    [Fact]
    public void Pressing_an_unchanged_slider_thumb_saves_the_number_field_on_blur()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunAtCssViewport(800, 580, [
            Show(app), Click(Outgoing), FocusId(Original), TypeIn(Original, "57"), Inspect("slider-outgoing-original-volume"),
        ], """
            function inspectPage(id) {
              const slider = document.getElementById(id);
              slider.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
              slider.focus();
              slider.dispatchEvent(new PointerEvent('pointerup', { bubbles: true }));
              slider.click();
            }
            """);
        SaveRequest(page, "set-outgoing-original-volume", "0.57");
    }

    [Fact]
    public void Dragging_a_slider_previews_its_value_without_changing_the_own_voice_disclosure()
    {
        using var app = new AppRig();
        app.PageLoaded();
        const string slider = "slider-outgoing-original-volume";
        var page = Run(Show(app), Click(Outgoing), TypeIn(slider, "45"), ReadStyle("#" + slider, "--v"));
        Assert.Empty(Intents(page));
        Assert.Equal("45", page.FieldValues[Original]);
        Assert.Equal("45%", page.Styles["#" + slider + " --v"]);
        Assert.True(page.IsHidden("outgoing-original-state"));
        Assert.DoesNotContain("also hears", page.TextOf("outgoing-original-state"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_slider_preview_survives_a_refusal_of_an_earlier_typed_save()
    {
        using var app = new AppRig();
        app.PageLoaded();
        const string slider = "slider-outgoing-original-volume";
        PageStep[] edit = [Show(app), Click(Outgoing), FocusId(Original), TypeIn(Original, "60"), CommitValue(Original)];
        var begin = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(SaveRequest(Run(edit), "set-outgoing-original-volume", "0.6"));
        }
        var preview = Run([.. edit, FocusId(slider), TypeIn(slider, "75"), .. app.Sent.Skip(begin).Select(Deliver),
            ReadStyle("#" + slider, "--v")]);
        Assert.True(preview.IsShown("save-feedback"));
        Assert.Equal("75", preview.FieldValues[Original]);
        Assert.Equal("75", preview.FieldValues[slider]);
        Assert.Equal("75%", preview.Styles["#" + slider + " --v"]);
    }

    [Fact]
    public void A_focused_edit_matching_a_pending_Session_save_receives_its_refusal()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] edit = [Show(app), ChangeValue("session-original-volume", "60"),
            Click(Outgoing), FocusId(Original), TypeIn(Original, "60"), CommitValue(Original, enter: true)];
        var before = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(SaveRequest(Run(edit), "set-outgoing-original-volume", "0.6"));
        }
        var refused = Run([.. edit, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.True(refused.IsShown("save-feedback"));
        Assert.Equal("0", refused.FieldValues[Original]);
    }

    [Fact]
    public void A_new_draft_after_blur_waits_for_commit_with_no_timer()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var run = RunAtCssViewport(800, 580, [
            Show(app), Click(Outgoing), FocusId(Pause), InstallClock(),
            TypeIn(Pause, "1.1"), AdvanceClock(TypingPauseMilliseconds, requests: 0), CommitValue(Pause),
            FocusId(Pause), TypeIn(Pause, "1.2"), AdvanceClock(TypingPauseMilliseconds, requests: 1),
            CommitValue(Pause, enter: true), AdvanceClock(TypingPauseMilliseconds, requests: 2),
        ], NumericInspection);
        Assert.Equal(["1100", "1200"],
            Intents(run).Select(message => (string?)JsonNode.Parse(message)!["arguments"]!["value"]));
    }

    [Fact]
    public void Reentering_the_current_value_can_resolve_a_prior_storage_refusal()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] edit = [Show(app), Click(Outgoing), ChangeValue(Original, "60")];
        var begin = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(SaveRequest(Run(edit), "set-outgoing-original-volume", "0.6"));
        }
        PageStep[] retry = [.. edit, .. app.Sent.Skip(begin).Select(Deliver), ChangeValue(Original, "0")];
        var refused = Run(retry);
        Assert.True(refused.IsShown("save-feedback"));
        var intents = Intents(refused).ToArray();
        Assert.Equal(2, intents.Length);
        begin = app.Sent.Count;
        app.PageSays(intents[1]);
        Assert.True((bool)Answer(app, 2)["accepted"]!);
        var resolved = Run([.. retry, .. app.Sent.Skip(begin).Select(Deliver)]);
        Assert.True(resolved.IsHidden("save-feedback"));
        Assert.Equal("0", resolved.FieldValues[Original]);
    }

    [Fact]
    public void Stepping_a_draft_back_to_the_saved_value_retries_a_refused_write()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] edit = [Show(app), Click(Outgoing), ChangeValue(Pause, "0.5")];
        var before = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(SaveRequest(Run(edit), "set-open-mic-pause", "500"));
        }
        PageStep[] retry = [.. edit, .. app.Sent.Skip(before).Select(Deliver), FocusId(Pause), TypeIn(Pause, "0.7"),
            PointerClick("[data-step-target='open-mic-pause'][data-step-dir='1']")];
        var waiting = Run(retry);
        Assert.True(waiting.IsShown("save-feedback"));
        var requests = Intents(waiting).ToArray();
        Assert.Equal(2, requests.Length);
        before = app.Sent.Count;
        app.PageSays(requests[1]);
        var resolved = Run([.. retry, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.True(resolved.IsHidden("save-feedback"));
        Assert.Equal("0.8", resolved.FieldValues[Pause]);
    }

    [Fact]
    public void Stepping_an_out_of_range_draft_corrects_the_displayed_number()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var corrected = Run(Show(app), Click(Outgoing), FocusId(Pause), TypeIn(Pause, "0.099"),
            PointerClick("[data-step-target='open-mic-pause'][data-step-dir='1']"));
        SaveRequest(corrected, "set-open-mic-pause", "100");
        Assert.True(corrected.IsHidden(Pause + "-error"));
    }

    [Fact]
    public void An_unfocused_field_adopts_a_later_volume_after_its_blur_commits()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var first = Show(app);
        Assert.True(app.Settings.SetIncomingVoiceVolume(0.83).IsSaved);
        app.Settle();
        var page = RunAtCssViewport(800, 580, [
            first, Click(Incoming), FocusId(IncomingVoice), InstallClock(), TypeIn(IncomingVoice, "52"),
            CommitValue(IncomingVoice), Click("nav-session"), Show(app), AdvanceClock(TypingPauseMilliseconds, requests: 1),
            Click(Incoming),
        ], NumericInspection);
        Assert.Equal("83", page.FieldValues[IncomingVoice]);
        Assert.Equal("83", page.FieldValues["slider-incoming-voice-volume"]);
    }

    [Fact]
    public void A_step_then_a_typed_revert_follow_the_latest_submitted_value_while_saves_are_in_flight()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunAtCssViewport(800, 580, [
            Show(app), Click(Outgoing), FocusId(Pause), InstallClock(),
            TypeIn(Pause, "1.2"), CommitValue(Pause, enter: true), AdvanceClock(TypingPauseMilliseconds, requests: 1),
            PointerClick("[data-step-target='open-mic-pause'][data-step-dir='1']"),
            TypeIn(Pause, "0.8"), CommitValue(Pause, enter: true), CommitValue(Pause),
            Click(Incoming), AdvanceClock(TypingPauseMilliseconds, requests: 3),
        ], NumericInspection);
        Assert.Equal(["1200", "1300", "800"],
            Intents(page).Select(message => (string?)JsonNode.Parse(message)!["arguments"]!["value"]));
        Assert.Equal(3, SendIntents(app, page));
        Assert.Equal(800, app.Settings.Current.OpenMicPauseMilliseconds);
    }

    [Fact]
    public void An_older_confirmation_cannot_replace_a_submitted_revert_and_its_refusal_uses_the_new_saved_value()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] edits = [Show(app), Click(Outgoing), FocusId(Pause),
            TypeIn(Pause, "1.2"), CommitValue(Pause, enter: true), TypeIn(Pause, "0.8"), CommitValue(Pause, enter: true)];
        var requests = Intents(Run(edits)).ToArray();
        Assert.Equal(2, requests.Length);
        var before = app.Sent.Count;
        app.PageSays(requests[0]);
        PageStep[] firstAnswer = [.. edits, .. app.Sent.Skip(before).Select(Deliver)];
        Assert.Equal("0.8", Run(firstAnswer).FieldValues[Pause]);
        before = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(requests[1]);
        }
        var refused = Run([.. firstAnswer, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.Equal("1.2", refused.FieldValues[Pause]);
        Assert.True(refused.IsShown("save-feedback"));
    }

    [Fact]
    public void A_return_to_Settings_compares_the_edit_with_the_latest_Session_slider_request()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunAtCssViewport(800, 580, [
            Show(app), Click(Outgoing), FocusId(Original), InstallClock(),
            TypeIn(Original, "60"), AdvanceClock(TypingPauseMilliseconds, requests: 0),
            CommitValue(Original), AdvanceClock(0, requests: 1), Click("nav-session"), ChangeValue("session-original-volume", "70"),
            Click(Outgoing), FocusId(Original), TypeIn(Original, "60"), CommitValue(Original, enter: true),
            AdvanceClock(TypingPauseMilliseconds, requests: 3),
        ], NumericInspection);
        Assert.Equal(["0.6", "0.7", "0.6"],
            Intents(page).Select(message => (string?)JsonNode.Parse(message)!["arguments"]!["value"]));
    }

    private static string SaveRequest(PageRun page, string name, string value)
    {
        var request = Assert.Single(Intents(page));
        var json = JsonNode.Parse(request)!;
        Assert.Equal(name, (string?)json["name"]);
        Assert.Equal(value, (string?)json["arguments"]!["value"]);
        return request;
    }

    private static PageStep InstallClock() => Inspect(new { installClock = true });

    private static PageStep AdvanceClock(int milliseconds, int requests) => Inspect(new { milliseconds, requests });

    // HeadlessPage takes all its steps synchronously. Advance the browser timer boundary explicitly so typing pace
    // and the delay before a save do not depend on Edge's startup time or the speed of the test machine.
    private const string NumericInspection = """
        function inspectPage({ installClock, milliseconds, requests, field, bounds, errorVisible }) {
          if (installClock) {
            window.standInInstallTimers();
          }
          if (milliseconds !== undefined) {
            window.standInAdvanceTimers(milliseconds);
            const count = window.standInPosted.filter(message => JSON.parse(message).type === 'intent').length;
            if (count !== requests) {
              throw new Error('Expected ' + requests + ' save requests after advancing ' + milliseconds + ' ms, saw ' + count);
            }
          }
          if (field) {
            checkRangeError(field, bounds, errorVisible);
          }
        }

        function checkRangeError(id, bounds, expected) {
          const numbers = text => (text.match(/\d+(?:\.\d+)?/g) ?? []).map(Number);
          const hasBounds = text => {
            const displayed = numbers(text);
            return bounds.every(bound => displayed.includes(Number(bound)));
          };
          // The field's own error line: its hint states the range up front too, so a search of the field would find that.
          const line = document.getElementById(id + '-error');
          const error = line?.getClientRects().length && hasBounds(line.innerText ?? '') ? line : null;
          if (Boolean(error) !== expected) {
            throw new Error('Expected ' + (expected ? 'a' : 'no') + ' visible range error beside #' + id + ' (' + bounds.join(' to ') + ')');
          }
          if (error) {
            error.scrollIntoView({ block: 'nearest' });
            if (!window.standInTextVisible(error)) {
              throw new Error('The range error beside #' + id + ' is clipped');
            }
          }
          for (const banner of ['save-feedback', 'note']) {
            const element = document.getElementById(banner);
            if (element?.getClientRects().length && element.innerText.trim()) {
              throw new Error('Checking #' + id + ' unexpectedly showed #' + banner);
            }
          }
        }
        """;
}

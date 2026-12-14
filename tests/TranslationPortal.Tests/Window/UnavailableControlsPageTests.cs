using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A control whose click could only be refused or do nothing takes no click and says why, and takes clicks again once
/// that changes: Audio's Pass-through check without its microphone (G21), which while translating says it puts the
/// user's own voice on the call (G6); Voices' Sample without headphones and while its sample is prepared (G29); Save
/// profile with nothing changed; the transcript's Copy with nothing to copy (G18).
/// </summary>
public sealed class UnavailableControlsPageTests
{
    private const string Check = "call-app-check-pass-through";
    private const string InOff = "In Off: say 'test'. The call should hear silence.";
    private const string CheckWords = "call-app-check-feedback";
    private const string Sample = "sample-voice-en-en-voice-2";

    [Fact]
    public void The_Pass_through_check_waits_for_a_chosen_microphone_and_says_so()
    {
        using var rig = new AppRig();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-audio-devices")], "", page =>
        {
            Assert.True(page.Evaluate<bool>($"document.getElementById('{Check}').disabled"));
            Assert.Equal("Choose a microphone first.", page.TextOf(CheckWords));
            page.ClickId(Check);
            Assert.Empty(page.Intents());
            return true;
        });
    }

    [Fact]
    public void The_Pass_through_check_waits_while_the_microphone_is_unplugged_and_is_offered_again_once_it_returns()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var present = Run([.. rig.Sent.Select(Deliver), Click("nav-audio-devices")]);
        Assert.False(present.IsDisabled(Check));
        // INTENT A-93: in Off the check's line gives its first half ("say \"test\" in Off, then in Pass-through").
        Assert.Equal(InOff, present.TextOf(CheckWords));

        microphone.Remove();
        rig.Settle();
        rig.WaitForView(view => view["outgoing"]!["passThroughLacks"]!.AsArray().Any(lack => (string?)lack == "microphone"));
        var before = rig.Sent.Count;
        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-audio-devices")], "", page =>
        {
            Assert.True(page.Evaluate<bool>($"document.getElementById('{Check}').disabled"));
            Assert.Equal("Connect your microphone first.", page.TextOf(CheckWords));
            page.ClickId(Check);
            Assert.Empty(page.Intents());

            microphone.Return();
            rig.Settle();
            rig.WaitForView(view => view["outgoing"]!["passThroughLacks"]!.AsArray().Count == 0);
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.False(page.Evaluate<bool>($"document.getElementById('{Check}').disabled"));
            Assert.Equal(InOff, page.TextOf(CheckWords));
            page.ClickId(Check);
            Assert.Equal("outgoing-mode", (string?)JsonNode.Parse(Assert.Single(page.Intents()))!["name"]);
            return true;
        });
    }

    [Fact]
    public void While_translating_the_check_reads_Switch_to_Pass_through_with_the_own_voice_words_and_still_switches()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.PageLoaded();
        var off = Run([.. rig.Sent.Select(Deliver), Click("nav-audio-devices")]);
        // INTENT A-93: the check is "say \"test\" in Off, then in Pass-through"; the line beside it says which half is on,
        // while the buttons keep their words so neither moves the other.
        Assert.Equal("Pass-through", off.TextOf("call-app-check-label"));
        Assert.Equal(InOff, off.TextOf(CheckWords));

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-audio-devices")], "", page =>
        {
            Assert.Equal("Pass-through", page.TextOf("call-app-check-label"));
            Assert.Equal("The call will hear your own voice.", page.TextOf(CheckWords));
            page.ClickId(Check);
            var ask = JsonNode.Parse(Assert.Single(page.Intents()))!;
            Assert.Equal("pass-through", (string?)ask["arguments"]!["mode"]);
            return true;
        });

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
        var passing = Run([.. rig.Sent.Select(Deliver), Click("nav-audio-devices")]);
        Assert.Equal("Pass-through", passing.TextOf("call-app-check-label"));
        Assert.Equal("In Pass-through: say 'test'. The call should hear your voice.", passing.TextOf(CheckWords));
    }

    [Fact]
    public void Without_headphones_no_Sample_takes_a_click_and_one_line_says_what_to_connect()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        var before = rig.Sent.Count;
        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-voices")], "", page =>
        {
            Assert.True(page.Evaluate<bool>("[...document.querySelectorAll('.voice-sample')].every((sample) => sample.getAttribute('aria-disabled') === 'true')"));
            Assert.EndsWith("Samples play in your headphones only. Choose headphones first.", page.TextOf("voices-used-now-engine"), StringComparison.Ordinal);
            page.ClickId(Sample);
            Assert.Empty(page.Intents());

            rig.MakeHeadphonesPresent();
            rig.Settle();
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.True(page.Evaluate<bool>("[...document.querySelectorAll('.voice-sample')].every((sample) => sample.getAttribute('aria-disabled') === 'false')"));
            Assert.EndsWith("Samples play in your headphones only.", page.TextOf("voices-used-now-engine"), StringComparison.Ordinal);
            page.ClickId(Sample);
            Assert.Equal("sample-voice", (string?)JsonNode.Parse(Assert.Single(page.Intents()))!["name"]);
            return true;
        });
    }

    [Fact]
    public void A_Sample_being_prepared_asks_nothing_more_and_one_refused_takes_clicks_again()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-voices")], "", page =>
        {
            page.ClickId(Sample);
            var first = JsonNode.Parse(Assert.Single(page.Intents()))!;
            Assert.Equal("true", page.Evaluate<string>($"document.getElementById('{Sample}').getAttribute('aria-disabled')"));
            page.ClickId(Sample);
            Assert.Single(page.Intents());
            Assert.Equal(Sample, page.Evaluate<string>("document.activeElement.id"));

            page.Deliver(WindowMessages.Answer((long)first["id"]!, IntentAnswer.No("The sample could not be prepared.")));
            Assert.Equal("false", page.Evaluate<string>($"document.getElementById('{Sample}').getAttribute('aria-disabled')"));
            page.ClickId(Sample);
            Assert.Equal(2, page.Intents().Length);
            return true;
        });
    }

    [Fact]
    public void Save_profile_waits_for_a_change_made_by_keys_or_by_a_language_and_New_profile_is_as_before()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        PageStep[] edit = [.. rig.Sent.Select(Deliver), Click("nav-profiles"), Click("edit-profile-0")];
        OperateAtCssViewport(1280, 800, edit, "", page =>
        {
            const string Save = "document.getElementById('save-profile')";
            Assert.True(page.Evaluate<bool>(Save + ".disabled"));
            Assert.Equal("Nothing changed yet.", page.Evaluate<string>(Save + ".title"));
            page.ClickId("profile-context");
            page.Evaluate<bool>("(() => { const context = document.getElementById('profile-context'); context.setSelectionRange(context.value.length, context.value.length); return true; })()");
            page.TypeText("!");
            Assert.False(page.Evaluate<bool>(Save + ".disabled"));
            Assert.Equal("", page.Evaluate<string>(Save + ".title"));
            page.Key("Backspace", 8);
            Assert.True(page.Evaluate<bool>(Save + ".disabled"));
            Assert.Equal("Nothing changed yet.", page.Evaluate<string>(Save + ".title"));
            return true;
        });

        var language = Run([.. edit, ChooseOption("profile-call-language", "zh")]);
        Assert.False(language.IsDisabled("save-profile"));

        var created = Run([.. rig.Sent.Select(Deliver), Click("nav-profiles"), Click("new-profile"), TypeIn("profile-name", "Fresh"),
            ChooseOption("profile-user-language", "ja"), ChooseOption("profile-call-language", "en")]);
        Assert.False(created.IsDisabled("save-profile"));
    }

    [Fact]
    public void The_transcripts_Copy_says_why_it_waits_until_an_entry_arrives_and_then_says_nothing_of_it()
    {
        const string NothingYet = "Nothing to copy: the transcript holds nothing yet.";
        var empty = Run();
        Assert.True(empty.IsDisabled("copy-transcript"));
        Assert.Contains($"title=\"{NothingYet}\"", empty.Dom, StringComparison.Ordinal);

        var entry = TranscriptCopyPageTests.Kinds[0].Entry;
        var offered = Run(Deliver(WindowMessages.Entry(entry)));
        Assert.False(offered.IsDisabled("copy-transcript"));
        Assert.DoesNotContain(NothingYet, offered.Dom, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void The_reasons_fit_beside_their_controls_and_overflow_nothing(int width, int height, TextSize size)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseTextSize(size).IsSaved);
        rig.PageLoaded();
        RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Click("nav-audio-devices"), Reveal(Check),
            NoHorizontalOverflow(), FitsWithoutClipping("#call-app-check-label"), WithinViewport(Check),
        ]);
        var voices = RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Click("nav-voices"), Reveal("voices-used-now-engine"),
            NoHorizontalOverflow(), FitsWithoutClipping("#voices-used-now-engine"),
        ]);
        Assert.EndsWith("Choose headphones first.", voices.TextOf("voices-used-now-engine"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("nav-outgoing", "open-mic-pause", "[data-step-target='open-mic-pause'][data-step-dir='-1']", "set-open-mic-pause", "100")]
    [InlineData("nav-outgoing", "open-mic-maximum", "[data-step-target='open-mic-maximum'][data-step-dir='-1']", "set-open-mic-maximum", "1000")]
    [InlineData("nav-incoming", "incoming-pause", "[data-step-target='incoming-pause'][data-step-dir='-1']", "set-incoming-pause", "100")]
    [InlineData("nav-incoming", "incoming-maximum", "[data-step-target='incoming-maximum'][data-step-dir='-1']", "set-incoming-maximum", "1000")]
    [InlineData("nav-outgoing", "outgoing-lag-limit", "[data-lag-target='outgoing-lag-limit'][data-step-dir='-1']", "set-outgoing-lag-limit", "none")]
    [InlineData("nav-incoming", "incoming-lag-limit", "[data-lag-target='incoming-lag-limit'][data-step-dir='-1']", "set-incoming-lag-limit", "none")]
    public void Stepping_any_of_the_six_steppers_down_to_its_bound_with_Space_keeps_focus_in_its_group_and_sends_nothing_more(
        string navId, string fieldId, string minusSelector, string intent, string expectedBoundWire)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(2000).IsSaved);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetIncomingMaximumMilliseconds(2000).IsSaved);
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(2000).IsSaved);
        Assert.True(rig.Settings.SetIncomingLagLimitMilliseconds(2000).IsSaved);
        rig.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(navId);
            page.Evaluate<bool>($"(document.querySelector({System.Text.Json.JsonSerializer.Serialize(minusSelector)}).focus(), true)");
            page.KeyWithText(" ", 32, " ");

            var first = Assert.Single(page.Intents());
            var json = JsonNode.Parse(first)!;
            Assert.Equal(intent, (string?)json["name"]);
            Assert.Equal(expectedBoundWire, (string?)json["arguments"]!["value"]);

            // The host confirms; the minus button is disabled for assistive tech, focus stays in its group, and Tab moves in order.
            var before = rig.Sent.Count;
            rig.PageSays(first);
            rig.Settle();
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.True(page.Evaluate<bool>($"document.querySelector({System.Text.Json.JsonSerializer.Serialize(minusSelector)}).disabled"));
            Assert.Equal(fieldId, page.Evaluate<string>("document.activeElement.id"));
            Assert.True(page.Evaluate<bool>("Boolean(document.activeElement.closest('.stepper-input'))"));

            // Attempting to act on the disabled minus button sends nothing more.
            page.Evaluate<bool>($"(document.querySelector({System.Text.Json.JsonSerializer.Serialize(minusSelector)}).click(), true)");
            Assert.Single(page.Intents());

            // Tab continues in order inside the stepper's own group (to the + button).
            page.Key("Tab", 9);
            Assert.Equal("1", page.Evaluate<string>("document.activeElement.dataset.stepDir || ''"));
            Assert.True(page.Evaluate<bool>("Boolean(document.activeElement.closest('.stepper-input'))"));
            return true;
        });
    }

    [Theory]
    [InlineData("microphone-choice", "choose-microphone")]
    [InlineData("headphones-choice", "choose-headphones")]
    [InlineData("call-app-choice", "choose-call-app")]
    public void Keyboard_selection_in_an_Audio_list_keeps_focus_and_handles_a_second_choice_while_waiting(string selectId, string intentName)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var mic2 = rig.Edge.AddMicrophone("mic-2", "Second microphone");
        var mic3 = rig.Edge.AddMicrophone("mic-3", "Third microphone");
        var hp2 = rig.Edge.AddHeadphones("hp-2", "Second headphones", StandInAudioEdge.Mono48k);
        var hp3 = rig.Edge.AddHeadphones("hp-3", "Third headphones", StandInAudioEdge.Mono48k);
        var app1 = new CallAppChoice(@"C:\Apps\Alpha\Alpha.exe", "Alpha", "Alpha Inc.");
        var app2 = new CallAppChoice(@"C:\Apps\Beta\Beta.exe", "Beta", "Beta Inc.");
        var app3 = new CallAppChoice(@"C:\Apps\Gamma\Gamma.exe", "Gamma", "Gamma Inc.");
        rig.Edge.AddProcess(101, 0, 201, app1.Path, app1.ProductName, app1.CompanyName);
        rig.Edge.AddProcess(102, 0, 202, app2.Path, app2.ProductName, app2.CompanyName);
        rig.Edge.AddProcess(103, 0, 203, app3.Path, app3.ProductName, app3.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(app1).IsSaved);
        rig.Settle();
        rig.PageLoaded();

        var expectedSecond = selectId switch
        {
            "microphone-choice" => mic2.Endpoint.Id,
            "headphones-choice" => hp2.Endpoint.Id,
            _ => app2.Path,
        };
        var expectedThird = selectId switch
        {
            "microphone-choice" => mic3.Endpoint.Id,
            "headphones-choice" => hp3.Endpoint.Id,
            _ => app3.Path,
        };
        var argKey = selectId == "call-app-choice" ? "path" : "endpointId";

        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-audio-devices");
            page.Evaluate<bool>($"(document.getElementById('{selectId}').focus(), true)");
            page.Key("ArrowDown", 40);

            // Focus stays on the list while save #1 waits.
            Assert.Equal(selectId, page.Evaluate<string>("document.activeElement.id"));
            var first = Assert.Single(page.Intents());
            Assert.Equal(intentName, (string?)JsonNode.Parse(first)!["name"]);
            Assert.Equal(expectedSecond, (string?)JsonNode.Parse(first)!["arguments"]![argKey]);

            // Choosing the same option again while it waits does not send it twice.
            page.Evaluate<bool>($"(() => {{ const s = document.getElementById('{selectId}'); s.value = {System.Text.Json.JsonSerializer.Serialize(expectedSecond)}; s.dispatchEvent(new Event('change', {{ bubbles: true }})); return true; }})()");
            Assert.Single(page.Intents());

            // A second distinct choice made by keyboard meanwhile is sent once in order, not dropped unseen.
            page.Key("ArrowDown", 40);
            Assert.Equal(selectId, page.Evaluate<string>("document.activeElement.id"));
            var intents = page.Intents();
            Assert.Equal(2, intents.Length);
            Assert.Equal(expectedThird, (string?)JsonNode.Parse(intents[1])!["arguments"]![argKey]);

            // Stepping past the end while waiting does not send the last option twice.
            page.Key("ArrowDown", 40);
            Assert.Equal(2, page.Intents().Length);

            var before = rig.Sent.Count;
            foreach (var intent in intents)
            {
                rig.PageSays(intent);
            }

            rig.Settle();
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.Equal(selectId, page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal(expectedThird, page.Evaluate<string>($"document.getElementById('{selectId}').value"));
            return true;
        });
    }

    [Fact]
    public void Call_app_list_with_no_running_programs_tells_assistive_tech_it_is_unavailable_and_keeps_focus_out_of_body()
    {
        using var rig = new AppRig();
        var app1 = new CallAppChoice(@"C:\Apps\Alpha\Alpha.exe", "Alpha", "Alpha Inc.");
        var process = rig.Edge.AddProcess(101, 0, 201, app1.Path, app1.ProductName, app1.CompanyName);
        rig.Settle();
        rig.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-audio-devices");
            page.Evaluate<bool>("(document.getElementById('call-app-choice').focus(), true)");
            Assert.Equal("call-app-choice", page.Evaluate<string>("document.activeElement.id"));

            var before = rig.Sent.Count;
            rig.Edge.RemoveProcess(process);
            rig.Settle();
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.True(page.Evaluate<bool>("document.getElementById('call-app-choice').disabled"));
            Assert.Equal("true", page.Evaluate<string>("document.getElementById('call-app-choice').getAttribute('aria-disabled')"));
            Assert.Equal("call-app-title", page.Evaluate<string>("document.activeElement.id"));
            return true;
        });
    }
}

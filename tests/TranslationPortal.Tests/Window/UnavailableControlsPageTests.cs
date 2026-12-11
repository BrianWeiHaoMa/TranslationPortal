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
        Assert.Equal("", present.TextOf(CheckWords));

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
            Assert.Equal("", page.TextOf(CheckWords));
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
        Assert.Equal("Pass-through", off.TextOf("call-app-check-label"));
        Assert.Equal("", off.TextOf(CheckWords));

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-audio-devices")], "", page =>
        {
            Assert.Equal("Switch to Pass-through", page.TextOf("call-app-check-label"));
            Assert.Equal("The call will hear your own voice.", page.TextOf(CheckWords));
            page.ClickId(Check);
            var ask = JsonNode.Parse(Assert.Single(page.Intents()))!;
            Assert.Equal("pass-through", (string?)ask["arguments"]!["mode"]);
            return true;
        });

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
        var passing = Run([.. rig.Sent.Select(Deliver), Click("nav-audio-devices")]);
        Assert.Equal("In Pass-through · speak now", passing.TextOf("call-app-check-label"));
        Assert.Equal("", passing.TextOf(CheckWords));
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
}

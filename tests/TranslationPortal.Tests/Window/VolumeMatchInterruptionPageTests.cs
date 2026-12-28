using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Match my volume when something comes between its steps: a lost device, another view, a dialog over the panel, a page
/// that goes, and messages that cross.
/// </summary>
public sealed class VolumeMatchInterruptionPageTests
{
    private const string NotSaved = "could not be saved";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_interrupted_match_is_started_again_only_from_its_own_panel(bool refusedAtStart)
    {
        InPage((app, page) =>
        {
            Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
            page.Relay();
            page.OpenPanel();
            if (refusedAtStart)
            {
                page.Headphones!.RefusesToOpen = true;
                page.Headphones.Remove();
                page.Page.ClickId(VolumeMatchPage.Start);
            }
            else
            {
                page.StartTest();
                page.Headphones!.Remove();
            }

            page.Relay();
            page.Page.ClickId("nav-audio-devices");
            page.Headphones.RefusesToOpen = false;
            page.Headphones.Return();
            app.Gemini.SetReady(true);
            Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
            page.Relay();
            const string retry = "document.querySelector('#headphone-test-refusal .message-retry')";
            Assert.Equal("Match my volume", page.Page.Evaluate<string>($"({retry}.id = 'retry-under-test', {retry}.textContent)"));
            page.Press("retry-under-test");
            Assert.False((bool)app.View["headphoneTest"]!["active"]!);
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
            Assert.EndsWith("Each test can cost money", page.Text("volume-match-engine"), StringComparison.Ordinal);
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            Assert.True(page.Shows(VolumeMatchPage.Start));
            Assert.Empty(app.Steps.Given<RecognizeGiven>());
        });
    }

    [Fact]
    public void A_dialog_over_the_panel_hands_its_prompt_and_Cancel_to_the_transcript()
    {
        InPage((app, page) =>
        {
            page.OpenPanel();
            page.StartTest();
            Assert.False(page.Shows("cancel") || page.Shows("headphone-test-status"));
            page.Page.ClickId("profile-chip");
            page.Page.ClickId("profile-menu-edit");
            Assert.False(page.Shows(VolumeMatchPage.Cancel));
            Assert.Equal("Hold F8 and say one sentence at your normal call volume.", page.Text("headphone-test-status"));
            page.Press("cancel");
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
        });
    }

    [Fact]
    public void One_control_ends_a_preview_wherever_the_panel_stands()
    {
        InPage((app, page) =>
        {
            page.MatchOneSentence();
            page.Press(VolumeMatchPage.Preview);
            Assert.Equal((true, false), (page.Shows(VolumeMatchPage.Stop), page.Shows("cancel")));
            page.Page.ClickId(VolumeMatchPage.Toggle);
            Assert.Equal((false, true), (page.Shows(VolumeMatchPage.Stop), page.Shows("cancel")));
            page.Page.ClickId("nav-general");
            page.Page.ClickId("nav-outgoing");
            page.Page.ClickId(VolumeMatchPage.Toggle);
            Assert.Equal((true, false), (page.Shows(VolumeMatchPage.Stop), page.Shows("cancel")));
        });
    }

    [Fact]
    public void Stop_acts_though_the_preview_it_ends_is_not_yet_answered()
    {
        InPage((app, page) =>
        {
            page.MatchOneSentence();
            var before = app.Sent.Count;
            page.Click(VolumeMatchPage.Preview);
            page.HandToApp();
            page.Page.Deliver(app.Sent.Skip(before).Last(message => JsonNode.Parse(message)?["volumeMatch"]?["previewToken"] is not null));
            page.Press(VolumeMatchPage.Stop);
            Assert.Null((string?)app.View["volumeMatch"]!["previewToken"]);
            Assert.True(page.Shows(VolumeMatchPage.Preview));
        });
    }

    [Fact]
    public void A_failed_save_outlives_the_page_that_asked_until_the_level_is_saved()
    {
        InPage((app, page) =>
        {
            page.MatchOneSentence();
            using (app.DenyCreatingSettingsFiles())
            {
                page.Click(VolumeMatchPage.Apply);
                page.HandToApp();
                Assert.DoesNotContain(SaveFeedback(app), words => words.Contains(NotSaved, StringComparison.Ordinal));
                app.PageFails();
                app.PageLoaded();
                Assert.Contains(NotSaved, SaveFeedback(app)[^1], StringComparison.Ordinal);
            }

            Assert.True((bool)app.PageAsks(901, "set-outgoing-voice-volume", new() { ["value"] = "0.3" })["accepted"]!);
            app.PageFails();
            app.PageLoaded();
            Assert.Equal("", SaveFeedback(app)[^1]);
        });
    }

    [Fact]
    public void A_second_failed_save_takes_the_first_ones_words_back_from_the_shell()
    {
        InPage((app, page) =>
        {
            page.MatchOneSentence();
            string words;
            using (app.DenyCreatingSettingsFiles())
            {
                words = FailAwayFromThePanel(page);
                page.Page.ClickId("nav-outgoing");
                page.Press(VolumeMatchPage.Apply);
                Assert.Equal(words, page.Text(VolumeMatchPage.Refusal));
                Assert.Equal(1, page.Showing(words));

                // Hearing the level again saves nothing.
                page.Press(VolumeMatchPage.Preview);
                Assert.Equal(1, page.Showing(words));
                page.Press(VolumeMatchPage.Stop);
                FailAwayFromThePanel(page);
            }

            // A level chosen since leaves nothing unsaved.
            Assert.True(app.Settings.SetOutgoingVoiceVolume(0.7).IsSaved);
            page.Relay();
            Assert.Equal(0, page.Showing(words));
        });
    }

    private static string FailAwayFromThePanel(VolumeMatchPage page)
    {
        page.Click(VolumeMatchPage.Apply);
        page.HandToApp();
        page.Page.ClickId("nav-general");
        page.Relay();
        var words = page.Text("note-text");
        Assert.Contains(NotSaved, words, StringComparison.Ordinal);
        Assert.Equal(1, page.Showing(words));
        return words;
    }

    [Fact]
    public void Apply_never_saves_a_later_result_than_the_one_shown()
    {
        InPage((app, page) =>
        {
            page.Page.ClickId("start-headphone-test");
            page.Relay();
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
            page.Relay();
            page.Speak();
            page.Voice();
            page.Press(VolumeMatchPage.FromSession);
            var shown = page.Text(VolumeMatchPage.Status);
            var first = (string?)app.View["volumeMatch"]!["offer"]!["token"];

            // A louder second sentence has its own result, which the page has not been given.
            app.Keyboard.Down(KeyboardKey.F8);
            app.Settle();
            page.Microphone.Feed(VolumeMatchRig.Phrase(0.25f));
            app.Advance(TimeSpan.FromMilliseconds(300));
            app.Keyboard.Up(KeyboardKey.F8);
            app.Settle();
            app.Advance(TimeSpan.FromMilliseconds(50));
            app.Steps.EndRecognize("もういちど");
            app.Steps.EndTranslate("Once more.");
            app.Steps.EndSynthesize(new SynthesizedClip(VolumeMatchRig.Phrase(0.25f, 24_000), 24_000));
            app.Settle();
            app.Acknowledge(2);
            app.Advance(TimeSpan.FromSeconds(1));
            app.Settle();
            Assert.NotEqual(first, (string?)app.View["volumeMatch"]!["offer"]!["token"]);

            Assert.Equal(shown, page.Text(VolumeMatchPage.Status));
            page.Click(VolumeMatchPage.Apply);
            page.HandToApp();
            Assert.Equal(0.4, app.Settings.Current.OutgoingVoiceVolume);
            page.HandToPage();
            Assert.Equal(1, page.Showing("The test or its settings changed."));
            Assert.Equal("Match your mic at 50% · Translated voice 40% → 50%", page.Text(VolumeMatchPage.Status));
        });
    }

    [Fact]
    public void On_Session_a_running_match_still_says_what_to_say()
    {
        InPage((app, page) =>
        {
            Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
            page.Relay();
            page.OpenPanel();
            page.StartTest();
            page.Page.ClickId("nav-session");
            Assert.Equal("Say one sentence at your normal call volume, then pause.", page.Text("headphone-test-status"));
            Assert.True(page.Shows("cancel"));
            page.Press("cancel");
            Assert.False(page.Shows("headphone-test-status"));
        }, 533, 387);
    }

    [Fact]
    public void A_result_that_expires_under_the_keyboard_keeps_its_place_on_Session()
    {
        InPage((_, page) =>
        {
            page.MatchOneSentence();
            page.Page.ClickId("nav-session");
            Assert.True(page.Page.Evaluate<bool>("(document.getElementById('session-volume-match').focus(), true)"));
            page.Headphones!.Remove();
            page.Relay();
            Assert.False(page.Shows(VolumeMatchPage.FromSession));
            Assert.Equal("session-view", page.Focused());
        });
    }

    private static List<string> SaveFeedback(AppRig app) => [.. app.Sent.Select(text => JsonNode.Parse(text)!)
        .Where(message => (string?)message["type"] == WindowMessages.SaveFeedbackType).Select(message => (string)message["text"]!)];

    private static void InPage(Action<AppRig, VolumeMatchPage> act, int width = 1280, int height = 800)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page => act(app, page), width, height);
    }
}

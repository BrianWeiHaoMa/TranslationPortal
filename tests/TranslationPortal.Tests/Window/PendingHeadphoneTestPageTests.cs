using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Composed and operated checks for pending headphone tests: superseding a pending Translating switch keeps speech and
/// microphone sound off VB-CABLE, a pending test survives a refused F9 switch when VB-CABLE disappears, and holding
/// push-to-talk through Hotkeys across test preparation prompts a release before capturing (G6, G8, G21, G26, G29, G30).
/// </summary>
public sealed class PendingHeadphoneTestPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const string Plays = " The test plays in your headphones.";

    private static void DeliverNew(AppRig app, PointerSession page, ref int cursor)
    {
        var messages = app.Sent;
        for (; cursor < messages.Count; cursor++)
        {
            page.Deliver(messages[cursor]);
        }
    }

    private static void AnswerLatestIntents(AppRig app, PointerSession page, ref int intentCursor, ref int sentCursor)
    {
        var intents = page.Intents();
        for (; intentCursor < intents.Length; intentCursor++)
        {
            app.PageSays(intents[intentCursor]);
        }

        DeliverNew(app, page, ref sentCursor);
    }

    private static void AcknowledgeEntry(AppRig app, PointerSession page, int number, ref int sentCursor)
    {
        DeliverNew(app, page, ref sentCursor);
        var ack = page.Evaluate<string[]>("window.standInPosted")
            .Last(message =>
            {
                var node = JsonNode.Parse(message)!;
                return (string?)node["type"] == WindowMessages.AcknowledgedType && (int?)node["number"] == number;
            });
        app.PageSays(ack);
        app.Advance(TimeSpan.FromMilliseconds(500));
        DeliverNew(app, page, ref sentCursor);
    }

    [Theory]
    [InlineData(OutgoingCaptureStyle.OpenMic, false)]
    [InlineData(OutgoingCaptureStyle.PushToTalk, true)]
    public async Task Start_translating_then_Test_in_headphones_while_preparing_voices_test_only_on_headphones(
        OutgoingCaptureStyle style, bool useF9)
    {
        using var app = new AppRig();
        var mic = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(app.Settings.SetOutgoingCaptureStyle(style).IsSaved);
        if (style == OutgoingCaptureStyle.OpenMic)
        {
            Assert.True(app.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        }

        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        using var preparation = app.Local.HoldPreparation();
        using var stillHeld = app.Local.HoldPreparation();
        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            if (useF9)
            {
                app.Tap(KeyboardKey.F9);
                DeliverNew(app, page, ref sentCursor);
            }
            else
            {
                page.ClickId("start-call");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            }

            Assert.True((bool)app.View["outgoing"]!["translatingPending"]!);
            page.ClickId("start-headphone-test");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            var preparingStatus = page.TextOf("headphone-test-status");
            Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);

            preparation.Finish();
            app.WaitForView(view => style == OutgoingCaptureStyle.OpenMic
                ? (bool)view["headphoneTest"]!["awaitingSpeech"]!
                : (bool)view["headphoneTest"]!["awaitingHold"]!);
            DeliverNew(app, page, ref sentCursor);
            var armedStatus = page.TextOf("headphone-test-status");
            // No Translating mode cue played on the headphones before test speech (G30).
            var cuesBeforeSpeech = Signals.NonSilent(headphones.HandedToEveryStream);

            if (style == OutgoingCaptureStyle.OpenMic)
            {
                mic.Feed(SpeechSamples.Vowels(2 * Rate));
                app.Advance(TimeSpan.FromMilliseconds(1200));
            }
            else
            {
                app.Keyboard.Down(KeyboardKey.F8);
                app.Settle();
                mic.Sound = _ => 0.25f;
                app.Advance(TimeSpan.FromMilliseconds(300));
                app.Keyboard.Up(KeyboardKey.F8);
                app.Settle();
                app.Advance(TimeSpan.FromMilliseconds(50));
            }

            app.Steps.EndRecognize("こんにちは");
            app.Steps.EndTranslate("Hello");
            app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), 48_000), 48_000));
            app.Settle();
            AcknowledgeEntry(app, page, 1, ref sentCursor);
            return (preparingStatus, armedStatus, cuesBeforeSpeech, EntryText: page.TextOf("entry-1"));
        });

        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.Equal("Getting the headphone test ready.", seen.preparingStatus);
        Assert.Equal(style == OutgoingCaptureStyle.OpenMic ? "Speak." + Plays : "Hold F8 and speak." + Plays, seen.armedStatus);
        Assert.Empty(seen.cuesBeforeSpeech);
        Assert.Equal("off", app.Mode);
        Assert.True((bool)app.Entry(1)["isTest"]!);
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Contains("Hello", seen.EntryText, StringComparison.Ordinal);
        Assert.Contains(0.25f, headphones.HandedToEveryStream);
        Assert.All(app.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Test_then_F9_while_preparing_arms_the_test_when_virtual_microphone_disappears(bool loseCable)
    {
        using var app = new AppRig();
        var mic = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        using var preparation = app.Local.HoldPreparation();
        using var stillHeld = app.Local.HoldPreparation();
        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("start-headphone-test");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("Getting the headphone test ready.", page.TextOf("headphone-test-status"));

            app.Tap(KeyboardKey.F9);
            DeliverNew(app, page, ref sentCursor);
            Assert.True((bool)app.View["outgoing"]!["translatingPending"]!);
            Assert.True((bool)app.View["headphoneTest"]!["active"]!);

            if (loseCable)
            {
                app.Cable!.Remove();
                app.WaitForView(view => (bool?)view["outgoing"]?["setback"]?["refused"] == true);
                DeliverNew(app, page, ref sentCursor);
                Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
                Assert.True((bool)app.View["headphoneTest"]!["active"]!);
            }

            preparation.Finish();
            app.WaitForView(view => loseCable
                ? (bool)view["headphoneTest"]!["awaitingHold"]!
                : (string?)view["outgoing"]!["mode"] == "translating");
            DeliverNew(app, page, ref sentCursor);

            var statusAfter = page.TextOf("headphone-test-status");
            var refusalShown = !page.Evaluate<bool>("document.getElementById('refusal').hidden");
            mic.Sound = _ => 0.1f;
            app.Hold();
            app.Steps.EndRecognize("こんにちは");
            app.Steps.EndTranslate("Hello");
            app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), 48_000), 48_000));
            app.Settle();
            AcknowledgeEntry(app, page, 1, ref sentCursor);
            return (statusAfter, refusalShown, Mode: app.Mode, IsTest: (bool)app.Entry(1)["isTest"]!);
        });

        await preparation.Entered.WaitAsync(EventWait.Limit);
        if (loseCable)
        {
            Assert.True(seen.refusalShown);
            Assert.Equal("off", seen.Mode);
            Assert.Equal("Hold F8 and speak." + Plays, seen.statusAfter);
            Assert.True(seen.IsTest);
            Assert.Contains(0.25f, headphones.HandedToEveryStream);
            Assert.All(app.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
        }
        else
        {
            Assert.Equal("translating", seen.Mode);
            Assert.False(seen.IsTest);
            Assert.NotEmpty(app.ClipFrames());
        }
    }

    [Theory]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    public async Task Holding_push_to_talk_via_Hotkeys_during_test_preparation_prompts_release_then_clears_on_release(
        int width, int height, bool holdPastActivation)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        using var preparation = app.Local.HoldPreparation();
        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("start-headphone-test");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("Getting the headphone test ready.", page.TextOf("headphone-test-status"));

            // Press push-to-talk through the real Hotkeys edge while the test is still preparing.
            app.Keyboard.Down(KeyboardKey.F8);
            app.Settle();
            if (!holdPastActivation)
            {
                app.Keyboard.Up(KeyboardKey.F8);
                app.Settle();
            }

            preparation.Finish();
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
            DeliverNew(app, page, ref sentCursor);

            var promptAtArming = page.TextOf("headphone-test-status");
            var fits = page.Evaluate<bool>("""
                (() => {
                  const status = document.getElementById('headphone-test-status');
                  const pane = document.getElementById('session-view');
                  const main = document.querySelector('main');
                  const box = status.getBoundingClientRect();
                  const bounds = pane.getBoundingClientRect();
                  return !status.hidden && box.left >= bounds.left - 0.5 && box.right <= bounds.right + 0.5
                    && status.scrollWidth <= status.clientWidth + 1 && main.scrollWidth <= main.clientWidth + 1;
                })()
                """);
            var stepsAtArming = app.Local.Steps.Count;
            string promptAfterRelease = promptAtArming;

            if (holdPastActivation)
            {
                app.Advance(TimeSpan.FromMilliseconds(200));
                Assert.Empty(app.Local.Steps);
                app.Keyboard.Up(KeyboardKey.F8);
                app.WaitForView(view => !(bool)view["headphoneTest"]!["releaseHoldFirst"]!);
                DeliverNew(app, page, ref sentCursor);
                promptAfterRelease = page.TextOf("headphone-test-status");
                Assert.Empty(app.Local.Steps);
            }

            // The next hold captures once as a test utterance (G8, G29).
            app.Hold();
            DeliverNew(app, page, ref sentCursor);
            return (promptAtArming, promptAfterRelease, fits, stepsAtArming, StepsAfterHold: app.Local.Steps.Count);
        });

        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.True(seen.fits);
        Assert.Equal(0, seen.stepsAtArming);
        Assert.Equal(
            holdPastActivation ? "Release F8, then hold it again." + Plays : "Hold F8 and speak." + Plays,
            seen.promptAtArming);
        Assert.Equal("Hold F8 and speak." + Plays, seen.promptAfterRelease);
        Assert.Equal(1, seen.StepsAfterHold);
        Assert.True((bool)app.Entry(1)["isTest"]!);
    }

    [Fact]
    public void Cancelling_a_held_test_while_switching_to_open_mic_prompts_release_then_starts_open_mic()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("start-headphone-test");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
            DeliverNew(app, page, ref sentCursor);

            app.Keyboard.Down(KeyboardKey.F8);
            app.Settle();
            Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
            app.Settle();
            app.PageAsks(901, Intent.CancelName);
            DeliverNew(app, page, ref sentCursor);
            var whileHeld = page.TextOf("headphone-test-status");

            app.Keyboard.Up(KeyboardKey.F8);
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingSpeech"]!);
            DeliverNew(app, page, ref sentCursor);
            var afterRelease = page.TextOf("headphone-test-status");
            return (whileHeld, afterRelease);
        });

        Assert.Equal("Release F8 to switch to Open mic.", seen.whileHeld);
        Assert.Equal("Speak." + Plays, seen.afterRelease);
    }
}

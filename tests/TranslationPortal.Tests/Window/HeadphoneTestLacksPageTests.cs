using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Before a headphone test can run, both the empty-state test button and the transcript head's test switch name every
/// lack the test has in the setup list's own order and words (never the virtual microphone, which a test does not need
/// under G29), fit inside their box at 800x580 and at the largest text size, expose the same list to pointer and screen
/// reader, and remove each lack alone as its row becomes ready (G21, G29).
/// </summary>
public sealed class HeadphoneTestLacksPageTests
{
    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    // 800x580 zoomed to the largest text size (150%).
    [InlineData(533, 387)]
    public void First_run_disabled_test_names_every_lack_in_setup_order_never_virtual_mic_and_removes_each_as_readied(
        int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        var allMissing = app.View.ToJsonString();

        app.Local.SetReady(true);
        app.Settle();
        var afterEngine = app.View.ToJsonString();

        app.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        Assert.True(app.Settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
        app.Settle();
        var afterMic = app.View.ToJsonString();

        app.MakeHeadphonesPresent();
        app.Settle();
        var afterHeadphones = app.View.ToJsonString();

        var profileId = app.Settings.CreateProfile("Call", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(profileId).IsSaved);
        app.Settle();
        var testReadyNoCable = app.View.ToJsonString();

        OperateAtCssViewport(width, height, [.. app.Sent.Take(1).Select(Deliver), Deliver(allMissing)], "", page =>
        {
            string CheckReasonFits()
            {
                return page.Evaluate<string>("""
                    (() => {
                      const el = document.getElementById('start-headphone-test-reason');
                      const btn = document.getElementById('start-headphone-test');
                      if (el.hidden) return 'hidden';
                      if (btn.getAttribute('aria-describedby') !== el.id) return 'missing aria-describedby';
                      const box = el.getBoundingClientRect();
                      const inner = el.closest('.transcript-empty-inner').getBoundingClientRect();
                      if (box.left < inner.left - 0.5 || box.right > inner.right + 0.5) return 'outside container';
                      if (box.left < -0.5 || box.right > innerWidth + 0.5) return 'outside viewport';
                      if (el.scrollWidth > el.clientWidth + 1) return 'clipped horizontally';
                      return el.textContent;
                    })()
                    """);
            }

            // Setup list order: Engine, Microphone & headphones (Microphone, Headphones), Profile; never Virtual microphone.
            const string ExpectedAll = "Test needs: Engine not ready · Microphone not chosen · Headphones not chosen · No profile yet";
            Assert.Equal(ExpectedAll, CheckReasonFits());
            Assert.DoesNotContain("Virtual microphone", CheckReasonFits(), StringComparison.OrdinalIgnoreCase);

            page.Deliver(afterEngine);
            Assert.Equal("Test needs: Microphone not chosen · Headphones not chosen · No profile yet", CheckReasonFits());

            page.Deliver(afterMic);
            Assert.Equal("Test needs: Headphones not chosen · No profile yet", CheckReasonFits());

            page.Deliver(afterHeadphones);
            Assert.Equal("Test needs: No profile yet", CheckReasonFits());

            // Virtual microphone is still missing, yet the test has no lacks left and enables cleanly, described now by the
            // note that only the user will hear it.
            page.Deliver(testReadyNoCable);
            Assert.True(page.Evaluate<bool>("document.getElementById('start-headphone-test-reason').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('start-headphone-test').disabled"));
            Assert.Equal("start-headphone-test-note", page.Evaluate<string?>("document.getElementById('start-headphone-test').getAttribute('aria-describedby')"));
            return true;
        });
    }

    [Fact]
    public void Headphone_test_switch_in_transcript_head_says_every_lack_to_pointer_and_screen_reader()
    {
        using var app = new AppRig(withCable: false);
        app.Local.SetReady(false);
        app.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        Assert.True(app.Settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
        app.PageLoaded();
        app.Settle();
        var threeMissing = app.View.ToJsonString();

        app.MakeHeadphonesPresent();
        app.Settle();
        var twoMissing = app.View.ToJsonString();

        app.Local.SetReady(true);
        var profileId = app.Settings.CreateProfile("Call", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(profileId).IsSaved);
        app.Settle();
        var readyWithoutCable = app.View.ToJsonString();

        var entry = WindowMessages.Entry(new TranscriptEntry(
            1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(500), IsTest: true));

        OperateAtCssViewport(800, 580, [.. app.Sent.Take(1).Select(Deliver), Deliver(threeMissing)], "", page =>
        {
            SwitchState ReadSwitch() => page.Evaluate<SwitchState>("""
                (() => {
                  const sw = document.getElementById('headphone-test-switch');
                  const id = sw.getAttribute('aria-describedby');
                  const desc = id ? document.getElementById(id)?.textContent ?? '' : '';
                  const note = document.getElementById('headphone-test-switch-reason');
                  return {
                    hidden: sw.hidden,
                    disabled: sw.disabled,
                    label: sw.getAttribute('aria-label') ?? '',
                    title: sw.title,
                    describedBy: id ?? '',
                    description: desc,
                    noteText: note?.textContent ?? '',
                    noteHidden: note?.hidden ?? true,
                  };
                })()
                """);

            // While the transcript is empty, the head switch is hidden and carries no stale title or description.
            var hiddenOnEmpty = ReadSwitch();
            Assert.True(hiddenOnEmpty.Hidden);
            Assert.Equal("", hiddenOnEmpty.Title);
            Assert.Equal("", hiddenOnEmpty.DescribedBy);
            Assert.Equal("", hiddenOnEmpty.NoteText);
            Assert.True(hiddenOnEmpty.NoteHidden);

            page.Deliver(entry);
            var first = ReadSwitch();
            const string ExpectedThree = "Test needs: Engine not ready · Headphones not chosen · No profile yet";
            Assert.False(first.Hidden);
            Assert.True(first.Disabled);
            Assert.Equal("Test in headphones", first.Label);
            Assert.Equal(ExpectedThree, first.Title);
            Assert.NotEqual("", first.DescribedBy);
            Assert.Equal(ExpectedThree, first.Description);
            Assert.True(first.NoteHidden);
            Assert.DoesNotContain("Virtual microphone", first.Title, StringComparison.OrdinalIgnoreCase);

            page.Deliver(twoMissing);
            var second = ReadSwitch();
            const string ExpectedTwo = "Test needs: Engine not ready · No profile yet";
            Assert.Equal(ExpectedTwo, second.Title);
            Assert.Equal(ExpectedTwo, second.Description);

            page.Deliver(readyWithoutCable);
            var third = ReadSwitch();
            Assert.False(third.Hidden);
            Assert.False(third.Disabled);
            Assert.Equal("Test in headphones", third.Label);
            Assert.Equal("", third.Title);
            Assert.Equal("", third.DescribedBy);
            Assert.Equal("", third.NoteText);
            return true;
        });
    }

    private sealed record SwitchState(bool Hidden, bool Disabled, string Label, string Title, string DescribedBy, string Description, string NoteText, bool NoteHidden);
}

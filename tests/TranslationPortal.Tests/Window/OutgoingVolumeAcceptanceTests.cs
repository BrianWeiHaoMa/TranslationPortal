using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class OutgoingVolumeAcceptanceTests
{
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(300);

    [Fact]
    public void Page_volumes_control_the_live_microphone_cable_voice_and_headphone_copy_independently()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.PageLoaded();
        var edit = Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"),
            ChangeValue(Voice, "40"), ChangeValue(Original, "50"), ChangeValue(MonitorVolume, "60"));
        Assert.Equal(4, SendIntents(app, edit));
        Assert.Equal("Hear each translation when it plays to the call, at your own headphone volume.", edit.TextOf("outgoing-monitor-hint"));

        var cable = app.Cable!;
        microphone.Sound = _ => 0.125f;
        app.Advance(Period);
        Assert.Empty(app.ClipFrames());
        StartTranslatingFromPage(app);
        app.Advance(Period);
        Assert.False((bool)app.View["microphoneMeter"]!["capturing"]!);
        Assert.Equal(0.0625f, Assert.Single(app.ClipFrames().Distinct()));
        var shown = Run(Show(app), Click(Outgoing));
        Assert.True(shown.IsShown("outgoing-now"));
        Assert.Contains("your own voice", shown.TextOf("outgoing-now"), StringComparison.OrdinalIgnoreCase);

        SayOpenMicSentence(app, microphone);
        CompleteSpeech(app, "First sentence.");
        AcknowledgeOnOutgoingView(app, 1, "First sentence.");
        var cableBefore = cable.Handed.Length;
        app.Advance(Period + Period);
        Assert.Contains(cable.Handed[cableBefore..], sample => Math.Abs(sample - 0.1625f) < 0.0001f);
        Assert.Equal(9600, Signals.NonSilent(headphones.HandedToEveryStream).Length);
        Assert.All(Signals.NonSilent(headphones.HandedToEveryStream), sample => Assert.InRange(sample, 0.1499f, 0.1501f));

        var silence = Run(Show(app), Click(Outgoing), ChangeValue(Original, "0"), ChangeValue(MonitorVolume, "0"));
        Assert.Equal(2, SendIntents(app, silence, 10));
        cableBefore = cable.Handed.Length;
        app.Advance(Period);
        Assert.Empty(Signals.NonSilent(cable.Handed[cableBefore..]));
        Assert.Contains("call hears the translation", Run(Show(app), Click(Outgoing)).TextOf("outgoing-now"), StringComparison.Ordinal);

        SayOpenMicSentence(app, microphone);
        CompleteSpeech(app, "Second sentence.");
        AcknowledgeOnOutgoingView(app, 2, "Second sentence.");
        cableBefore = cable.Handed.Length;
        app.Advance(Period + Period);
        var cableVoice = Signals.NonSilent(Signals.Channel(cable.Handed[cableBefore..], 2, 0));
        Assert.Equal(9600, cableVoice.Length);
        Assert.All(cableVoice, sample => Assert.InRange(sample, 0.0999f, 0.1001f));
        Assert.Equal(9600, Signals.NonSilent(headphones.HandedToEveryStream).Length);
    }

    [Fact]
    public void The_page_original_volume_in_push_to_talk_only_carries_the_uncancelled_part_of_a_hold()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChangeValue(Original, "50"))));
        StartTranslatingFromPage(app);
        microphone.Sound = _ => .5f;
        app.Advance(Period);
        Assert.Empty(app.ClipFrames());

        var cable = app.Cable!;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Advance(Period);
        Assert.Equal(0.25f, Assert.Single(app.ClipFrames().Distinct()));

        Assert.Equal(1, SendIntents(app, Run(Show(app), Click("cancel")), 10));
        var afterCancel = cable.Handed.Length;
        microphone.Sound = _ => .75f;
        app.Advance(Period);
        app.Keyboard.Up(KeyboardKey.F8);
        app.Advance(Period);
        Assert.Empty(Signals.NonSilent(cable.Handed[afterCancel..]));
        Assert.Empty(app.Steps.Given<RecognizeGiven>());
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Equal([1], app.WithdrawnSent);
        Assert.Equal("translating", app.Mode);
    }

    private static void SayOpenMicSentence(AppRig app, StandInEndpoint microphone)
    {
        microphone.Sound = null;
        microphone.Feed(Signals.Stereo(SpeechSamples.Vowels(12_288).SelectMany(sample => Enumerable.Repeat(sample, 3)).ToArray()));
        app.Advance(TimeSpan.FromMilliseconds(770));
        Assert.True((bool)app.View["microphoneMeter"]!["capturing"]!);
        microphone.Sound = _ => 0.125f;
        app.Advance(TimeSpan.FromMilliseconds(1100));
        Assert.False((bool)app.View["microphoneMeter"]!["capturing"]!);
    }
}

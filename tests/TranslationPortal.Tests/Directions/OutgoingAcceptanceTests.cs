using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The outgoing direction's acceptance checks (product `Done when` 1, 5, and 8 short of its lag limit, and G18, G21,
/// G23 as they reach it), each assembled over Settings on a scratch folder, Audio on its edge stand-in, the scripted
/// engine, and the stand-in clock.
/// </summary>
public sealed class OutgoingAcceptanceTests
{
    private const int CableRate = 48_000;
    private const float FirstClip = -0.25f;
    private const float NextClip = -0.5f;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ClipLength = TimeSpan.FromMilliseconds(200);

    [Fact]
    public void The_hotkey_switches_from_off_through_translation_and_pass_through()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var cable = rig.Cable!;
        microphone.Sound = _ => 0.125f;
        rig.Advance(Second);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        Assert.Empty(rig.Given<RecognizeGiven>());
        microphone.Sound = null;

        Toggle(rig, OutgoingMode.Translating);
        const int captureRate = 16_000;
        float[] held = [.. Signals.Constant(0.125f, Second, captureRate), .. new float[10 * captureRate],
            .. Signals.Constant(0.375f, Second, captureRate)];
        rig.Press(HotkeyAction.PushToTalk);
        Assert.Equal(rig.Clock.Now, microphone.Feed(held));
        rig.Advance(12 * Second);
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        rig.Release(HotkeyAction.PushToTalk);
        microphone.Feed(Signals.Constant(0.5f, Second, captureRate));
        rig.Advance(Second);
        var recognition = Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(held, recognition.Samples);
        Assert.Equal(Language.Japanese, recognition.Language);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        Assert.Equal(Language.English, CompleteUtterance(rig, FirstClip).Language);
        AssertOnlyClip(cable.HandedToEveryStream, FirstClip);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        Toggle(rig, OutgoingMode.PassThrough);
        rig.Advance(0.1 * Second);
        var passThroughStart = cable.HandedToEveryStream.Length;
        var remark = Signals.Ramp(captureRate / 2);
        microphone.Feed(remark);
        rig.Advance(Second);
        // Pad the input so the expected conversion includes the transition from and back to silence.
        float[] padded = [.. new float[captureRate / 10], .. remark, .. new float[captureRate / 10]];
        var expected = Signals.Stereo(Resampler.ConvertWhole(padded, captureRate, CableRate));
        Assert.Equal(TrimSilence(expected), TrimSilence(cable.HandedToEveryStream[passThroughStart..]));
        Assert.Single(rig.Given<RecognizeGiven>());

        Toggle(rig, OutgoingMode.Translating);
        var translationStart = cable.HandedToEveryStream.Length;
        Hold(rig, microphone);
        CompleteUtterance(rig, NextClip);
        AssertOnlyClip(cable.HandedToEveryStream[translationStart..], NextClip);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        AssertStepCounts(rig, 2, 2, 2);
    }

    [Fact]
    public void Half_volume_carries_only_the_hold_and_cancel_ends_it_until_the_next_press()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent();
        var cable = rig.Cable!;
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Advance(0.1 * Second);
        var signal = Signals.Stereo(Signals.Ramp(CableRate));
        microphone.Feed(signal);
        rig.Advance(1.2 * Second);
        var passThrough = NonSilent(cable.HandedToEveryStream);
        Assert.Equal(signal, passThrough);

        var viewsBeforeTranslating = rig.Views.Count;
        Toggle(rig, OutgoingMode.Translating);
        var halfVolumeStart = cable.HandedToEveryStream.Length;
        microphone.Feed(Signals.Constant(0.5f, 0.2 * Second, CableRate, 2));
        rig.Advance(0.2 * Second);
        rig.Press(HotkeyAction.PushToTalk);
        Assert.Equal(rig.Clock.Now, microphone.Feed(signal));
        rig.Advance(Second);
        AssertHalfVolumePrefix(passThrough, cable.HandedToEveryStream[halfVolumeStart..]);
        rig.Release(HotkeyAction.PushToTalk);
        microphone.Feed(Signals.Constant(0.5f, 0.4 * Second, CableRate, 2));
        rig.Advance(0.4 * Second);
        var clipStart = cable.HandedToEveryStream.Length;
        AssertHalfVolumePrefix(passThrough, cable.HandedToEveryStream[halfVolumeStart..clipStart]);
        CompleteUtterance(rig, FirstClip);
        AssertOnlyClip(cable.HandedToEveryStream[clipStart..], FirstClip);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        var secondHoldStart = cable.HandedToEveryStream.Length;
        rig.Press(HotkeyAction.PushToTalk);
        microphone.Feed(signal);
        rig.Advance(Second);
        AssertHalfVolumePrefix(passThrough, cable.HandedToEveryStream[secondHoldStart..]);
        var cancelledAt = cable.HandedToEveryStream.Length;
        Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        microphone.Feed(Signals.Constant(0.5f, Second, CableRate, 2));
        rig.Advance(0.5 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);
        Assert.Empty(NonSilent(cable.HandedToEveryStream[cancelledAt..]));
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(2, rig.Withdrawn);
        AssertStepCounts(rig, 1, 1, 1);
        // While translating's preparation runs, the window shows the mode as it was (the G5 entry); every view after is translating.
        var afterRequest = rig.Views.Skip(viewsBeforeTranslating).ToList();
        Assert.All(afterRequest.TakeWhile(view => view.RoutePreparing), view => Assert.Equal(OutgoingMode.PassThrough, view.Mode));
        Assert.NotEmpty(afterRequest.SkipWhile(view => view.RoutePreparing));
        Assert.All(afterRequest.SkipWhile(view => view.RoutePreparing), view =>
        {
            Assert.Equal(OutgoingMode.Translating, view.Mode);
            Assert.True(view.TranslatingCarriesOwnVoice);
        });

        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        rig.Settle();
        Assert.False(rig.View.TranslatingCarriesOwnVoice);
        var silentVolumeStart = cable.HandedToEveryStream.Length;
        Hold(rig, microphone);
        CompleteUtterance(rig, NextClip);
        AssertOnlyClip(cable.HandedToEveryStream[silentVolumeStart..], NextClip);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        AssertStepCounts(rig, 2, 2, 2);
    }

    [Fact]
    public void An_engine_failure_is_reported_and_only_the_next_utterance_is_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent();
        var cable = rig.Cable!;
        rig.Gemini.SetReady(true);
        rig.ChooseEngine(EngineName.Gemini);
        Toggle(rig, OutgoingMode.Translating);
        Hold(rig, microphone);
        rig.EndRecognize("first utterance");
        const string causeText = "The provider could not be reached.";
        rig.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, causeText);
        rig.Advance(Second);
        var failed = rig.Entry(1);
        Assert.Equal(UtteranceOutcome.Failed, failed.Outcome);
        Assert.Equal(new StepFailure(FailureCause.ProviderUnreachable, causeText), failed.Failure);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        AssertStepCounts(rig, 1, 1, 0);

        Hold(rig, microphone);
        CompleteUtterance(rig, NextClip);
        AssertOnlyClip(cable.HandedToEveryStream, NextClip);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(failed, rig.Entry(1));
        AssertStepCounts(rig, 2, 2, 1);
        Assert.Empty(rig.Local.Steps);
    }

    [Fact]
    public void Voicing_waits_for_the_text_revision_and_the_transcript_reports_the_playback_start()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        var cable = rig.Cable!;
        Toggle(rig, OutgoingMode.Translating);
        var releasedAt = Hold(rig, microphone);
        const string recognized = "two enemies";
        const string translation = "Two enemies on the right. Watch out!";
        rig.EndRecognize(recognized);
        var earlier = rig.Entry(1);
        Assert.Null(earlier.TranslatedText);
        rig.EndTranslate(translation);
        var synthesized = rig.EndSynthesize(Clip(FirstClip));
        Assert.Equal(translation, synthesized.Text);
        var withText = rig.Entry(1);
        Assert.True(withText.Revision > earlier.Revision);
        Assert.Equal(Direction.Outgoing, withText.Direction);
        Assert.Equal(recognized, withText.RecognizedText);
        Assert.Equal(synthesized.Text, withText.TranslatedText);

        rig.Advance(0.3 * Second);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        rig.Acknowledge(earlier.Number, earlier.Revision);
        rig.Advance(0.3 * Second);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        Assert.Null(rig.Entry(1).Delay);
        Assert.Null(rig.Entry(1).Outcome);

        rig.Acknowledge(withText.Number, withText.Revision);
        rig.Advance(StandInAudioEdge.Period);
        var firstSample = Array.IndexOf(cable.Handed, FirstClip);
        Assert.True(firstSample >= 0, "Audio did not hand the acknowledged clip to the edge.");
        var firstFrame = firstSample / cable.Format.Channels;
        var startedAt = cable.InstantOfFrame(firstFrame);
        Assert.True(rig.Clock.Now < startedAt);
        Assert.Null(rig.Entry(1).Delay);
        rig.Advance(startedAt - rig.Clock.Now);
        Assert.True(cable.PlayedFrames > firstFrame);
        var started = rig.Entry(1);
        Assert.True(started.Revision > withText.Revision);
        Assert.Equal(startedAt - releasedAt, started.Delay);
        Assert.Null(started.Outcome);

        rig.Advance(Second);
        AssertOnlyClip(cable.HandedToEveryStream, FirstClip);
        var voiced = rig.Entry(1);
        Assert.True(voiced.Revision > started.Revision);
        Assert.Equal(UtteranceOutcome.Voiced, voiced.Outcome);
        Assert.Equal((recognized, synthesized.Text, started.Delay), (voiced.RecognizedText, voiced.TranslatedText, voiced.Delay));
    }

    [Fact]
    public void Missing_prerequisites_refuse_translation_and_losing_each_one_keeps_it_off_after_return()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        var cable = rig.Cable!;
        CheckLossAndReturn(rig, OutgoingLacks.Microphone, microphone.Remove, microphone.Return);
        CheckLossAndReturn(rig, OutgoingLacks.VirtualMicrophone, cable.Remove, cable.Return);
        CheckLossAndReturn(rig, OutgoingLacks.Profile,
            () => Assert.True(rig.Settings.DeleteProfile(rig.Settings.Current.SelectedProfileId!).IsSaved),
            () => rig.SelectNewProfile());
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        Assert.Empty(rig.Entries);
        AssertStepCounts(rig, 0, 0, 0);
    }

    [Fact]
    public void Recreating_the_parts_loads_saved_choices_and_starts_off()
    {
        using var folder = new ScratchFolder();
        const string microphoneId = "usb-mic";
        const string microphoneName = "USB Microphone";
        const string voice = "en-voice-2";
        var hotkey = Hotkey.FromScanCode(0x44, false, HotkeyModifiers.Ctrl);
        Profile profile;
        using (var first = new DirectionsRig(folder.Path))
        {
            first.AddMicrophone(microphoneId, microphoneName);
            first.ChooseMicrophone(microphoneId, microphoneName);
            var profileId = first.SelectNewProfile(Language.MandarinChinese, Language.English);
            profile = first.Settings.Current.FindProfile(profileId)!;
            Assert.True(first.Settings.AssignHotkey(HotkeyAction.PassThrough, hotkey).IsSaved);
            first.Gemini.SetReady(true);
            first.ChooseEngine(EngineName.Gemini);
            Assert.True(first.Settings.ChooseVoice(EngineName.Gemini, Language.English, voice).IsSaved);
            Assert.True(first.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
            Assert.True(first.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
            first.Settle();
            Toggle(first, OutgoingMode.Translating);
        }

        using var again = new DirectionsRig(folder.Path) { AcknowledgeEachEntry = true };
        var microphone = again.AddMicrophone(microphoneId, microphoneName);
        again.Gemini.SetReady(true);
        again.Settle();
        var saved = again.Settings.Current;
        Assert.Equal(profile, Assert.Single(saved.Profiles));
        Assert.Equal(profile, saved.SelectedProfile);
        Assert.Equal(new DeviceChoice(microphoneId, microphoneName), saved.Microphone);
        Assert.Equal(hotkey, saved.HotkeyFor(HotkeyAction.PassThrough));
        Assert.Equal(EngineName.Gemini, saved.Engine);
        Assert.Equal(voice, saved.VoiceFor(EngineName.Gemini, Language.English));
        Assert.Equal(0.5, saved.OutgoingOriginalVolume);
        Assert.Equal(0.5, saved.OutgoingVoiceVolume);
        Assert.Equal(OutgoingLacks.None, again.View.TranslatingLacks);
        microphone.Sound = _ => 0.125f;
        again.Advance(Second);
        Assert.All(again.Views, view => Assert.Equal(OutgoingMode.Off, view.Mode));
        var cable = again.Cable!;
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        microphone.Sound = null;

        Toggle(again, OutgoingMode.Translating);
        Assert.True(again.View.TranslatingCarriesOwnVoice);
        Hold(again, microphone);
        var original = NonSilent(cable.HandedToEveryStream);
        Assert.NotEmpty(original);
        Assert.All(original, sample => Assert.Equal(0.0625f, sample));
        var clipStart = cable.HandedToEveryStream.Length;
        Assert.Equal(profile.UserLanguage, again.EndRecognize("recognized").Language);
        Assert.Equal(profile.Context, again.EndTranslate("translated").Context);
        Assert.Equal(new SynthesizeGiven("translated", profile.CallLanguage, voice), again.EndSynthesize(Clip(FirstClip)));
        again.Advance(Second);
        AssertOnlyClip(cable.HandedToEveryStream[clipStart..], FirstClip * 0.5f);
        Assert.Equal(UtteranceOutcome.Voiced, again.Entry(1).Outcome);
        Assert.Empty(again.Local.Steps);
    }

    private static void CheckLossAndReturn(DirectionsRig rig, OutgoingLacks lack, Action remove, Action restore)
    {
        remove();
        rig.Settle();
        var viewsBeforeRefusal = rig.Views.Count;
        Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: true, lack), rig.View.Setback);
        restore();
        rig.Settle();
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.All(rig.Views.Skip(viewsBeforeRefusal), view => Assert.Equal(OutgoingMode.Off, view.Mode));

        Toggle(rig, OutgoingMode.Translating);
        remove();
        rig.Settle();
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: false, lack), rig.View.Setback);
        var viewsBeforeReturn = rig.Views.Count;
        restore();
        rig.Settle();
        rig.Advance(0.1 * Second);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.All(rig.Views.Skip(viewsBeforeReturn), view => Assert.Equal(OutgoingMode.Off, view.Mode));
        Assert.Equal(OutgoingLacks.None, rig.View.TranslatingLacks);
    }

    private static void Toggle(DirectionsRig rig, OutgoingMode expected)
    {
        rig.Press(HotkeyAction.PassThrough);
        rig.Release(HotkeyAction.PassThrough);
        Assert.Equal(expected, rig.View.Mode);
    }

    private static Instant Hold(DirectionsRig rig, StandInEndpoint microphone)
    {
        var duration = 0.3 * Second;
        rig.Press(HotkeyAction.PushToTalk);
        microphone.Feed(Signals.Constant(0.125f, duration, microphone.Format.SampleRate, microphone.Format.Channels));
        rig.Advance(duration);
        var releasedAt = rig.Clock.Now;
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.1 * Second);
        return releasedAt;
    }

    private static SynthesizeGiven CompleteUtterance(DirectionsRig rig, float level)
    {
        rig.EndRecognize("recognized");
        rig.EndTranslate("translated");
        var given = rig.EndSynthesize(Clip(level));
        rig.Advance(Second);
        return given;
    }

    private static SynthesizedClip Clip(float level) => new(Signals.Constant(level, ClipLength, CableRate), CableRate);

    private static float[] NonSilent(float[] samples) => samples.Where(sample => sample != 0).ToArray();

    private static float[] TrimSilence(float[] samples)
    {
        var first = Array.FindIndex(samples, sample => sample != 0);
        var last = Array.FindLastIndex(samples, sample => sample != 0);
        return first < 0 ? [] : samples[first..(last + 1)];
    }

    private static void AssertOnlyClip(float[] samples, float level) =>
        Assert.Equal(Signals.Constant(level, ClipLength, CableRate, 2), TrimSilence(samples));

    private static void AssertHalfVolumePrefix(float[] full, float[] rendered)
    {
        var carried = NonSilent(rendered);
        // Audio drops any microphone samples still queued when the gain becomes zero.
        var allowedTail = (int)(0.04 * CableRate) * 2;
        Assert.InRange(carried.Length, full.Length - allowedTail, full.Length);
        Assert.Equal(full.Take(carried.Length).Select(sample => sample * 0.5f), carried);
    }

    private static void AssertStepCounts(DirectionsRig rig, int recognition, int translation, int synthesis) =>
        Assert.Equal((recognition, translation, synthesis),
            (rig.Given<RecognizeGiven>().Count, rig.Given<TranslateGiven>().Count, rig.Given<SynthesizeGiven>().Count));
}

using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// What each outgoing mode needs (G21): a switch into a mode that lacks something is refused and changes nothing; when
/// something goes missing during use the mode goes to off and stays there (G6); the view says what is missing.
/// </summary>
public sealed class DirectionsLackTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    public enum TranslatingWithout
    {
        Profile,
        ReadyEngine,
        RegisteredEngine,
        ProfileLanguage,
    }

    [Theory]
    [InlineData(TranslatingWithout.Profile, OutgoingLacks.Profile)]
    [InlineData(TranslatingWithout.ReadyEngine, OutgoingLacks.EngineNotReady)]
    [InlineData(TranslatingWithout.RegisteredEngine, OutgoingLacks.EngineNotReady)]
    [InlineData(TranslatingWithout.ProfileLanguage, OutgoingLacks.EngineLanguage)]
    public void Without_what_only_translating_needs_pass_through_is_allowed_and_translating_refused(TranslatingWithout without, OutgoingLacks lack)
    {
        using var rig = new DirectionsRig(engines: without == TranslatingWithout.RegisteredEngine ? [EngineName.Gemini] : null);
        rig.AddMicrophone();
        rig.ChooseMicrophone();
        if (without != TranslatingWithout.Profile)
        {
            rig.SelectNewProfile();
        }

        rig.Local.SetReady(without != TranslatingWithout.ReadyEngine);
        rig.Gemini.SetReady(true);
        if (without == TranslatingWithout.ProfileLanguage)
        {
            rig.Local.SetLanguages(Language.English, Language.MandarinChinese);
        }

        rig.Settle();

        Assert.Equal(lack, rig.View.TranslatingLacks);
        Assert.Equal(OutgoingLacks.None, rig.View.PassThroughLacks);
        var refused = rig.Switch(OutgoingMode.Translating);
        Assert.False(refused.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(refused.Reason));
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: true, lack), rig.View.Setback);

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        Assert.Null(rig.View.Setback);

        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: true, lack), rig.View.Setback);
    }

    [Fact]
    public void A_switch_refused_in_pass_through_leaves_the_microphone_flowing_without_a_gap()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.AddMicrophone();
        rig.ChooseMicrophone();
        rig.Switch(OutgoingMode.PassThrough);
        rig.Advance(0.1 * Second);
        var signal = Signals.Stereo(Signals.Ramp(48_000));
        microphone.Feed(signal);
        rig.Advance(0.4 * Second);

        rig.Press(HotkeyAction.PassThrough);
        Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Second);

        Assert.DoesNotContain(rig.Views, view => view.Mode == OutgoingMode.Translating);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        var handed = rig.Cable!.HandedToEveryStream;
        var first = Array.IndexOf(handed, signal[0]);
        Assert.True(first >= 0, "Nothing of the microphone arrived in pass-through.");
        Assert.Equal(signal, handed[first..(first + signal.Length)]);
    }

    [Fact]
    public void A_switch_refused_in_off_lets_nothing_through_and_no_view_shows_the_mode()
    {
        using var rig = new DirectionsRig(withCable: true);
        var microphone = rig.AddMicrophone();
        rig.Settle();

        Assert.False(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.Equal(OutgoingLacks.Microphone, rig.View.Setback!.Lacked);
        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingLacks.Microphone | OutgoingLacks.Profile | OutgoingLacks.EngineNotReady, rig.View.Setback!.Lacked);
        rig.Advance(0.5 * Second);

        Assert.All(rig.Views, view => Assert.Equal(OutgoingMode.Off, view.Mode));
        Assert.Empty(microphone.Streams);
        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Without_the_virtual_microphone_no_mode_but_off_is_allowed()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent();

        Assert.Equal(OutgoingLacks.VirtualMicrophone, rig.View.PassThroughLacks);
        Assert.Equal(OutgoingLacks.VirtualMicrophone, rig.View.TranslatingLacks);
        Assert.False(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    public enum GoneMissing
    {
        Microphone,
        VirtualMicrophone,
        Profile,
        EngineReadiness,
        EngineSelection,
    }

    [Theory]
    [InlineData(OutgoingMode.PassThrough, GoneMissing.Microphone, OutgoingLacks.Microphone)]
    [InlineData(OutgoingMode.PassThrough, GoneMissing.VirtualMicrophone, OutgoingLacks.VirtualMicrophone)]
    [InlineData(OutgoingMode.Translating, GoneMissing.Microphone, OutgoingLacks.Microphone)]
    [InlineData(OutgoingMode.Translating, GoneMissing.Profile, OutgoingLacks.Profile)]
    [InlineData(OutgoingMode.Translating, GoneMissing.EngineReadiness, OutgoingLacks.EngineNotReady)]
    [InlineData(OutgoingMode.Translating, GoneMissing.EngineSelection, OutgoingLacks.EngineNotReady)]
    public void Something_going_missing_sends_the_mode_to_off_and_its_return_does_not_resume_it(OutgoingMode mode, GoneMissing gone, OutgoingLacks lack)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        var profile = rig.Settings.Current.SelectedProfileId!;
        Assert.True(rig.Switch(mode).Accepted);

        Action restore = gone switch
        {
            GoneMissing.Microphone => Gone(microphone.Remove, microphone.Return),
            GoneMissing.VirtualMicrophone => Gone(rig.Cable!.Remove, rig.Cable!.Return),
            GoneMissing.Profile => Gone(
                () => rig.Settings.DeleteProfile(profile),
                () => rig.Settings.SelectProfile(rig.SelectNewProfile())),
            GoneMissing.EngineReadiness => Gone(() => rig.Local.SetReady(false), () => rig.Local.SetReady(true)),
            _ => Gone(() => rig.Settings.ChooseEngine(EngineName.Gemini), () => rig.Gemini.SetReady(true)),
        };
        rig.Settle();

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(mode, Refused: false, lack), rig.View.Setback);

        restore();
        rig.Settle();
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(mode, Refused: false, lack), rig.View.Setback);
        rig.Advance(0.2 * Second);
        rig.ShowMicrophoneChooser();
        microphone.Feed(Signals.Stereo(Signals.Ramp(24_000)));
        rig.Advance(Second);
        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void The_microphone_going_missing_closes_it_before_the_next_event_is_handled()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.PassThrough);

        microphone.Remove();
        var answer = rig.Ask(Intent.SwitchOutgoing(OutgoingMode.Translating));

        Assert.False(answer.Accepted);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: true, OutgoingLacks.Microphone), rig.View.Setback);
        Assert.Contains(new OutgoingSetback(OutgoingMode.PassThrough, Refused: false, OutgoingLacks.Microphone), rig.Views.Select(view => view.Setback));
    }

    [Fact]
    public void A_chosen_microphone_counts_as_missing_until_audio_reports_it_present()
    {
        using var rig = new DirectionsRig();
        rig.ChooseMicrophone();

        Assert.Equal(OutgoingLacks.Microphone, rig.View.PassThroughLacks);
        Assert.False(rig.Switch(OutgoingMode.PassThrough).Accepted);

        rig.AddMicrophone();
        Assert.Equal(OutgoingLacks.None, rig.View.PassThroughLacks);
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
    }

    [Fact]
    public void After_another_microphone_is_chosen_in_pass_through_the_mode_follows_that_microphones_presence()
    {
        using var rig = new DirectionsRig();
        rig.AddMicrophone();
        var second = rig.AddMicrophone("mic-2", "USB Microphone");
        rig.ChooseMicrophone();
        rig.Switch(OutgoingMode.PassThrough);

        rig.ChooseMicrophone("mic-2", "USB Microphone");
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        rig.Advance(0.1 * Second);
        var signal = Signals.Stereo(Signals.Ramp(24_000));
        second.Feed(signal);
        rig.Advance(0.8 * Second);
        var handed = rig.Cable!.HandedToEveryStream;
        var first = Array.IndexOf(handed, signal[0]);
        Assert.True(first >= 0, "The newly chosen microphone's sound never arrived.");
        Assert.Equal(signal, handed[first..(first + signal.Length)]);

        rig.ChooseMicrophone("mic-3", "Webcam Microphone");
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.PassThrough, Refused: false, OutgoingLacks.Microphone), rig.View.Setback);
    }

    [Fact]
    public void A_document_without_a_microphone_counts_it_missing()
    {
        using var folder = new ScratchFolder();
        using var rig = new DirectionsRig(folder.Path);
        rig.AddMicrophone();

        Assert.Null(rig.Settings.Current.Microphone);
        Assert.Equal(OutgoingLacks.Microphone, rig.View.PassThroughLacks);
    }

    private static Action Gone(Action remove, Action restore)
    {
        remove();
        return restore;
    }
}

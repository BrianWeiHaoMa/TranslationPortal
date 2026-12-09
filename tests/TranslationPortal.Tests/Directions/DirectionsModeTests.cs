using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The outgoing modes and what each lets reach the virtual microphone (G6 and its entry), the pass-through and off
/// hotkeys (G11), and each run starting in off.
/// </summary>
public sealed class DirectionsModeTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void A_run_starts_in_off_and_nothing_the_microphone_picks_up_reaches_the_virtual_microphone()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        // Audio's chooser keeps the microphone running in off; without it no stream runs at all.
        rig.ShowMicrophoneChooser();
        microphone.Feed(Signals.Stereo(Signals.Ramp(48_000)));
        rig.Advance(1.2 * Second);

        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Pass_through_carries_the_microphone_unchanged_on_its_blocks_alone_and_translating_carries_none_of_it()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(1.0).IsSaved);
        rig.Settle();

        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        microphone.Feed(Signals.Stereo(Signals.Ramp(24_000)));
        rig.Advance(0.8 * Second);
        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));

        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);

        // Audio's own start of flow after a switch is not what this pins: the signal begins once pass-through is flowing.
        rig.Advance(0.1 * Second);
        var signal = Signals.Stereo(Signals.Ramp(96_000));
        microphone.Feed(signal);
        rig.Advance(2.3 * Second);

        var handed = rig.Cable.HandedToEveryStream;
        var first = Array.IndexOf(handed, signal[0]);
        Assert.True(first >= 0, "Nothing of the microphone arrived in pass-through.");
        Assert.Equal(signal, handed[first..(first + signal.Length)]);
    }

    [Fact]
    public void The_pass_through_hotkey_takes_off_and_pass_through_to_translating_and_translating_to_pass_through()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();

        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Release(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);

        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        rig.Release(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);

        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);

        rig.Press(HotkeyAction.Off);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        rig.Press(HotkeyAction.PassThrough);
        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        rig.Press(HotkeyAction.Off);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        rig.Release(HotkeyAction.Off);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    [Fact]
    public void The_page_switches_to_any_mode_by_intent()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    [Theory]
    [InlineData(HotkeyAction.Off)]
    [InlineData(HotkeyAction.PassThrough)]
    public void Nothing_captured_from_the_instant_of_a_switch_out_of_pass_through_arrives(HotkeyAction leaving)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.PassThrough);
        var fedFrom = microphone.Feed(Signals.Stereo(Signals.Ramp(96_000)));
        rig.Advance(0.5 * Second);

        var switchedAt = rig.Clock.Now;
        rig.Press(leaving);
        Assert.NotEqual(OutgoingMode.PassThrough, rig.View.Mode);
        rig.Advance(2 * Second);

        var arrived = Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0).Where(sample => sample != 0).ToList();
        Assert.NotEmpty(arrived);
        var latestCaptured = arrived.Select(sample => CapturedAt(fedFrom, sample)).Max();
        Assert.True(latestCaptured < switchedAt, $"A sample captured {(latestCaptured - switchedAt).TotalMilliseconds} ms after the switch arrived.");
    }

    [Fact]
    public void A_run_made_again_over_the_same_settings_starts_in_off_with_the_saved_choices_in_effect()
    {
        using var folder = new ScratchFolder();
        using (var first = new DirectionsRig(folder.Path))
        {
            first.MakeEverythingPresent();
            first.Switch(OutgoingMode.Translating);
            Assert.Equal(OutgoingMode.Translating, first.View.Mode);
        }

        using var again = new DirectionsRig(folder.Path);
        var microphone = again.AddMicrophone();
        again.Local.SetReady(true);
        again.Settle();

        Assert.Equal(OutgoingMode.Off, again.View.Mode);
        Assert.Equal(OutgoingLacks.None, again.View.TranslatingLacks);
        again.ShowMicrophoneChooser();
        microphone.Feed(Signals.Stereo(Signals.Ramp(24_000)));
        again.Advance(Second);
        Assert.All(again.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }


    /// <summary>The capture instant of a ramp sample fed from <paramref name="fedFrom"/> (frame n is (n + 1) / 2^20).</summary>
    private static Instant CapturedAt(Instant fedFrom, float sample) =>
        fedFrom.PlusFrames((long)Math.Round(sample * 1_048_576d) - 1, 48_000);
}

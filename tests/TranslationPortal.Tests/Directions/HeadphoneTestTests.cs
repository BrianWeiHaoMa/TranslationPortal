using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class HeadphoneTestTests
{
    [Fact]
    public void One_test_hold_uses_its_starting_choices_and_includes_a_long_pause()
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        var profile = rig.SelectNewProfile();
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        rig.Settle();
        Assert.True(Start(rig).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        mic.Sound = _ => 0.25f;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        mic.Sound = _ => 0;
        rig.Advance(TimeSpan.FromSeconds(10));
        Assert.True(rig.Settings.EditProfile(profile, "Changed", Language.MandarinChinese, Language.Japanese, "Different context").IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-1").IsSaved);
        rig.Gemini.SetReady(true);
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();
        mic.Sound = _ => -0.25f;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Empty(rig.Local.Steps);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));

        var recognition = rig.EndRecognize("こんにちは");
        Assert.Equal(Language.Japanese, recognition.Language);
        Assert.Equal(163_200, recognition.Samples.Length);
        Assert.Equal(0.25f, recognition.Samples[0]);
        Assert.Equal(0, recognition.Samples[1_600]);
        Assert.Equal(-0.25f, recognition.Samples[^1]);
        var translation = rig.EndTranslate("Hello");
        Assert.Equal(Language.Japanese, translation.From);
        Assert.Equal(Language.English, translation.To);
        Assert.Equal("We are playing Apex Legends.", translation.Context);
        var synthesis = rig.EndSynthesize();
        Assert.Equal(Language.English, synthesis.Language);
        Assert.Equal("en-voice-2", synthesis.Voice);
        Assert.Equal("Hello", synthesis.Text);
        Assert.Empty(rig.Gemini.Steps);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    [Fact]
    public void Cancelling_an_armed_test_discards_no_entry_and_a_later_test_can_start()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(Start(rig).Accepted);
        Assert.False(Start(rig).Accepted);
        rig.Cancel();
        rig.Hold();
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
        Assert.True(Start(rig).Accepted);
        rig.Hold();
        Assert.Single(rig.Local.Steps);
    }

    [Theory]
    [InlineData("microphone")]
    [InlineData("headphones")]
    [InlineData("profile")]
    [InlineData("engine")]
    [InlineData("languages")]
    public void Every_needed_item_is_named_when_start_is_refused(string missing)
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent();
        if (missing != "headphones")
        {
            ChooseHeadphones(rig);
        }

        switch (missing)
        {
            case "microphone": mic.Remove(); break;
            case "profile": Assert.True(rig.Settings.DeleteProfile(rig.Settings.Current.SelectedProfileId!).IsSaved); break;
            case "engine": rig.Local.SetReady(false); break;
            case "languages": rig.Local.SetLanguages(Language.English); break;
        }

        rig.Settle();
        var answer = Start(rig);
        Assert.False(answer.Accepted);
        Assert.Contains(missing, answer.Reason, StringComparison.OrdinalIgnoreCase);
        rig.Hold();
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
    }

    [Fact]
    public void An_engine_failure_sounds_with_mode_cues_muted_and_leaves_the_next_test_available()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();

        Assert.True(Start(rig).Accepted);
        rig.Hold();
        Assert.All(headphones.HandedToEveryStream, sample => Assert.Equal(0, sample));
        rig.FailStep<RecognizeGiven>(FailureCause.ProviderUnreachable, "Could not reach the provider.");
        rig.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(rig.ClipFrames());
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.ProviderUnreachable, rig.Entry(1).Failure?.Cause);
        Assert.Single(rig.Local.Steps);
        Assert.True(Start(rig).Accepted);
    }

    private static IntentAnswer Start(DirectionsRig rig) => rig.Ask(new Intent("start-headphone-test", new Dictionary<string, string>()));

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}

using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Synthesis is given the voice style of the profile stamped on its utterance when it began (G16, Composition Engines),
/// for translated and same-language outgoing utterances (G17), headphone tests (G29) and incoming ones, and none for
/// a voice sample.
/// </summary>
public sealed class ProfileVoiceStyleDirectionsTests
{
    [Fact]
    public void An_outgoing_utterance_is_voiced_in_the_style_stamped_at_its_start_and_a_change_applies_from_the_next()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        var profile = Restyle(rig, rig.Settings.Current.SelectedProfile!, "calm");
        var other = CreateStyled(rig, "Other", Language.Japanese, Language.English, "whispering");
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        // A saved edit while the utterance is being captured leaves that utterance's style as it began.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        Restyle(rig, profile, "shouting");
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        rig.EndRecognize("first");
        rig.EndTranslate("first translated");
        Assert.Equal("calm", rig.EndSynthesize().Style);
        rig.Advance(TimeSpan.FromMilliseconds(400));

        // The next takes the edit; a selection while it is captured waits for the one after.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(rig.Settings.SelectProfile(other).IsSaved);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        rig.EndRecognize("second");
        rig.EndTranslate("second translated");
        Assert.Equal("shouting", rig.EndSynthesize().Style);
        rig.Advance(TimeSpan.FromMilliseconds(400));

        rig.Hold();
        rig.EndRecognize("third");
        rig.EndTranslate("third translated");
        Assert.Equal(new SynthesizeGiven("third translated", Language.English, "en-voice-1", "whispering"), rig.EndSynthesize());
    }

    [Fact]
    public void A_same_language_utterance_is_revoiced_in_its_profiles_style()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        Assert.True(rig.Settings.SelectProfile(CreateStyled(rig, "Japanese only", Language.Japanese, Language.Japanese, "bright")).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        rig.EndRecognize("右に敵");

        Assert.Equal(new SynthesizeGiven("右に敵", Language.Japanese, "ja-voice-1", "bright"), rig.EndSynthesize());
        Assert.Empty(rig.Given<TranslateGiven>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_headphone_test_is_voiced_in_its_profiles_style(bool sameLanguage)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        var profile = rig.Settings.Current.SelectedProfile!;
        if (sameLanguage)
        {
            Assert.True(rig.Settings.SelectProfile(CreateStyled(rig, "English only", Language.English, Language.English, "slow")).IsSaved);
        }
        else
        {
            Restyle(rig, profile, "slow");
        }

        rig.Settle();
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);

        rig.Hold();
        rig.EndRecognize("testing");
        if (!sameLanguage)
        {
            rig.EndTranslate("testing translated");
        }

        var synthesis = rig.EndSynthesize();
        Assert.Equal("slow", synthesis.Style);
        rig.Advance(TimeSpan.FromMilliseconds(400));
        Assert.True(rig.Entry(1).IsTest);
    }

    [Fact]
    public void An_incoming_utterance_is_voiced_in_the_style_of_the_profile_governing_incoming()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Restyle(rig, rig.Settings.Current.SelectedProfile!, "shared style");
        Assert.True(rig.SwitchIncoming(true).Accepted);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("shared line");
        rig.EndTranslate("共有");
        Assert.Equal("shared style", rig.EndSynthesize().Style);
        rig.Advance(TimeSpan.FromMilliseconds(400));

        // A separate incoming profile selected while an utterance is heard governs only the next one.
        var incoming = CreateStyled(rig, "Incoming", Language.MandarinChinese, Language.English, "formal");
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True(rig.Settings.SelectIncomingProfile(incoming).IsSaved);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(1200));
        rig.EndRecognize("still shared");
        rig.EndTranslate("还是共有");
        Assert.Equal("shared style", rig.EndSynthesize().Style);
        rig.Advance(TimeSpan.FromMilliseconds(400));

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("separate line");
        rig.EndTranslate("单独");

        Assert.Equal(new SynthesizeGiven("单独", Language.MandarinChinese, "zh-voice-1", "formal"), rig.EndSynthesize());
    }

    [Fact]
    public void A_voice_sample_is_given_no_style_whichever_profile_is_selected()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        Restyle(rig, rig.Settings.Current.SelectedProfile!, "calm");

        var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-2",
        }));
        Assert.True(answer.Accepted, answer.Reason);

        var sample = rig.EndSynthesize();
        Assert.Equal("en-voice-2", sample.Voice);
        Assert.Equal("", sample.Style);
    }

    private static Profile Restyle(DirectionsRig rig, Profile profile, string style)
    {
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, profile.UserLanguage, profile.CallLanguage, profile.Context, style).IsSaved);
        rig.Settle();
        return rig.Settings.Current.FindProfile(profile.Id)!;
    }

    private static string CreateStyled(DirectionsRig rig, string name, Language user, Language call, string style)
    {
        var created = rig.Settings.CreateProfile(name, user, call, "", voiceStyle: style);
        Assert.True(created.IsSaved);
        return created.ProfileId!;
    }
}

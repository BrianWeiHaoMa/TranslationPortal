using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.VolumeMatchRig;

namespace TranslationPortal.Tests.Directions;

public sealed class VolumeMatchTests
{
    [Theory]
    [InlineData(0, 0.5, false)]
    [InlineData(0, 0.5, true)]
    [InlineData(0.5, 0.25, false)]
    [InlineData(0.5, 0.25, true)]
    public void One_acknowledged_sentence_matches_active_levels_and_previews_without_another_request(
        double original, double expected, bool quiet)
    {
        using var run = new VolumeMatchRig(original, cable: !quiet);
        var rig = run.Rig;
        Assert.True(run.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Faster).IsSaved);
        var profile = run.Settings.Current.SelectedProfile!;
        Assert.True(run.Settings.EditProfile(profile.Id, profile.Name, profile.UserLanguage, profile.CallLanguage, profile.Context, "Bright").IsSaved);
        rig.Settle();
        var files = Directory.GetFiles(rig.Folder);
        var saved = File.ReadAllBytes(Path.Combine(rig.Folder, SettingsStore.FileName));
        run.Start();
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.CanSayText);
        var mic = Phrase(0.125f);
        var voice = Phrase(0.25f, 24_000);
        run.Speak(quiet ? [.. new float[4007], .. mic, .. new float[8011]] : mic);
        run.Speak();
        Assert.Single(rig.Entries.DistinctBy(entry => entry.Number));
        run.Voice(quiet ? [.. new float[2107], .. voice, .. new float[701]] : voice);
        var step = Assert.Single(rig.Given<SynthesizeGiven>());
        Assert.Equal(("Bright", VoiceSpeed.Faster), (step.Style, step.Speed));
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(Signals.NonSilent(run.Phones.Handed));
        Assert.Null(run.Match.Offer);
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromMilliseconds(150));
        Assert.NotEmpty(Signals.NonSilent(run.Phones.Handed));
        Assert.Null(run.Match.Offer);
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.True(rig.Entry(1).IsTest);
        Assert.Null(run.Match.ActiveToken);
        var offer = Assert.IsType<VolumeMatchOffer>(run.Match.Offer);
        Assert.Equal((0.4, original), (offer.Before, offer.Original));
        Assert.Equal(expected, offer.Suggested, 4);
        rig.Advance(TimeSpan.FromSeconds(11));
        Assert.False(Assert.Single(run.Mic.Streams).IsRunning);
        var before = run.Phones.Handed.Length;
        Assert.True(run.Act("preview", offer.Token).Accepted);
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.25 * expected, run.Phones.Handed[before..].Max(), 4);
        Assert.Single(rig.Given<SynthesizeGiven>());
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(0, rig.View.RecentConversation.Count);
        Assert.Equal(files, Directory.GetFiles(rig.Folder));
        Assert.Equal(saved, File.ReadAllBytes(Path.Combine(rig.Folder, SettingsStore.FileName)));
        if (!quiet)
        {
            Assert.Empty(rig.ClipFrames());
        }
    }

    [Theory]
    [InlineData(0.002f)]
    [InlineData(0f)]
    public void Quiet_margins_longer_than_the_phrase_do_not_set_the_reference(float quiet)
    {
        using var run = new VolumeMatchRig();
        run.Start();
        var margin = Enumerable.Repeat(quiet, 32_000);
        run.Speak([.. margin, .. Phrase(0.125f), .. margin]);
        run.Voice();
        run.Rig.Acknowledge(1);
        run.Rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.5, Assert.IsType<VolumeMatchOffer>(run.Match.Offer).Suggested, 4);
    }

    [Theory]
    [InlineData("hiss")]
    [InlineData("rumble")]
    [InlineData("hum")]
    [InlineData("distant motor")]
    public void Room_noise_around_the_phrase_does_not_set_the_reference(string noise)
    {
        using var run = new VolumeMatchRig();
        run.Start();
        var held = noise switch
        {
            "hum" => Enumerable.Range(0, 32_000).Select(Hum).ToArray(),
            "distant motor" => Enumerable.Range(0, 32_000).Select(i => Motor(i) / 4).ToArray(),
            _ => RoomNoise(32_000, noise == "hiss" ? 0 : 0.98),
        };
        var phrase = Phrase(0.125f);
        for (var i = 0; i < phrase.Length; i++)
        {
            held[13_607 + i] += phrase[i];
        }

        run.Speak(held);
        run.Voice();
        run.Rig.Acknowledge(1);
        run.Rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.5, Assert.IsType<VolumeMatchOffer>(run.Match.Offer).Suggested, 0.02);
    }

    [Theory]
    [InlineData("silence")]
    [InlineData("continuous noise")]
    [InlineData("pulsed noise")]
    [InlineData("filtered noise")]
    [InlineData("low rumble")]
    [InlineData("wavering hum")]
    [InlineData("fan drone")]
    [InlineData("motor behind speech")]
    [InlineData("resampled overlap")]
    [InlineData("pcm rail")]
    [InlineData("steady tone")]
    [InlineData("click")]
    [InlineData("short")]
    [InlineData("one syllable")]
    [InlineData("clipped")]
    [InlineData("nonfinite")]
    [InlineData("voice above full")]
    [InlineData("voice nonfinite")]
    [InlineData("above full")]
    [InlineData("below minimum")]
    [InlineData("overlap")]
    public void Unsuitable_or_unsafe_levels_ask_for_another_sample(string problem)
    {
        using var run = new VolumeMatchRig(problem switch { "overlap" => 0.9, "resampled overlap" => 1, _ => 0 });
        var rig = run.Rig;
        var original = run.Settings.Current;
        run.Start();
        var mic = Phrase(0.125f);
        var voice = Phrase(0.25f, 24_000);
        switch (problem)
        {
            case "silence": Array.Clear(mic); break;
            case "filtered noise":
                var random = new Random(27);
                float filtered = 0;
                for (var i = 0; i < mic.Length; ++i)
                {
                    filtered = 0.95f * filtered + random.NextSingle() * 0.04f - 0.02f;
                    mic[i] = filtered * (i is >= 1600 and < 3200 ? 0.35f : 1);
                }

                break;
            case "low rumble": mic = RoomNoise(32_000, 0.98); break;
            case "wavering hum":
                mic = Enumerable.Range(0, 32_000).Select(i => Hum(i) * (i / 3200 % 2 == 0 ? 1 : 0.4f)).ToArray();
                break;
            case "fan drone": mic = RoomNoise(48_000, 1.97 * Math.Cos(Math.Tau * 200 / 16_000), -0.985 * 0.985); break;
            case "motor behind speech":
                mic = Enumerable.Range(0, 32_000).Select(i => Motor(i) + (i is >= 13_600 and < 18_400 ? mic[i - 13_600] : 0)).ToArray();
                break;
            case "resampled overlap":
                mic = Phrase(0.49f);
                voice = Phrase(0.5f, 24_000);
                Assert.True(Resampler.ConvertWhole(mic, 16_000, 48_000).Max()
                    + 0.98 * Resampler.ConvertWhole(voice, 24_000, 48_000).Max() > 1);
                break;
            case "pulsed noise":
                var signs = new Random(27);
                mic = mic.Select(value => signs.Next(2) == 0 ? value : -value).ToArray();
                break;
            case "pcm rail": Array.Fill(mic, 32767f / 32768, 100, 10); break;
            case "continuous noise":
                var noise = new Random(19);
                mic = mic.Select(_ => noise.NextSingle() * 0.4f - 0.2f).ToArray();
                break;
            case "steady tone": mic = mic.Select(value => Math.Sign(value) * 0.125f).ToArray(); break;
            case "click": Array.Clear(mic); mic[500] = 0.8f; break;
            case "short": mic = mic[..800]; break;
            case "one syllable": mic = mic[..2400]; break;
            case "clipped": mic[700] = -1; break;
            case "nonfinite": mic[700] = float.NaN; break;
            case "voice above full": mic = Phrase(0.24f); voice[100] = 1.2f; break;
            case "voice nonfinite": voice[700] = float.PositiveInfinity; break;
            case "above full": mic = Phrase(0.5f); break;
            case "below minimum": mic = Phrase(0.002f); break;
            case "overlap": mic[900] = 0.95f; voice[800] = -0.8f; break;
        }

        run.Speak(mic);
        run.Voice(voice);
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(run.Match.Offer);
        Assert.Null(run.Match.ActiveToken);
        Assert.False(string.IsNullOrWhiteSpace(run.Match.Reason));
        Assert.Same(original, run.Settings.Current);
        Assert.Empty(rig.ClipFrames());
    }

    // Steady noise at 0.02 RMS. Smoothing moves its energy down from hiss towards rumble, and ringing gathers it at one pitch.
    private static float[] RoomNoise(int count, double smoothing, double ringing = 0)
    {
        var random = new Random(27);
        double value = 0, before = 0;
        var noise = new double[count];
        for (var i = 0; i < count; i++)
        {
            (value, before) = (smoothing * value + ringing * before + random.NextDouble() - 0.5, value);
            noise[i] = value;
        }

        var gain = 0.02 / Math.Sqrt(noise.Average(sample => sample * sample));
        return noise.Select(sample => (float)(sample * gain)).ToArray();
    }

    // Its pitch drifts as a voice's does, so only its level sets it apart.
    private static float Motor(int sample)
    {
        var turn = MathF.Tau * (120 * sample / 16_000f + 2.5f * MathF.Sin(sample / 2800f));
        return 0.02f * (MathF.Sin(turn) + (0.75f + 0.25f * MathF.Sin(sample / 1500f)) * MathF.Sin(3 * turn));
    }

    // Rectified mains, whose pitch lies among those of voices.
    private static float Hum(int sample)
    {
        var turn = MathF.Tau * 120 * sample / 16_000;
        return 0.02f * (MathF.Sin(turn) + 0.5f * MathF.Sin(2 * turn) + 0.3f * MathF.Sin(3 * turn));
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.24f)]
    public void A_voice_whose_clip_reaches_past_full_scale_is_matched_when_the_suggested_gain_keeps_it_clean(float peak)
    {
        using var run = new VolumeMatchRig();
        run.Start();
        run.Speak();
        var voice = Phrase(0.25f, 24_000);
        voice[100] = peak;
        run.Voice(voice);
        run.Rig.Acknowledge(1);
        run.Rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.5, Assert.IsType<VolumeMatchOffer>(run.Match.Offer).Suggested, 3);
    }

    [Fact]
    public void Stereo_peaks_cannot_hide_in_a_safe_mono_average()
    {
        using var run = new VolumeMatchRig(original: 1, stereo: true);
        run.Start();
        // Each pair averages to the same mono phrase as the safe pass-through example.
        run.Speak(Phrase(0.125f).SelectMany(value => new[] { MathF.CopySign(0.99f, value), 2 * value - MathF.CopySign(0.99f, value) }).ToArray());
        run.Voice();
        run.Rig.Acknowledge(1);
        run.Rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(UtteranceOutcome.Voiced, run.Rig.Entry(1).Outcome);
        Assert.Null(run.Match.Offer);
        Assert.NotNull(run.Match.Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Open_mic_stops_at_one_cut_only_for_dedicated_matching(bool dedicated)
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        Assert.True(run.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(run.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        run.Start(dedicated);
        run.Mic.Feed(SpeechSamples.Vowels(42_000));
        rig.Advance(TimeSpan.FromMilliseconds(2400));
        Assert.Equal(dedicated ? 1 : 3, rig.Entries.DistinctBy(entry => entry.Number).Count());
        run.Voice();
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(!dedicated, rig.View.HeadphoneTest.Active);
        if (dedicated)
        {
            Assert.NotNull(run.Match.Offer);
        }

        Assert.Equal(dedicated ? 1 : 2, rig.Given<RecognizeGiven>().Count);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void A_click_before_an_open_mic_sentence_is_in_its_recording_and_not_in_its_level()
    {
        using var run = new VolumeMatchRig();
        Assert.True(run.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(run.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        run.Rig.Settle();
        run.Start();
        run.Mic.Feed([.. Enumerable.Repeat(1f, 16), .. new float[5_104], .. SpeechSamples.Vowels(20_000)]);
        run.Rig.Advance(TimeSpan.FromMilliseconds(1600));
        Assert.Equal(1f, Assert.Single(run.Rig.Given<RecognizeGiven>()).Samples[0]);
        run.Voice();
        run.Rig.Acknowledge(1);
        run.Rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.NotNull(run.Match.Offer);
    }

    [Fact]
    public void Ordinary_tests_offer_the_latest_spoken_result_and_typed_tests_never_qualify()
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        run.Start(dedicated: false);
        rig.AcknowledgeEachEntry = true;
        run.Speak();
        run.Voice();
        rig.Advance(TimeSpan.FromSeconds(1));
        var first = Assert.IsType<VolumeMatchOffer>(run.Match.Offer);
        Assert.False(rig.View.CancelCanAct);
        rig.Cancel();
        Assert.Equal(first, run.Match.Offer);
        run.Speak(Phrase(0.075f));
        Assert.False(run.Act("apply", first.Token).Accepted);
        run.Voice();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.3, run.Match.Offer!.Suggested, 4);
        Assert.True(rig.Ask(new Intent("say-text", new Dictionary<string, string> { ["text"] = "Words", ["test"] = "true" })).Accepted);
        rig.EndTranslate("Typed.");
        rig.EndSynthesize(new SynthesizedClip(Phrase(0.25f, 24_000), 24_000));
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(run.Match.Offer);
        Assert.True(rig.View.HeadphoneTest.AwaitingHold);
        Assert.Equal(3, rig.Entries.DistinctBy(entry => entry.Number).Count());
        Assert.Empty(rig.ClipFrames());
    }
}

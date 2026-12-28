using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;

namespace TranslationPortal.Tests.Support;

internal sealed class VolumeMatchRig : IDisposable
{
    public DirectionsRig Rig { get; }
    public StandInEndpoint Mic { get; }
    public StandInEndpoint Phones { get; }
    public VolumeMatchView Match => Rig.View.VolumeMatch;
    public SettingsStore Settings => Rig.Settings;

    public VolumeMatchRig(double original = 0, bool cable = true, bool stereo = false)
    {
        Rig = new DirectionsRig(withCable: cable);
        try
        {
            Mic = Rig.MakeEverythingPresent(stereo ? new(16_000, 2) : DirectionsRig.Mono16k);
            Phones = Rig.Edge.AddHeadphones(format: new(24_000, 1));
            Assert.True(Settings.ChooseHeadphones(new DeviceChoice(Phones.Endpoint.Id, Phones.Endpoint.Name)).IsSaved);
            Assert.True(Settings.SetOutgoingVoiceVolume(0.4).IsSaved);
            Assert.True(Settings.SetOutgoingOriginalVolume(original).IsSaved);
            Assert.True(Settings.SetMonitorVolume(0.6).IsSaved);
            Assert.True(Settings.SetModeSoundsSilenced(true).IsSaved);
            Rig.Settle();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // A pulsed 200 Hz signal with the given typical active level, at either boundary's sample rate.
    public static float[] Phrase(float level, int rate = 16_000) =>
        Enumerable.Range(0, rate * 3 / 10).Select(i =>
            (i % (rate / 200) < rate / 400 ? level : -level) * (i / (rate / 10) == 1 ? 0.5f : 1f)).ToArray();

    public IntentAnswer Act(string action, string token)
    {
        var answer = DirectionsRig.AnswerTo(Rig.Directions.HandVolumeMatch(action, token));
        Rig.Settle();
        return answer;
    }

    public void Start(bool dedicated = true)
    {
        var answer = dedicated ? Act("start", Match.StartToken!)
            : Rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));
        Assert.True(answer.Accepted, answer.Reason);
        if (dedicated)
        {
            Rig.WaitForView(view => view.VolumeMatch.AwaitingHold || view.VolumeMatch.AwaitingSpeech);
        }
    }

    public void Speak(float[]? samples = null)
    {
        samples ??= Phrase(0.125f);
        Rig.Press(HotkeyAction.PushToTalk);
        Mic.Feed(samples);
        Rig.Advance(TimeSpan.FromMilliseconds(10 * ((samples.Length / Mic.Format.Channels + 159) / 160)));
        Rig.Release(HotkeyAction.PushToTalk);
        Rig.Advance(TimeSpan.FromMilliseconds(30));
    }

    public void Voice(float[]? samples = null)
    {
        Rig.EndRecognize("Test");
        Assert.Empty(Rig.EndTranslate("Sentence").Conversation);
        Rig.EndSynthesize(new SynthesizedClip(samples ?? Phrase(0.25f, 24_000), 24_000));
    }

    public VolumeMatchOffer Offer()
    {
        Start();
        Speak();
        Voice();
        Rig.Acknowledge(1);
        Rig.Advance(TimeSpan.FromSeconds(1));
        return Assert.IsType<VolumeMatchOffer>(Match.Offer);
    }

    public void Dispose() => Rig.Dispose();
}

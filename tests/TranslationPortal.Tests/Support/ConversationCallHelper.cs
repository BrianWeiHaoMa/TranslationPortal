using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Tests.Support;

/// <summary>Shared call setup, incoming speech feeding, and open-step queries for conversation and listening timing checks.</summary>
internal static class ConversationCallHelper
{
    public static (StandInProcess App, StandInEndpoint Headphones) SetupCall(
        DirectionsRig rig, EngineName engineName, bool incomingVoiced, Language user = Language.Japanese,
        Language call = Language.English, int? lagLimitMilliseconds = null)
    {
        rig.AddMicrophone();
        rig.ChooseMicrophone();
        rig.SelectNewProfile(user, call);
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(lagLimitMilliseconds).IsSaved);

        if (engineName == EngineName.Gemini)
        {
            rig.Gemini.SetReady(true);
            Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            rig.WaitForView(view => view.Engine == EngineName.Gemini);
        }
        else
        {
            rig.Local.SetReady(true);
        }

        if (!incomingVoiced)
        {
            Assert.True(rig.Settings.SetListening(true).IsSaved);
        }

        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        if (incomingVoiced)
        {
            Assert.True(rig.SwitchIncoming(true).Accepted);
        }
        else
        {
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }

        rig.Settle();
        return (app, headphones);
    }

    public static void FeedIncomingUtterance(DirectionsRig rig, StandInProcess app)
    {
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
    }

    public static IntentAnswer Say(DirectionsRig rig, string text, bool test = false)
    {
        var arguments = new Dictionary<string, string> { [Intent.SayTextText] = text };
        if (test)
        {
            arguments[Intent.SayTextTest] = "true";
        }

        return rig.Ask(new Intent(Intent.SayTextName, arguments));
    }

    public static ScriptedStep<string> OpenRecognize(ScriptedEngine engine, Language language) =>
        Assert.IsType<ScriptedStep<string>>(Assert.Single(OpenRecognizes(engine, language)));

    public static List<ScriptedStep<string>> OpenRecognizes(ScriptedEngine engine, Language language) =>
        engine.Steps.Where(step => step.IsOpen && step.Given is RecognizeGiven given && given.Language == language).Cast<ScriptedStep<string>>().ToList();

    public static List<ScriptedStep<string>> OpenTranslates(ScriptedEngine engine) =>
        engine.Steps.Where(step => step.IsOpen && step.Given is TranslateGiven).Cast<ScriptedStep<string>>().ToList();
}

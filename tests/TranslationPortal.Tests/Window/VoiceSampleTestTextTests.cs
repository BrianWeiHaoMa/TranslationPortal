using System.Text;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.VoicesPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// What a voice sample says once the run has a test voiced whole (G29): the latest such test's voiced text, in its own
/// language and under the engine that voiced it, kept in memory only (N3, R4) and never handed to another engine (G2).
/// </summary>
public sealed class VoiceSampleTestTextTests
{
    private const string FirstTest = "Two enemies on the right.";
    private const string LaterTest = "Watch out behind you.";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Samples_say_the_latest_test_voiced_whole_and_keep_it_past_a_failed_or_cut_short_one()
    {
        using var storage = new ScratchFolder();
        using var app = TestingApp(storage);

        Assert.Equal(DirectionsPart.SampleSentence(Language.English), SampleSays(app, "local", "en", "en-voice-2", id: 10));
        Assert.Null(TestText(app, "en"));

        VoicedTest(app, "右に敵が二人", FirstTest);
        Assert.Equal(FirstTest, SampleSays(app, "local", "en", "en-voice-2", id: 11));
        Assert.Equal(FirstTest, SampleSays(app, "local", "en", "en-voice-1", id: 12));
        Assert.Equal(FirstTest, TestText(app, "en"));

        // The test was voiced in English: a Japanese sample still says its own sentence.
        Assert.Equal(DirectionsPart.SampleSentence(Language.Japanese), SampleSays(app, "local", "ja", "ja-voice-1", id: 13));
        Assert.Null(TestText(app, "ja"));

        // A failed test, then one cut short by a cancel, leave the voiced one in place.
        app.Hold();
        app.Steps.EndRecognize("後ろ");
        app.Steps.FailStep<TranslateGiven>(FailureCause.EngineError, "The engine stopped.");
        app.Advance(Second);
        app.Hold();
        app.Steps.EndRecognize("後ろに");
        app.Steps.EndTranslate("Cut short words.");
        app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, 2 * Second, 24_000), 24_000));
        app.Advance(Second / 4);
        app.PageSays("""{"type":"intent","id":20,"name":"cancel"}""");
        app.Advance(Second);
        Assert.Contains(app.EntriesSent, entry => (string?)entry["outcome"] == "cut-short");
        Assert.Equal(FirstTest, SampleSays(app, "local", "en", "en-voice-2", id: 14));

        VoicedTest(app, "後ろにいる", LaterTest);
        Assert.Equal(LaterTest, SampleSays(app, "local", "en", "en-voice-2", id: 15));
        Assert.Equal(LaterTest, TestText(app, "en"));

        // Nothing of either test reaches a file (N3).
        foreach (var file in Directory.EnumerateFiles(storage.Path, "*", SearchOption.AllDirectories))
        {
            var text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
            Assert.DoesNotContain("enemies", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Watch out", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_local_test_is_never_said_by_a_cloud_voice_and_is_said_again_once_local_is_back()
    {
        using var storage = new ScratchFolder();
        using var app = TestingApp(storage);
        app.Gemini.SetReady(true);
        VoicedTest(app, "右に敵が二人", FirstTest);

        app.PageChoosesEngine(EngineName.Gemini, id: 30);
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        Assert.Null(TestText(app, "en"));
        Assert.Equal(DirectionsPart.SampleSentence(Language.English), SampleSays(app, "gemini", "en", "en-voice-2", id: 31));
        Assert.DoesNotContain(app.Gemini.Steps, step => step.Given is SynthesizeGiven { Text: FirstTest });

        app.PageChoosesEngine(EngineName.Local, id: 32);
        WaitForVoices(app, voices => (string?)voices["engine"] == "local");
        Assert.Equal(FirstTest, TestText(app, "en"));
        Assert.Equal(FirstTest, SampleSays(app, "local", "en", "en-voice-2", id: 33));
    }

    [Fact]
    public void A_cloud_test_is_said_by_local_voices_but_a_later_local_test_never_reaches_the_cloud()
    {
        using var storage = new ScratchFolder();
        using var app = TestingApp(storage);
        app.Gemini.SetReady(true);
        app.PageChoosesEngine(EngineName.Gemini, id: 50);
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        VoicedTest(app, "右に敵が二人", FirstTest);
        Assert.Equal(FirstTest, SampleSays(app, "gemini", "en", "en-voice-2", id: 51));

        // The local engine sends nothing off the PC: it may say a test the cloud engine voiced.
        app.PageChoosesEngine(EngineName.Local, id: 52);
        WaitForVoices(app, voices => (string?)voices["engine"] == "local");
        Assert.Equal(FirstTest, TestText(app, "en"));
        Assert.Equal(FirstTest, SampleSays(app, "local", "en", "en-voice-2", id: 53));
        VoicedTest(app, "後ろにいる", LaterTest);
        Assert.Equal(LaterTest, SampleSays(app, "local", "en", "en-voice-2", id: 54));

        // Back on the cloud engine, its samples say its own test, never the later local one (G2).
        app.PageChoosesEngine(EngineName.Gemini, id: 55);
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        Assert.Equal(FirstTest, TestText(app, "en"));
        Assert.Equal(FirstTest, SampleSays(app, "gemini", "en", "en-voice-2", id: 56));
        Assert.DoesNotContain(app.Gemini.Steps, step => step.Given is SynthesizeGiven { Text: LaterTest } or TranslateGiven { Text: "後ろにいる" });
    }

    [Fact]
    public void Under_a_same_language_profile_samples_say_the_test_as_it_was_recognized()
    {
        using var storage = new ScratchFolder();
        using var app = TestingApp(storage);
        var profile = app.Settings.Current.SelectedProfile!;
        Assert.True(app.Settings.EditProfile(profile.Id, profile.Name, Language.English, Language.English, profile.Context).IsSaved);
        app.Settle();

        StartTest(app);
        app.Hold();
        app.Steps.EndRecognize("Push now.");
        app.Steps.EndSynthesize();
        app.Advance(Second);

        Assert.Equal("Push now.", SampleSays(app, "local", "en", "en-voice-2", id: 40));
    }

    private static AppRig TestingApp(ScratchFolder storage)
    {
        var app = new AppRig(storage: storage) { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent(new(16_000, 1)).Sound = _ => 0.25f;
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        return app;
    }

    private static void StartTest(AppRig app)
    {
        if (!(bool)app.View["headphoneTest"]!["active"]!)
        {
            app.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test"}""");
            app.WaitForView(view => (bool)view["headphoneTest"]!["active"]!);
        }
    }

    private static void VoicedTest(AppRig app, string recognized, string translated)
    {
        StartTest(app);
        app.Hold();
        app.Steps.EndRecognize(recognized);
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize();
        app.Advance(Second);
        Assert.Equal("voiced", (string?)app.EntriesSent.Last()["outcome"]);
    }

    private static string SampleSays(AppRig app, string engine, string language, string voice, long id)
    {
        Assert.True(Accepted(Sample(app, engine, language, voice, id)));
        var given = app.Steps.EndSynthesize();
        app.Advance(Second);
        Assert.Equal((language, voice), (given.Language.Name(), given.Voice));
        return given.Text;
    }

    private static string? TestText(AppRig app, string language) =>
        (string?)Voices(app)["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == language)!["testText"];
}

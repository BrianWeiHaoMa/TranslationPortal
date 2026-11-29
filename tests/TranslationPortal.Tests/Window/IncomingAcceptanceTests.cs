using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeardCues;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Composed checks through <see cref="AppRig"/> for product Done-when checks 2, 9, and 10 (R8).
/// </summary>
public sealed class IncomingAcceptanceTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly TimeSpan CueObservation = TimeSpan.FromSeconds(1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice MusicPlayer = new(@"C:\Apps\Music\MusicPlayer.exe", "MusicPlayer", "Music Co.");

    private static JsonObject SendIntent(AppRig app, long id, string name, JsonObject? arguments = null)
    {
        app.PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = id,
            ["name"] = name,
            ["arguments"] = arguments ?? new JsonObject(),
        }.ToJsonString());
        return app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
    }

    [Fact]
    public void Product_check_2_incoming_translates_call_app_excludes_other_program_and_shortest_lag_limit_skips_late_utterances()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        var music = app.Edge.AddProcess(200, 0, 201, MusicPlayer.Path, MusicPlayer.ProductName, MusicPlayer.CompanyName, format: Mono16k);
        app.Settle();
        app.PageLoaded();

        Assert.True((bool)SendIntent(app, 1, "set-mode-sounds-silenced", new() { ["value"] = "true" })["accepted"]!);
        Assert.True((bool)SendIntent(app, 2, "choose-call-app", new() { ["path"] = Discord.Path })["accepted"]!);
        Assert.True((bool)SendIntent(app, 3, "set-incoming-pause", new() { ["value"] = "200" })["accepted"]!);
        Assert.True((bool)SendIntent(app, 4, "set-incoming-maximum", new() { ["value"] = "1000" })["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", id: 5)["accepted"]!);
        Assert.True((bool)app.View["incoming"]!["on"]!);

        // Another program (not started by Discord) has no loopback opened; Discord's speech is captured and translated.
        Assert.Null(music.LoopbackEndpoint);
        Assert.NotNull(discord.LoopbackEndpoint);

        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        app.Steps.EndRecognize("Nice, let's push now");
        var translated = app.Steps.EndTranslate("いいね、今行こう");
        Assert.Equal(Language.English, translated.From);
        Assert.Equal(Language.Japanese, translated.To);
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip with { Samples = Signals.Constant(0.3f, TimeSpan.FromMilliseconds(200), 24_000) });
        app.Advance(TimeSpan.FromMilliseconds(400));

        Assert.Equal("incoming", (string?)app.Entry(1)["direction"]);
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(app.ClipFrames());

        // Shortest incoming lag limit (2000 ms): late utterances are skipped as Not voiced.
        Assert.True((bool)SendIntent(app, 6, "set-incoming-lag-limit", new() { ["value"] = "2000" })["accepted"]!);
        discord.LoopbackEndpoint.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        // Hold recognition past the 2000 ms lag limit.
        app.Advance(TimeSpan.FromMilliseconds(2500));
        app.Steps.EndRecognize("Too late friend");
        app.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal("not-voiced", (string?)app.Entry(2)["outcome"]);
        Assert.Null(app.Entry(2)["delayMilliseconds"]);

        // Turning Incoming off closes call-app capture and leaves call-app sound untouched.
        Assert.True((bool)app.PageAsksIncoming("off", id: 7)["accepted"]!);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.False(discord.LoopbackEndpoint.Stream!.IsRunning);
        var entriesBeforeOff = app.EntriesSent.Count;
        app.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(entriesBeforeOff, app.EntriesSent.Count);
    }

    [Fact]
    public void Product_check_9_separate_incoming_profile_translates_in_mandarin_under_its_context_then_returns_to_shared_profile()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        app.PageLoaded();

        // Create a second profile: user language Mandarin Chinese, call language English, with its own context.
        Assert.True((bool)SendIntent(app, 1, "create-profile", new()
        {
            ["name"] = "Call – Mandarin",
            ["userLanguage"] = "zh",
            ["callLanguage"] = "en",
            ["context"] = "Translate incoming call speech into casual Mandarin.",
        })["accepted"]!);
        var mandarinId = app.Settings.Current.Profiles.Single(p => p.Name == "Call – Mandarin").Id;
        Assert.True((bool)SendIntent(app, 2, "select-incoming-profile", new() { ["id"] = mandarinId })["accepted"]!);
        Assert.True((bool)SendIntent(app, 3, "choose-call-app", new() { ["path"] = Discord.Path })["accepted"]!);
        Assert.True((bool)SendIntent(app, 4, "set-incoming-pause", new() { ["value"] = "200" })["accepted"]!);
        Assert.True((bool)app.PageAsks("translating", id: 5)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", id: 6)["accepted"]!);

        // Outgoing uses Japanese -> English under Apex – Japanese's context.
        app.Hold();
        app.Steps.EndRecognize("右に敵がいる");
        var outTranslate = app.Steps.EndTranslate("Enemy on the right");
        Assert.Equal(Language.Japanese, outTranslate.From);
        Assert.Equal(Language.English, outTranslate.To);
        Assert.Equal("We are playing Apex Legends.", outTranslate.Context);
        var outSynth = app.Steps.EndSynthesize();
        Assert.Equal(Language.English, outSynth.Language);
        app.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.NotEmpty(app.ClipFrames());

        // Incoming uses English -> Mandarin Chinese under Call – Mandarin's context.
        var headphoneFramesBefore = headphones.FramesHanded;
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        app.Steps.EndRecognize("Watch the left flank");
        var inTranslate = app.Steps.EndTranslate("注意左边侧翼");
        Assert.Equal(Language.English, inTranslate.From);
        Assert.Equal(Language.MandarinChinese, inTranslate.To);
        Assert.Equal("Translate incoming call speech into casual Mandarin.", inTranslate.Context);
        var inSynth = app.Steps.EndSynthesize();
        Assert.Equal(Language.MandarinChinese, inSynth.Language);
        app.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal("voiced", (string?)app.Entry(2)["outcome"]);
        Assert.Contains(headphones.Handed[headphoneFramesBefore..], sample => sample != 0);

        // Stop using the second profile: incoming returns to the shared Japanese profile.
        Assert.True((bool)SendIntent(app, 7, "clear-incoming-profile", new())["accepted"]!);
        discord.LoopbackEndpoint.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        app.Steps.EndRecognize("Good job");
        var sharedTranslate = app.Steps.EndTranslate("よくやった");
        Assert.Equal(Language.English, sharedTranslate.From);
        Assert.Equal(Language.Japanese, sharedTranslate.To);
        Assert.Equal("We are playing Apex Legends.", sharedTranslate.Context);
        var sharedSynth = app.Steps.EndSynthesize();
        Assert.Equal(Language.Japanese, sharedSynth.Language);
        app.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal("voiced", (string?)app.Entry(3)["outcome"]);
    }

    [Fact]
    public void Product_check_10_cancel_preserves_incoming_voicing_incoming_hotkey_plays_mode_sounds_and_silenced_warning_still_plays()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        app.PageLoaded();

        Assert.True((bool)SendIntent(app, 1, "choose-call-app", new() { ["path"] = Discord.Path })["accepted"]!);
        Assert.True((bool)SendIntent(app, 2, "set-incoming-pause", new() { ["value"] = "200" })["accepted"]!);
        Assert.True(Assign(app, "cancel", id: 3));
        PressForAssignment(app, KeyboardKey.W);
        Assert.True(Assign(app, "incoming", id: 4));
        PressForAssignment(app, KeyboardKey.F7);

        // Pass-through hotkey enters translating, then pass-through, then translating again with distinct mode sounds (none on virtual mic).
        var cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        app.Advance(CueObservation);
        AssertCue(ProductSound.EnteredTranslating, headphones.Handed[cueStart..]);
        Assert.Empty(app.ClipFrames());

        cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", app.Mode);
        app.Advance(CueObservation);
        AssertCue(ProductSound.EnteredPassThrough, headphones.Handed[cueStart..]);
        Assert.Empty(app.ClipFrames());

        cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        app.Advance(CueObservation);
        AssertCue(ProductSound.EnteredTranslating, headphones.Handed[cueStart..]);
        Assert.Empty(app.ClipFrames());

        // Incoming hotkey turns Incoming on with its distinct mode sound.
        cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F7);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        app.Advance(CueObservation);
        AssertCue(ProductSound.IncomingTurnedOn, headphones.Handed[cueStart..]);
        Assert.Empty(app.ClipFrames());

        // Outgoing #1 voicing (2 s), outgoing #2 waiting behind it, incoming #3 voicing in headphones (1 s).
        app.Hold();
        app.Steps.EndRecognize("一つ目");
        app.Steps.EndTranslate("First outgoing");
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip with { Samples = Signals.Constant(0.25f, TimeSpan.FromSeconds(2), 24_000) });

        app.Hold();
        app.Steps.EndRecognize("二つ目");
        app.Steps.EndTranslate("Second outgoing");
        app.Steps.EndSynthesize();

        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1200));
        // Advance enough for outgoing #1 to be voicing; incoming #3 is now recognized, translated, synthesized (1 s).
        app.Steps.EndRecognize("Friend speaking");
        app.Steps.EndTranslate("友達の話");
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip with { Samples = Signals.Constant(0.3f, TimeSpan.FromSeconds(1), 24_000) });
        app.Advance(TimeSpan.FromMilliseconds(150));

        Assert.NotNull(app.Entry(1)["delayMilliseconds"]);
        Assert.Null(app.Entry(2)["outcome"]);
        Assert.NotNull(app.Entry(3)["delayMilliseconds"]);
        Assert.Null(app.Entry(3)["outcome"]);

        // Press cancel hotkey (W): outgoing #1 Cut short, outgoing #2 Not voiced, incoming #3 plays whole!
        app.Tap(KeyboardKey.W);
        app.Advance(TimeSpan.FromSeconds(1.5));

        Assert.Equal("translating", app.Mode);
        Assert.Equal("cut-short", (string?)app.Entry(1)["outcome"]);
        Assert.Equal("not-voiced", (string?)app.Entry(2)["outcome"]);
        Assert.Equal("voiced", (string?)app.Entry(3)["outcome"]);

        // Next held outgoing sentence (#4) is voiced normally.
        var framesBeforeNext = app.ClipFrames().Count;
        app.Hold();
        app.Steps.EndRecognize("三つ目");
        app.Steps.EndTranslate("Third outgoing");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(4)["outcome"]);
        Assert.True(app.ClipFrames().Count > framesBeforeNext);

        // Incoming hotkey turns Incoming off with its distinct mode sound, then on again.
        cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F7);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        app.Advance(CueObservation);
        AssertCue(ProductSound.IncomingTurnedOff, headphones.Handed[cueStart..]);

        cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F7);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        app.Advance(CueObservation);
        AssertCue(ProductSound.IncomingTurnedOn, headphones.Handed[cueStart..]);

        // Silence mode sounds, turn both directions off, remove cloud key: pass-through hotkey warns and stays off.
        Assert.True(Silence(app, true, id: 5));
        app.Tap(KeyboardKey.F7);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        app.PageAsks("off", id: 6);
        Assert.Equal("off", app.Mode);
        app.Gemini.SetReady(true);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.Settle();
        app.Gemini.SetReady(false);
        app.Settle();
        app.Advance(CueObservation);

        cueStart = headphones.FramesHanded;
        app.Tap(KeyboardKey.F9);
        app.Advance(CueObservation);
        Assert.Equal("off", app.Mode);
        Assert.Contains("engine-not-ready", app.View["outgoing"]!["setback"]!["lacked"]!.AsArray().Select(item => (string?)item));
        AssertCue(ProductSound.Warning, headphones.Handed[cueStart..]);
    }
}

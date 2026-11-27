using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>The shipped Voices view, driven by the composed app's messages (G7, G29, Composition Window).</summary>
public sealed class VoicesPageTests
{
    private const string OpenVoices = "nav-voices";
    private const string UseEnglishSecond = "use-voice-en-en-voice-2";
    private const string SampleEnglishSecond = "sample-voice-en-en-voice-2";

    [Theory]
    [InlineData(EngineName.Local, "Local engine", 2)]
    [InlineData(EngineName.Gemini, "Gemini", 1)]
    public void The_selected_engine_lists_its_voices_with_the_saved_voice_or_default_in_use(
        EngineName engine, string label, int englishInUse)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        Assert.True(app.Settings.ChooseEngine(engine).IsSaved);
        app.PageLoaded();
        app.WaitForView(view => (string?)view["voices"]!["engine"] == engine.Name());

        var page = Run([.. app.Sent.Select(Deliver), Click(OpenVoices)]);

        Assert.True(page.IsShown("voices-view"));
        Assert.Equal($"Voices · {label}", page.TextOf("voices-title"));
        foreach (var (code, languageLabel, inUse) in new[]
        {
            ("en", "English", englishInUse),
            ("ja", "Japanese", 1),
            ("zh", "Mandarin Chinese", 1),
        })
        {
            var section = page.TextOf($"voices-{code}");
            Assert.Equal(languageLabel, page.TextOf($"voices-{code}-title"));
            for (var number = 1; number <= 2; number++)
            {
                var voice = $"{code}-voice-{number}";
                var use = $"use-voice-{code}-{voice}";
                Assert.Contains($">{voice}<", section, StringComparison.Ordinal);
                Assert.True(page.Has($"sample-voice-{code}-{voice}"));
                Assert.Equal(number == inUse, page.IsDisabled(use));
                Assert.Equal(number == inUse ? "In use" : "Use", page.FieldValues[use]);
                var pressed = number == inUse ? "true" : "false";
                Assert.Matches($"""<input[^>]*id="{use}"[^>]*aria-pressed="{pressed}"[^>]*>""", section);
            }
            Assert.Matches($""">{code}-voice-1</span><span[^>]*>Default</span>""", section);
            Assert.DoesNotMatch($""">{code}-voice-2</span><span[^>]*>Default</span>""", section);
        }
        Assert.True(page.IsHidden("voice-sample-status"));
        Assert.True(page.IsHidden("voice-sample-setback"));
        Assert.True(page.IsHidden("voice-sample-refusal"));
    }

    [Theory]
    [InlineData(EngineName.Local, "local")]
    [InlineData(EngineName.Gemini, "gemini")]
    public void Use_posts_the_engine_language_and_voice_and_waits_for_the_saved_choice(EngineName engine, string engineName)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseEngine(engine).IsSaved);
        app.PageLoaded();
        app.WaitForView(view => (string?)view["voices"]!["engine"] == engine.Name());
        var loaded = app.Sent.Count;

        var asking = Run([.. app.Sent.Select(Deliver), Click(OpenVoices), Click(UseEnglishSecond)]);
        Assert.False(asking.IsDisabled(UseEnglishSecond));
        app.PageSays(VoiceIntent(asking, "choose-voice", engineName));

        var saved = Run([
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenVoices), Click(UseEnglishSecond),
            .. app.Sent.Skip(loaded).Select(Deliver),
        ]);
        Assert.True(saved.IsDisabled(UseEnglishSecond));
        Assert.Equal("In use", saved.FieldValues[UseEnglishSecond]);
        Assert.False(saved.IsDisabled("use-voice-en-en-voice-1"));
    }

    [Fact]
    public void Sample_posts_the_engine_language_and_voice_and_shows_preparing_then_playing()
    {
        using var app = new AppRig();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(true);
        app.PageLoaded();
        var asking = Run([.. app.Sent.Select(Deliver), Click(OpenVoices), Click(SampleEnglishSecond)]);
        app.PageSays(VoiceIntent(asking, "sample-voice", "local"));

        var preparing = Run([.. app.Sent.Select(Deliver), Click(OpenVoices)]);
        Assert.False(preparing.IsHidden("voice-sample-status"));
        Assert.Equal("Preparing a sample of en-voice-2…", preparing.TextOf("voice-sample-status"));

        app.Steps.EndSynthesize();
        var playing = Run([.. app.Sent.Select(Deliver), Click(OpenVoices)]);
        Assert.False(playing.IsHidden("voice-sample-status"));
        Assert.Equal("Playing a sample of en-voice-2 in your headphones", playing.TextOf("voice-sample-status"));
    }

    [Fact]
    public void A_refused_sample_shows_the_missing_headphones_and_clears_its_answer_on_the_next_ask()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.Gemini.SetReady(true);
        app.PageLoaded();
        // The selection takes effect once Gemini's preparation ends; until then the view lists the local engine's voices.
        app.WaitForView(view => (string?)view["voices"]!["engine"] == "gemini");
        var initial = app.Sent.Select(Deliver).ToArray();
        var asking = Run([.. initial, Click(OpenVoices), Click(SampleEnglishSecond)]);
        app.PageSays(VoiceIntent(asking, "sample-voice", "gemini"));
        var updates = app.Sent.Skip(initial.Length).ToArray();
        var answer = Assert.Single(updates.Select(text => JsonNode.Parse(text)!), message => (string?)message["type"] == "answer");
        Assert.False((bool)answer["accepted"]!);
        var reason = (string)answer["reason"]!;
        Assert.Contains("headphones", reason, StringComparison.OrdinalIgnoreCase);

        PageStep[] refused = [.. initial, Click(OpenVoices), Click(SampleEnglishSecond), .. updates.Select(Deliver)];
        var page = Run(refused);
        Assert.True(page.IsHidden("voice-sample-status"));
        Assert.False(page.IsHidden("voice-sample-setback"));
        Assert.Equal("The sample of en-voice-2 could not play", page.TextOf("voice-sample-setback-title"));
        var items = page.TextOf("voice-sample-setback-items");
        Assert.Contains("No headphones are chosen.", items, StringComparison.Ordinal);
        Assert.Contains("Choose your headphones in Audio Devices.", items, StringComparison.Ordinal);
        Assert.False(page.IsHidden("voice-sample-refusal"));
        Assert.Equal(reason, page.TextOf("voice-sample-refusal"));
        Assert.True(page.IsHidden("note"));

        var retry = Run([.. refused, Click(SampleEnglishSecond)]);
        Assert.True(retry.IsHidden("voice-sample-refusal"));
    }

    private static string VoiceIntent(PageRun page, string name, string engine)
    {
        var intent = Assert.Single(page.Posted.Select(text => JsonNode.Parse(text)!), message => (string?)message["type"] == "intent");
        Assert.Equal(name, (string?)intent["name"]);
        var args = intent["arguments"]!.AsObject();
        Assert.Equal(3, args.Count);
        Assert.Equal(engine, (string?)args["engine"]);
        Assert.Equal("en", (string?)args["language"]);
        Assert.Equal("en-voice-2", (string?)args["voice"]);
        return intent.ToJsonString();
    }
}

using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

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
        Assert.Equal($"These are {label}'s voices; each engine has its own. Samples play in your headphones only. Choose headphones first.",
            page.TextOf("voices-used-now-engine"));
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
                // The chosen voice shows the words In use, not a button; every other one a plain Use button.
                Assert.Equal(number == inUse, page.IsHidden(use));
                Assert.Equal(number != inUse, page.IsHidden($"in-use-voice-{code}-{voice}"));
                Assert.Equal("Use", page.TextOf(use));
                Assert.Equal("In use", page.TextOf($"in-use-voice-{code}-{voice}"));
                Assert.Matches($"""<button[^>]*class="btn btn-small voice-use"[^>]*id="{use}"[^>]*>""", section);
                Assert.Matches($"""<span[^>]*class="is-selected-badge voice-in-use"[^>]*id="in-use-voice-{code}-{voice}"[^>]*>""", section);
            }
            Assert.Matches($""">{code}-voice-1</span><span[^>]*>Default</span>""", section);
            Assert.DoesNotMatch($""">{code}-voice-2</span><span[^>]*>Default</span>""", section);
        }
        Assert.Empty(VoicesPage.SampledControls(page));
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
        Assert.False(asking.IsHidden(UseEnglishSecond));
        app.PageSays(VoiceIntent(asking, "choose-voice", engineName));

        var saved = Run([
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenVoices), Click(UseEnglishSecond),
            .. app.Sent.Skip(loaded).Select(Deliver),
        ]);
        Assert.True(saved.IsHidden(UseEnglishSecond));
        Assert.False(saved.IsHidden("in-use-voice-en-en-voice-2"));
        Assert.False(saved.IsHidden("use-voice-en-en-voice-1"));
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

        // The state shows on the sampled voice's own row.
        var preparing = Run([.. app.Sent.Select(Deliver), Click(OpenVoices)]);
        Assert.Equal(("preparing", "Preparing a sample of en-voice-2 in English"), VoicesPage.SampleState(preparing, SampleEnglishSecond));
        Assert.Equal([SampleEnglishSecond], VoicesPage.SampledControls(preparing));

        app.Steps.EndSynthesize();
        var playing = Run([.. app.Sent.Select(Deliver), Click(OpenVoices)]);
        Assert.Equal(("playing", "Playing a sample of en-voice-2 in English in your headphones"), VoicesPage.SampleState(playing, SampleEnglishSecond));
        Assert.Equal([SampleEnglishSecond], VoicesPage.SampledControls(playing));
    }

    [Fact]
    public void A_refused_sample_shows_one_message_then_offers_the_original_voice_when_headphones_return()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.Gemini.SetReady(true);
        var chosen = app.MakeHeadphonesPresent();
        app.PageLoaded();
        // The selection takes effect once Gemini's preparation ends; until then the view lists the local engine's voices.
        app.WaitForView(view => (string?)view["voices"]!["engine"] == "gemini");
        var initial = app.Sent.Select(Deliver).ToArray();
        var asking = Run([.. initial, Click(OpenVoices), Click(SampleEnglishSecond)]);
        // Without headphones Sample takes no click: these go between the click and the host's answer.
        chosen.Remove();
        app.Settle();
        app.PageSays(VoiceIntent(asking, "sample-voice", "gemini"));
        var updates = app.Sent.Skip(initial.Length).ToArray();
        var answer = Assert.Single(updates.Select(text => JsonNode.Parse(text)!), message => (string?)message["type"] == "answer");
        Assert.False((bool)answer["accepted"]!);
        var reason = (string)answer["reason"]!;
        Assert.Contains("headphones", reason, StringComparison.OrdinalIgnoreCase);

        PageStep[] refused = [.. initial, Click(OpenVoices), Click(SampleEnglishSecond), .. updates.Select(Deliver)];
        var page = Run(refused);
        Assert.Empty(VoicesPage.SampledControls(page));
        Assert.False(page.IsHidden("voice-sample-setback"));
        Assert.Equal("The sample of en-voice-2 could not play", page.TextOf("voice-sample-setback-title"));
        var items = page.TextOf("voice-sample-setback-items");
        Assert.Contains("are not connected or are turned off.", items, StringComparison.Ordinal);
        Assert.Contains("Connect them or turn them on", items, StringComparison.Ordinal);
        Assert.True(page.IsHidden("voice-sample-refusal"));
        Assert.True(page.IsHidden("note"));

        var fix = Run([.. refused, PointerClick("#voice-sample-setback-items button")]);
        Assert.True(fix.IsShown("audio-devices-view"));

        chosen.Return();
        app.Settle();
        var headphones = chosen;
        var restoredView = Deliver(app.View.ToJsonString());
        var restored = Run([.. refused, restoredView]);
        var restoredItems = restored.TextOf("voice-sample-setback-items");
        Assert.Contains("Your headphones were missing; they are there now.", restoredItems, StringComparison.Ordinal);
        Assert.DoesNotContain("<button", restoredItems, StringComparison.Ordinal);
        var replay = Run([.. refused, restoredView, PointerClick("#voice-sample-setback .message-retry:not([hidden])")]);
        var intents = replay.Posted.Select(text => JsonNode.Parse(text)!).Where(message => (string?)message["type"] == "intent").ToArray();
        Assert.Equal(2, intents.Length);
        Assert.Equal("sample-voice", (string?)intents[1]["name"]);
        Assert.True(JsonNode.DeepEquals(intents[0]["arguments"], intents[1]["arguments"]));

        headphones.Remove();
        app.Settle();
        var missingAgain = Run([.. refused, restoredView, PointerClick("#voice-sample-setback .message-close"),
            Deliver(app.View.ToJsonString()), PointerClick("#voice-sample-setback-items button")]);
        Assert.True(missingAgain.IsShown("audio-devices-view"));
    }

    [Fact]
    public void Closing_a_refused_sample_returns_visible_focus_to_the_original_voice()
    {
        // Without headphones Sample takes no click, so the refusal comes from an engine that is not ready.
        using var app = new AppRig();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        PageStep[] request = [.. app.Sent.Select(Deliver), Click(OpenVoices), Click("voice-language-zh"), Click("sample-voice-zh-zh-voice-2")];
        var intent = Assert.Single(Run(request).Posted, message => (string?)JsonNode.Parse(message)!["type"] == "intent");
        var before = app.Sent.Count;
        app.PageSays(intent);
        PageStep[] refused = [.. request, .. app.Sent.Skip(before).Select(Deliver)];
        RunAtCssViewport(800, 580, [.. refused, Inspect(new { })], """
            function inspectPage() {
              const close = document.querySelector('#voice-sample-setback .message-close');
              close.scrollIntoView({ block: 'start' });
              close.focus();
              close.click();
              const sample = document.getElementById('sample-voice-zh-zh-voice-2');
              const box = sample.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (document.activeElement !== sample || !sample.contains(hit)) throw new Error('Sample focus is clipped');
            }
            """);
    }

    [Fact]
    public void A_dismissed_sample_message_stays_closed_when_its_engine_is_selected_again()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        Assert.False(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-2", id: 1)));
        var before = app.Sent.Count;
        PageStep[] closed = [.. app.Sent.Select(Deliver), Click(OpenVoices), PointerClick("#voice-sample-setback .message-close")];

        app.PageChoosesEngine(EngineName.Gemini, 2);
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        app.PageChoosesEngine(EngineName.Local, 3);
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "local");
        var returned = Run([.. closed, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.True(returned.IsHidden("voice-sample-setback"));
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

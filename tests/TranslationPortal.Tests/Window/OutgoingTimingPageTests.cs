using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings → Outgoing "ordered for its two users" ("Inline advice, dimmed fields, one card"), Incoming's pause advice,
/// and the small copy ("Waiting for a pause"; hints halved; "One dim line under the Profiles and Engines titles"),
/// through the composed app and headless Edge, keeping open mic's lengths settable under push-to-talk (G9, G10), each
/// shortened hint true (G16, G25, G30), and the import's rows named as the screen names them (G31).
/// </summary>
public sealed class OutgoingTimingPageTests
{
    // The default and range lead, before any edit (G9, G13); the advice follows.
    private const string Advice = "Default 0.8 s (0.1–5 s). Sentences cut off? Make it longer. Translations slow to start? Make it shorter.";

    private static PageRun RunPage(int width, int height, PageStep[] steps) => RunAtCssViewport(width, height, steps, Inspection);

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void Outgoing_has_one_voice_card_and_both_pause_lengths_say_their_advice_beside_the_field(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();

        var page = RunPage(width, height, [
            .. app.Sent.Select(Deliver), Click("nav-outgoing"),
            Inspect(new { card = "outgoing-sound-title", fields = new[] { "outgoing-voice-volume", "outgoing-original-volume", "outgoing-lag-limit", "divider", "monitor-volume" } }),
            Inspect(new { advice = "open-mic-pause", words = Advice }), NoHorizontalOverflow(),
            Click("nav-incoming"), Inspect(new { advice = "incoming-pause", words = Advice }), NoHorizontalOverflow(),
        ]);

        Assert.Equal("Your voice while translating", page.TextOf("outgoing-sound-title"));
        Assert.False(page.Has("outgoing-monitor-title"));
        Assert.False(page.Has("open-mic-pause-info"));
        Assert.False(page.Has("incoming-pause-info"));
    }

    [Fact]
    public void Under_push_to_talk_open_mic_timing_is_dimmed_yet_its_lengths_can_still_be_set()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] outgoing = [.. app.Sent.Select(Deliver), Click("nav-outgoing")];

        var page = RunPage(800, 580, [.. outgoing, Inspect(new { timing = true, dimmed = true }),
            TypeIn("open-mic-pause", "1.5"), CommitValue("open-mic-pause", enter: true)]);

        var asked = page.Posted.Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(message => (string?)message["type"] == WindowMessages.IntentType && (string?)message["name"] == "set-open-mic-pause");
        Assert.Single(asked);
        Assert.Equal("Open mic timing · used when Open mic is chosen", Regex.Replace(page.TextOf("open-mic-timing-title"), "<[^>]+>", ""));

        var before = app.Sent.Count;
        Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        app.Settle();
        RunPage(800, 580, [.. outgoing, .. app.Sent.Skip(before).Select(Deliver), Inspect(new { timing = true, dimmed = false })]);
    }

    [Fact]
    public void Every_Outgoing_and_Incoming_field_label_is_the_one_the_import_names()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunPage(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-outgoing")]);
        string Label(string control) => page.Dom.Split($"for=\"{control}\"")[1].Split('>', 2)[1].Split('<')[0];
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        // Each field alone changed gives the import's one row for it; fields shared across directions carry their direction first.
        (string Control, SettingsDocument File, string? Prefix)[] fields =
        [
            ("open-mic-pause", saved with { OpenMicPauseMilliseconds = 1500 }, null),
            ("open-mic-maximum", saved with { OpenMicMaximumMilliseconds = 9000 }, null),
            ("outgoing-voice-volume", saved with { OutgoingVoiceVolume = 0.5 }, "Outgoing"),
            ("outgoing-original-volume", saved with { OutgoingOriginalVolume = 0.5 }, null),
            ("monitor-volume", saved with { MonitorVolume = 0.5 }, null),
            ("outgoing-lag-limit", saved with { OutgoingLagLimitMilliseconds = 3000 }, "Outgoing"),
            ("incoming-pause", saved with { IncomingPauseMilliseconds = 1500 }, "Incoming"),
            ("incoming-maximum", saved with { IncomingMaximumMilliseconds = 9000 }, "Incoming"),
            ("incoming-voice-volume", saved with { IncomingVoiceVolume = 0.5 }, "Incoming"),
            ("incoming-lag-limit", saved with { IncomingLagLimitMilliseconds = 3000 }, "Incoming"),
        ];

        foreach (var (control, file, prefix) in fields)
        {
            var label = Label(control);
            var row = Assert.Single(SettingsComparison.Differences(saved, file, hotkey => hotkey.ToString()));
            Assert.Equal(prefix is not null ? $"{prefix} {char.ToLowerInvariant(label[0])}{label[1..]}" : label, row.Label);
        }
    }

    [Fact]
    public void The_shortened_hints_keep_every_fact_their_lines_promise()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = Run([.. app.Sent.Select(Deliver)]);

        var sounds = page.TextOf("mode-sounds-hint");
        foreach (var fact in new[] { "Translating", "Pass-through", "Off", "Incoming on and off", "Cancel" })
        {
            Assert.Contains(fact, sounds, StringComparison.Ordinal);
        }

        Assert.Contains("headphones only", page.TextOf("sound-effects-hint"), StringComparison.Ordinal);
        Assert.Contains("Off or Pass-through sound once per hold", page.TextOf("press-sound-hint"), StringComparison.Ordinal);
        Assert.Contains("failed utterances", page.TextOf("warning-sounds-hint"), StringComparison.Ordinal);
        var listening = page.TextOf("listening-hint");
        foreach (var fact in new[] { "Heard", "never voiced", "listening starts after your first direction switch" })
        {
            Assert.Contains(fact, listening, StringComparison.Ordinal);
        }
        Assert.Contains("applies from the next utterance and clears conversation memory", page.TextOf("active-profiles-note"), StringComparison.Ordinal);
    }

    [Fact]
    public void Open_mic_capture_on_Session_waits_for_a_pause()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var view = app.View.DeepClone().AsObject();
        view["outgoing"]!["mode"] = "translating";
        view["outgoingSettings"]!["captureStyle"] = "open-mic";
        view["outgoingSettings"]!["effectiveCaptureStyle"] = "open-mic";
        view["microphoneMeter"]!["capturing"] = true;

        var page = Run([.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())]);

        Assert.Equal("Capturing", page.TextOf("session-outgoing-speak-title"));
        Assert.Equal("Waiting for a pause", page.TextOf("capture-style-status"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Profiles_and_Engines_each_say_what_they_are_for_under_their_title(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();

        var page = RunPage(width, height, [
            .. app.Sent.Select(Deliver),
            Click("nav-profiles"), Inspect(new { lede = "profiles" }), FitsWithoutClipping("#profiles-lede"), NoHorizontalOverflow(),
            Click("nav-engines"), Inspect(new { lede = "engines" }), FitsWithoutClipping("#engines-lede"), NoHorizontalOverflow(),
        ]);

        Assert.Equal("Your language, the call’s language, and what the call is about.", page.TextOf("profiles-lede"));
        Assert.Equal("What recognizes, translates and voices speech: on this PC, or at a cloud provider through your own key.", page.TextOf("engines-lede"));
    }

    private const string Inspection = """
        function inspectPage(expected) {
          const require = (condition, message) => { if (!condition) throw new Error(message); };
          const visible = (node) => Boolean(node && node.getClientRects().length && getComputedStyle(node).visibility === 'visible');
          if (expected.card) {
            const card = document.getElementById(expected.card).closest('.card');
            require(document.querySelectorAll('#outgoing-view .card').length === 2, 'Outgoing does not have its two cards');
            const order = [...card.querySelectorAll('.divider, input[type="number"], input.slider-num, input.stepper-num, select')]
              .map((node) => node.classList.contains('divider') ? 'divider' : node.id);
            require(JSON.stringify(order) === JSON.stringify(expected.fields), 'The voice card holds ' + JSON.stringify(order));
            return;
          }
          if (expected.advice) {
            const input = document.getElementById(expected.advice);
            const hint = document.getElementById(expected.advice + '-hint');
            hint.scrollIntoView({ block: 'nearest' });
            require(visible(hint) && hint.textContent === expected.words && !hint.closest('.info-popover'),
              'The advice for #' + expected.advice + ' is not shown beside it');
            require((input.getAttribute('aria-describedby') || '').split(/\s+/).includes(hint.id), 'The field is not described by its advice');
            const field = input.closest('.field');
            require(!field.querySelector('.info-button, .info-popover'), 'The field still has a popover');
            const box = input.getBoundingClientRect();
            require(input.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2)), 'Something covers the stepper');
            return;
          }
          if (expected.timing) {
            const group = document.getElementById('open-mic-timing');
            const probe = document.createElement('span');
            probe.style.color = 'var(--text-3)';
            group.append(probe);
            const dim = getComputedStyle(probe).color;
            probe.remove();
            const colours = [...group.querySelectorAll('.field-label, .stepper-num')].map((node) => getComputedStyle(node).color);
            require(colours.length === 5 && colours.every((colour) => (colour === dim) === expected.dimmed),
              'Open mic timing labels and values are ' + JSON.stringify(colours) + ', dim is ' + dim);
            require([...group.querySelectorAll('.field')].every((field) => getComputedStyle(field).opacity === '1'), 'A timing field is faded');
            require(visible(document.getElementById('open-mic-timing-note')) === expected.dimmed, 'The "used when Open mic is chosen" clause disagrees');
            for (const id of ['open-mic-pause', 'open-mic-maximum']) {
              require(!document.getElementById(id).disabled, '#' + id + ' is disabled');
            }
            require([...group.querySelectorAll('.btn-step')].every((button) => !button.disabled), 'A stepper button is disabled');
            return;
          }
          if (expected.lede) {
            const title = document.getElementById(expected.lede + '-title');
            const lede = document.getElementById(expected.lede + '-lede');
            require(visible(title) && visible(lede), 'The ' + expected.lede + ' lede is not shown');
            const titleBox = title.getBoundingClientRect();
            const ledeBox = lede.getBoundingClientRect();
            require(ledeBox.top >= titleBox.bottom - 1 && Math.abs(ledeBox.left - titleBox.left) <= 1, 'The lede is not under its title');
            require(getComputedStyle(lede).color !== getComputedStyle(title).color, 'The lede is not dim');
          }
        }
        """;
}

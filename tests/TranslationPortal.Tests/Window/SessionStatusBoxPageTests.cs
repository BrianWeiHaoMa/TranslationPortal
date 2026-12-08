using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's status boxes at a glance: unfilled while idle with nothing missing, a missing part as the Outgoing box's red
/// title, and while translating the newest call utterance's stage and text beside the own-voice disclosure; and the
/// Outgoing card's Translated voice and Cancel.
/// </summary>
public sealed class SessionStatusBoxPageTests
{
    private const string VoiceVolume = "session-outgoing-voice-volume";

    private static string Entry(int number, string translated, UtteranceOutcome? outcome, bool isTest = false) =>
        WindowMessages.Entry(new(number, outcome == null ? 1 : 2, Direction.Outgoing, "右に敵が二人いる", translated, outcome, null,
            outcome == UtteranceOutcome.Voiced ? TimeSpan.FromMilliseconds(900) : null, IsTest: isTest,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English));

    private static PageStep View(AppRig app, Action<JsonObject> change)
    {
        var view = app.View.DeepClone().AsObject();
        change(view);
        return Deliver(view.ToJsonString());
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Idle_boxes_are_unfilled_and_keep_the_live_boxes_size(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Inspect("idle"),
            View(app, view => { view["outgoing"]!["mode"] = "translating"; view["incoming"]!["on"] = true; }), Inspect("live")], """
            const sizes = {};
            function inspectPage(state) {
              for (const id of ['session-outgoing-speak', 'session-incoming-speak']) {
                const box = document.getElementById(id);
                const style = getComputedStyle(box);
                const rect = box.getBoundingClientRect();
                sizes[id] ??= rect.width + ' x ' + rect.height;
                if (sizes[id] !== rect.width + ' x ' + rect.height) throw new Error(id + ' changed size ' + state);
                const unfilled = style.backgroundColor === 'rgba(0, 0, 0, 0)' && style.borderTopColor === 'rgba(0, 0, 0, 0)';
                if (unfilled !== (state === 'idle')) throw new Error(id + ' filled: ' + !unfilled + ' while ' + state);
              }
            }
            """);
    }

    [Fact]
    public void A_missing_microphone_is_the_Outgoing_boxs_red_title_not_a_red_Off()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = Run([.. app.Sent.Select(Deliver), ReadStyle("#session-outgoing-speak-title", "color"),
            ReadStyle("#capture-style-status", "color")]);
        Assert.Equal("Microphone not chosen", page.TextOf("session-outgoing-speak-title"));
        Assert.Equal("Off · call hears nothing", page.TextOf("capture-style-status"));
        Assert.NotEqual(page.Styles["#session-outgoing-speak-title color"], page.Styles["#capture-style-status color"]);
        Assert.Contains("class=\"speak is-missing\"", page.Dom);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Translating_shows_the_newest_call_utterance_and_never_a_test_beside_the_own_voice_disclosure(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var longText = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out", 12));
        // The longest push-to-talk key a user could assign takes the title's line.
        var page = RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver),
            Deliver(HotkeysPage.WithWords(app, "push-to-talk", "Ctrl + Alt + Shift + Win + Browser Favorites")),
            View(app, view => view["outgoing"]!["mode"] = "translating"), Inspect("before"),
            Deliver(Entry(1, "Two enemies on the right", null)), Deliver(Entry(1, "Two enemies on the right", UtteranceOutcome.Voiced)),
            Deliver(Entry(2, "Test sentence", UtteranceOutcome.Voiced, isTest: true)), Inspect("voiced"),
            View(app, view => { view["outgoing"]!["mode"] = "translating"; view["outgoing"]!["carriesOwnVoice"] = true; }),
            Deliver(Entry(3, longText, null)), Inspect("long")], """
            let height;
            function inspectPage(state) {
              const box = document.getElementById('session-outgoing-speak');
              height ??= box.getBoundingClientRect().height;
              if (box.getBoundingClientRect().height !== height) throw new Error('The box grew ' + state);
              const sub = document.getElementById('capture-style-status');
              const spare = document.getElementById('session-outgoing-push-to-talk');
              const expected = { before: 'Call hears the translation', voiced: 'Voiced · Two enemies on the right' }[state];
              if (expected && sub.textContent !== expected) throw new Error(state + ': "' + sub.textContent + '"');
              if (state === 'long') {
                if (!sub.textContent.startsWith('Waiting to be voiced · Two enemies')) throw new Error('long: ' + sub.textContent);
                if (spare.hidden || spare.textContent !== 'Call also hears your own voice' || !window.standInTextVisible(spare)) {
                  throw new Error('The own-voice disclosure is not in view beside a long utterance');
                }
                const bottom = box.getBoundingClientRect().bottom;
                const title = document.getElementById('session-outgoing-speak-title');
                for (const line of [title, sub, spare]) {
                  if (line.getBoundingClientRect().bottom > bottom + 0.5) throw new Error(line.id + ' leaves the box');
                }
              }
            }
            """);
        Assert.Contains("call also hears your own voice", page.TextOf("outgoing-now"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Translated_voice_on_Session_is_never_silent_and_shows_the_saved_value_after_a_refusal(bool accepted)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var drag = Run([Show(app), FocusId(VoiceVolume), TypeIn(VoiceVolume, "0"), CommitValue(VoiceVolume)]);
        var request = JsonNode.Parse(Assert.Single(Intents(drag)))!;
        Assert.Equal("set-outgoing-voice-volume", (string?)request["name"]);
        Assert.Equal("0.01", (string?)request["arguments"]!["value"]);
        Assert.Equal("100", drag.FieldValues[VoiceVolume]);

        var before = app.Sent.Count;
        using (accepted ? null : app.DenyCreatingSettingsFiles())
        {
            app.PageSays(request.ToJsonString());
        }

        var settled = Run([Show(app), FocusId(VoiceVolume), TypeIn(VoiceVolume, "0"), CommitValue(VoiceVolume),
            .. app.Sent.Skip(before).Select(Deliver), Click("nav-outgoing")]);
        Assert.Equal(accepted ? 0.01 : 1.0, app.Settings.Current.OutgoingVoiceVolume);
        Assert.Equal(accepted ? "1" : "100", settled.FieldValues[VoiceVolume]);
        Assert.Equal(accepted ? "1%" : "100%", settled.TextOf(VoiceVolume + "-value"));
        Assert.Equal(accepted ? "1" : "100", settled.FieldValues["outgoing-voice-volume"]);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void A_fractional_Translated_voice_leaves_the_sliders_in_place_and_Cancel_is_a_32_px_target(int width, int height)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.52).IsSaved);
        app.PageLoaded();
        List<PageStep> steps = [.. app.Sent.Select(Deliver), Inspect("52%")];
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.523456).IsSaved);
        app.Settle();
        steps.Add(Show(app));
        steps.Add(Inspect("52.3%"));
        var page = RunAtCssViewport(width, height, [.. steps], """
            let baseline;
            function inspectPage(words) {
              const ids = ['session-outgoing-voice-volume', 'session-original-volume', 'session-monitor-volume', 'session-incoming-voice-volume'];
              const placed = JSON.stringify(ids.map(id => { const box = document.getElementById(id).getBoundingClientRect(); return [box.x, box.y, box.width]; }));
              baseline ??= placed;
              if (placed !== baseline) throw new Error('A slider moved: ' + baseline + ' to ' + placed);
              const value = document.getElementById('session-outgoing-voice-volume-value');
              if (value.textContent !== words || value.scrollWidth > value.clientWidth) throw new Error('Read-out "' + value.textContent + '"');
              const cancel = document.getElementById('cancel').getBoundingClientRect();
              if (cancel.height < 32) throw new Error('Cancel is ' + cancel.height + ' px tall');
            }
            """);
        Assert.Contains("id=\"session-outgoing-voice-volume-value\" title=\"52.3456%\"", page.Dom);
        Assert.Equal("52.3456", page.FieldValues[VoiceVolume]);
    }
}

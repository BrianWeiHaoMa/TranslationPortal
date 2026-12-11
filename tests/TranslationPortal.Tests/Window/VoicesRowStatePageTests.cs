using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Where the Voices view says what became of a sample (G29): its preparing and playing state on the sampled voice's own
/// row, taken from the view's sample alone, moving nothing; and a sample that could not play said in its language's card.
/// </summary>
public sealed class VoicesRowStatePageTests
{
    private const string OpenVoices = "nav-voices";
    private const string SampleEnglishFirst = "sample-voice-en-en-voice-1";
    private const string SampleEnglishSecond = "sample-voice-en-en-voice-2";

    [Fact]
    public void The_row_state_comes_from_the_views_sample_and_nothing_else()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        app.Settle();
        PageStep[] initial = [.. app.Sent.Select(Deliver), Click(OpenVoices)];

        // The click alone shows nothing: the state waits for the view.
        var clicked = Run([.. initial, FocusId(SampleEnglishSecond), Click(SampleEnglishSecond)]);
        Assert.Empty(VoicesPage.SampledControls(clicked));
        var intent = Assert.Single(clicked.Posted, message => (string?)JsonNode.Parse(message)!["type"] == "intent");

        var before = app.Sent.Count;
        app.PageSays(intent);
        app.Settle();
        var preparing = Run([.. initial, FocusId(SampleEnglishSecond), Click(SampleEnglishSecond), .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.Equal([SampleEnglishSecond], VoicesPage.SampledControls(preparing));
        Assert.Equal("preparing", VoicesPage.SampleState(preparing, SampleEnglishSecond).State);
        Assert.Equal(SampleEnglishSecond, preparing.FocusedId);

        app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromSeconds(2), 24_000), 24_000));
        Assert.Equal(("playing", "Playing a sample of en-voice-2 in English in your headphones"),
            VoicesPage.SampleState(LatestPage(app), SampleEnglishSecond));

        // An admitted second sample supersedes the first: the state moves to its row.
        Assert.True(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-1", id: 902)));
        var superseded = LatestPage(app);
        Assert.Equal([SampleEnglishFirst], VoicesPage.SampledControls(superseded));
        Assert.Equal("preparing", VoicesPage.SampleState(superseded, SampleEnglishFirst).State);

        // A page loaded mid-sample shows it on its row.
        app.PageLoaded();
        app.Settle();
        Assert.Equal([SampleEnglishFirst], VoicesPage.SampledControls(LatestPage(app)));

        // The state ends when the sample does.
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        app.Settle();
        Assert.Null(VoicesPage.Voices(app)["sample"]);
        var ended = LatestPage(app);
        Assert.Empty(VoicesPage.SampledControls(ended));
        Assert.Equal(("", "Sample en-voice-1 in English"), VoicesPage.SampleState(ended, SampleEnglishFirst));
    }

    [Fact]
    public void A_refused_request_from_the_page_changes_no_rows_state()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        Assert.True(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-2", id: 901)));
        app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromSeconds(5), 24_000), 24_000));
        PageStep[] shown = [.. app.Sent.Select(Deliver), Click(OpenVoices)];
        var intent = Assert.Single(Run([.. shown, Click(SampleEnglishFirst)]).Posted, message => (string?)JsonNode.Parse(message)!["type"] == "intent");

        // Another engine took effect before the request arrived: it is refused, and the local sample plays on.
        app.PageChoosesEngine(EngineName.Gemini, id: 902);
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        var before = app.Sent.Count;
        app.PageSays(intent);
        app.Settle();
        var answer = app.Sent.Skip(before).Where(message => (string?)JsonNode.Parse(message)!["type"] == "answer").Select(Deliver);

        var refused = Run([.. shown, Click(SampleEnglishFirst), .. answer]);
        Assert.False(refused.IsHidden("voice-sample-refusal"));
        Assert.Equal([SampleEnglishSecond], VoicesPage.SampledControls(refused));
        Assert.Equal("playing", VoicesPage.SampleState(refused, SampleEnglishSecond).State);
    }

    [Fact]
    public void Trying_the_sample_again_by_keyboard_keeps_focus_on_that_voice()
    {
        // Without headphones Sample takes no click, so the refusal comes from an engine that is not ready.
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        PageStep[] shown = [.. app.Sent.Select(Deliver), Click(OpenVoices)];
        var intent = Assert.Single(Run([.. shown, Click(SampleEnglishSecond)]).Posted, message => (string?)JsonNode.Parse(message)!["type"] == "intent");
        var before = app.Sent.Count;
        app.PageSays(intent);
        app.Local.SetReady(true);
        app.Settle();
        PageStep[] restored = [.. shown, Click(SampleEnglishSecond), .. app.Sent.Skip(before).Select(Deliver)];

        var retried = RunAtCssViewport(800, 580, [.. restored, Inspect(new { check = "retry" })], RetryInspection);
        var retry = retried.Posted.Select(text => JsonNode.Parse(text)!).Where(message => (string?)message["type"] == "intent").ToList();
        Assert.Equal(2, retry.Count);
        before = app.Sent.Count;
        app.PageSays(retry[1].ToJsonString());
        app.Settle();
        Assert.NotNull(VoicesPage.Voices(app)["sample"]);

        var playing = RunAtCssViewport(800, 580, [.. restored, Inspect(new { check = "retry" }), .. app.Sent.Skip(before).Select(Deliver)], RetryInspection);
        Assert.True(playing.IsHidden("voice-sample-setback"));
        Assert.Equal("preparing", VoicesPage.SampleState(playing, SampleEnglishSecond).State);
        Assert.Equal(SampleEnglishSecond, playing.FocusedId);
    }

    [Fact]
    public void A_message_the_users_Sample_brought_below_the_pane_is_scrolled_into_it()
    {
        var gemini = new ScriptedEngine(EngineName.Gemini) { VoiceCount = 30 };
        gemini.SetReady(true);
        using var app = new AppRig(gemini: gemini);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        // Without headphones Sample takes no click, so the refusal comes from an engine that is no longer ready.
        gemini.SetReady(false);
        app.Settle();
        const string sampled = "sample-voice-en-en-voice-11";
        PageStep[] shown = [.. app.Sent.Select(Deliver), Click("nav-settings"), Click(OpenVoices)];
        var intent = Assert.Single(Run([.. shown, Click(sampled)]).Posted, message => (string?)JsonNode.Parse(message)!["type"] == "intent");
        var before = app.Sent.Count;
        app.PageSays(intent);
        app.Settle();

        RunAtCssViewport(800, 580, [
            .. shown, Inspect(new { check = "to-bottom", control = sampled }), Click(sampled),
            .. app.Sent.Skip(before).Select(Deliver),
            Inspect(new { check = "revealed", control = sampled }),
        ], RevealInspection);
    }

    [Fact]
    public void A_sample_in_progress_lights_no_row_of_the_engine_that_takes_effect_after_it()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        Assert.True(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-2", id: 901)));
        Assert.Equal([SampleEnglishSecond], VoicesPage.SampledControls(LatestPage(app)));

        app.PageChoosesEngine(EngineName.Gemini, id: 902);
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");

        // Gemini lists a voice of the same name; the sample is the local engine's.
        Assert.NotNull(VoicesPage.Voices(app)["sample"]);
        var page = LatestPage(app);
        Assert.True(page.Has(SampleEnglishSecond));
        Assert.Empty(VoicesPage.SampledControls(page));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void From_Sample_to_its_end_nothing_in_the_view_moves_but_inside_the_sampled_control(int width, int height)
    {
        var gemini = new ScriptedEngine(EngineName.Gemini) { VoiceCount = 30 };
        gemini.SetReady(true);
        using var app = new AppRig(gemini: gemini);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        var loaded = app.Sent.Count;
        Assert.True(VoicesPage.Accepted(VoicesPage.Sample(app, "gemini", "en", "en-voice-3", id: 901)));
        var preparing = Deliver(app.View.ToJsonString());
        app.Steps.EndSynthesize();
        var playing = Deliver(app.View.ToJsonString());
        app.Advance(TimeSpan.FromSeconds(1));
        app.Settle();
        Assert.Null(VoicesPage.Voices(app)["sample"]);
        var ended = Deliver(app.View.ToJsonString());

        const string sampled = "sample-voice-en-en-voice-3";
        RunAtCssViewport(width, height, [
            .. app.Sent.Take(loaded).Select(Deliver), Click("nav-settings"), Click(OpenVoices),
            Inspect(new { check = "remember", sampled }), FocusId(sampled), Click(sampled),
            Inspect(new { check = "same", sampled, state = "" }), preparing,
            Inspect(new { check = "same", sampled, state = "preparing" }), playing,
            Inspect(new { check = "same", sampled, state = "playing" }), ended,
            Inspect(new { check = "same", sampled, state = "" }),
        ], StillInspection);
    }

    [Fact]
    public void A_missing_thing_is_said_by_its_row_and_closing_it_after_a_reload_focuses_that_Sample()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        var loaded = app.Sent.Count;
        Assert.False(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "zh", "zh-voice-2", id: 901)));

        RunAtCssViewport(800, 580, [
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenVoices),
            Inspect(new { check = "remember", sampled = "" }),
            .. app.Sent.Skip(loaded).Select(Deliver),
            // Mandarin's card is not the one open: the message stands above the open card, and closing it focuses Mandarin's choice.
            Inspect(new { check = "placed", panel = "voice-sample-setback", card = "aside", row = "", focus = "voice-language-zh" }),
        ], PlacementInspection);

        // A reloaded page was sent the message and nobody clicked a Sample on it: opening Voices shows Mandarin's card.
        app.PageLoaded();
        app.Settle();
        RunAtCssViewport(1280, 800, [
            Deliver(app.View.ToJsonString()), Click("nav-settings"), Click(OpenVoices),
            Inspect(new { check = "placed", panel = "voice-sample-setback", card = "voices-zh", row = "zh-voice-2", focus = "sample-voice-zh-zh-voice-2" }),
        ], PlacementInspection);
    }

    [Fact]
    public void A_failed_synthesis_is_said_by_its_row_with_the_way_to_try_again()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var loaded = app.Sent.Count;
        Assert.True(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-2", id: 901)));
        app.Steps.FailStep<SynthesizeGiven>(FailureCause.EngineError, "The voice model stopped.");

        var page = RunAtCssViewport(800, 580, [
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenVoices),
            Inspect(new { check = "remember", sampled = "" }),
            .. app.Sent.Skip(loaded).Select(Deliver),
            Inspect(new { check = "placed", panel = "voice-sample-setback", card = "voices-en", row = "en-voice-2", focus = SampleEnglishSecond }),
        ], PlacementInspection);
        Assert.Contains("The voice model stopped.", page.TextOf("voice-sample-setback-items"), StringComparison.Ordinal);
        Assert.Contains("Try the sample again", page.Dom, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stale_engine_answer_is_said_at_the_head_of_its_language_card(bool answerBeforeView)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        app.Settle();
        PageStep[] shown = [.. app.Sent.Select(Deliver), Click(OpenVoices)];
        var intent = Assert.Single(Run([.. shown, Click(SampleEnglishSecond)]).Posted, message => (string?)JsonNode.Parse(message)!["type"] == "intent");

        var before = app.Sent.Count;
        app.PageChoosesEngine(EngineName.Gemini, id: 901);
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        var engineChange = app.Sent.Skip(before).Select(Deliver).ToArray();
        before = app.Sent.Count;
        app.PageSays(intent);
        app.Settle();
        var answer = app.Sent.Skip(before).Select(Deliver).ToArray();
        Assert.Contains(app.Sent.Skip(before), message => message.Contains("is now the selected engine", StringComparison.Ordinal));

        // Gemini lists a voice named en-voice-2, but the refused sample was the local engine's: no row is its own.
        RunAtCssViewport(800, 580, [
            .. shown, Click(SampleEnglishSecond),
            .. answerBeforeView ? answer.Concat(engineChange) : engineChange.Concat(answer),
            Inspect(new { check = "placed", panel = "voice-sample-refusal", card = "voices-en", row = "", focus = SampleEnglishFirst }),
        ], PlacementInspection);
    }

    private static PageRun LatestPage(AppRig app)
    {
        app.Settle();
        return Run([.. app.Sent.Select(Deliver), Click(OpenVoices)]);
    }

    private const string Rectangles = """
        let remembered;
        function rectangles() {
          const pane = document.getElementById('voices-view');
          return new Map([pane, ...pane.querySelectorAll('*')].map((element) => [element, JSON.stringify(element.getBoundingClientRect())]));
        }
        function aboveTheCards() {
          const holder = document.getElementById('voice-sample-messages');
          const messages = [...document.querySelectorAll('.voice-sample-message')].filter(isRenderedVisible);
          return !holder.hidden || messages.some((message) => !message.closest('.voice-language'));
        }
        """;

    private const string StillInspection = Rectangles + """
        function inspectPage({ check, sampled, state }) {
          const control = document.getElementById(sampled);
          if (check === 'remember') {
            remembered = rectangles();
            return;
          }
          const issues = [];
          if ((control.dataset.state ?? '') !== state) issues.push('state ' + control.dataset.state + ' instead of ' + state);
          if (document.activeElement !== control && check === 'same' && state !== '') issues.push('focus left the pressed control');
          const faces = [...control.querySelectorAll('.voice-sample-face')].filter((face) => getComputedStyle(face).visibility === 'visible' && face.getClientRects().length > 0);
          if (faces.length !== 1 || faces[0].dataset.face !== state) issues.push('the visible face is not the ' + (state || 'idle') + ' one');
          for (const [element, box] of rectangles()) {
            const inside = control.contains(element) && element !== control;
            if (!inside && remembered.get(element) !== box) {
              issues.push((element.id || element.className || element.tagName) + ' moved: ' + remembered.get(element) + ' to ' + box);
            }
          }
          if (aboveTheCards()) issues.push('something is shown above the language cards');
          if (issues.length) throw new Error(state + ': ' + issues.join('\n'));
        }
        """;

    private const string RetryInspection = """
        function inspectPage() {
          const retry = document.querySelector('#voice-sample-setback .message-retry');
          if (retry.hidden) throw new Error('Try the sample again is not offered');
          retry.focus();
          retry.click();
        }
        """;

    private const string RevealInspection = """
        function pane() {
          const scroller = document.querySelector('#voices-view > .page');
          const top = scroller.getBoundingClientRect().top + scroller.clientTop;
          return { scroller, top, bottom: top + scroller.clientHeight };
        }
        function inspectPage({ check, control }) {
          const { scroller, top, bottom } = pane();
          const button = document.getElementById(control);
          if (check === 'to-bottom') {
            scroller.scrollTop += button.getBoundingClientRect().bottom - bottom + 2;
            return;
          }
          const message = document.getElementById('voice-sample-setback').getBoundingClientRect();
          const pressed = button.getBoundingClientRect();
          const issues = [];
          if (message.top < top - 1 || message.bottom > bottom + 1) issues.push('the message is outside the pane: ' + JSON.stringify(message));
          if (pressed.top < top - 1 || pressed.bottom > bottom + 1) issues.push('the pressed Sample left the pane');
          if (issues.length) throw new Error(issues.join('\n'));
        }
        """;

    private const string PlacementInspection = Rectangles + """
        function inspectPage({ check, panel, card, row, focus }) {
          if (check === 'remember') {
            remembered = rectangles();
            return;
          }
          const issues = [];
          const message = document.getElementById(panel);
          const section = card === 'aside' ? document.querySelector('.voice-switch-messages') : document.getElementById(card);
          if (!isRenderedVisible(message) || !section.contains(message)) issues.push(panel + ' is not shown in ' + card);
          if (!message.classList.contains('danger') && !message.classList.contains('is-error')) issues.push(panel + ' is not red');
          if (row) {
            const slot = message.parentElement;
            const voiceRow = slot.previousElementSibling;
            if (!voiceRow?.matches('.voice-row') || !voiceRow.textContent.startsWith(row)) issues.push(panel + ' is not by the row of ' + row);
          } else if (card !== 'aside' && (message.parentElement !== section || !message.previousElementSibling?.matches('.card-head'))) {
            issues.push(panel + ' is not at the head of ' + card);
          }
          if (card !== 'aside' && aboveTheCards()) issues.push('something is shown above the language cards');
          if (remembered) {
            // What lay above the message keeps its place; only what holds it may grow.
            const top = message.getBoundingClientRect().top;
            for (const [element, box] of rectangles()) {
              const was = remembered.get(element) && JSON.parse(remembered.get(element));
              const now = JSON.parse(box);
              if (was && was.bottom <= top && !message.contains(element) && !element.contains(message)
                && (was.top !== now.top || was.left !== now.left)) {
                issues.push((element.id || element.className) + ' above the message moved');
              }
            }
          }
          const holder = message.parentElement;
          message.querySelector('.message-close').focus();
          message.querySelector('.message-close').click();
          if (!message.hidden) issues.push(panel + ' did not close');
          if (holder.matches('.voice-sample-message-slot') && holder.isConnected) issues.push('the closed message leaves its slot in the list');
          if (document.activeElement?.id !== focus) issues.push('closing focused ' + (document.activeElement?.id || document.activeElement?.tagName) + ', not ' + focus);
          if (issues.length) throw new Error(issues.join('\n'));
        }
        """;
}

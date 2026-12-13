using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// An entry's delay opens where its seconds went (G18's delay, taken apart): a button only once voicing starts, keeping
/// the delay text's footprint so no row reflows; a popover listing each step's time, Translating only when translated
/// (G17), the wait when it rounds above zero, and one hint for the largest share, told by the stamped engine and where
/// the local models served it; Escape, a click elsewhere, a Copy menu and any arriving entry close it, the last before
/// the entry is acknowledged (G18); focus stays on the delay through its own revisions; and the pinned strip's copy of
/// a row holds no focusable delay. Through the page's files in headless Edge.
/// </summary>
public sealed class TranscriptDelayPageTests
{
    private static readonly StepTimes LocalOnCard = new(Ms(400), Ms(1300), Ms(300), Ms(200), LocalModelsHardware.GraphicsCard);

    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(800, 580, false)]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, true)]
    public void Only_rows_whose_voicing_started_get_a_delay_button_and_it_takes_no_more_room_than_the_delay_text(int width, int height, bool dock)
    {
        TranscriptEntry[] entries =
        [
            Entry(1, UtteranceOutcome.CutShort, Ms(123_400), LocalOnCard),
            Entry(2, UtteranceOutcome.CutShort, Ms(123_400), null),
            Entry(3, null, Ms(1_200), LocalOnCard),
            Entry(4, UtteranceOutcome.Voiced, Ms(1_200), LocalOnCard),
            Entry(5, UtteranceOutcome.Heard, null, null) with { Direction = Direction.Incoming, TranslatedText = null },
            Entry(6, UtteranceOutcome.Failed, null, null) with { Failure = new StepFailure(FailureCause.EngineError, "The engine stopped with an error.") },
            Entry(7, UtteranceOutcome.NotVoiced, null, null),
        ];
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            .. entries.Select(entry => Deliver(WindowMessages.Entry(entry))),
            Inspect(new { fit = true }),
            NoHorizontalOverflow(),
        ], Inspection);
    }

    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(800, 580, true)]
    public void Clicking_a_delay_shows_each_steps_seconds_and_the_hint_for_where_most_of_it_went(int width, int height, bool dock)
    {
        TranscriptEntry[] entries =
        [
            Entry(1, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.ProcessorAfterCardFailed)),
            Entry(2, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), null)) with { Engine = EngineName.Gemini },
            Entry(3, UtteranceOutcome.Voiced, Ms(2_200), LocalOnCard),
            Entry(4, UtteranceOutcome.Voiced, Ms(4_000), new(Ms(400), Ms(800), Ms(300), Ms(2_500), LocalModelsHardware.GraphicsCard)),
            Entry(5, UtteranceOutcome.Voiced, Ms(740), new(Ms(400), null, Ms(300), Ms(40), LocalModelsHardware.GraphicsCard)) with { TranslatedText = null },
            Entry(6, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.ProcessorWithoutCard)),
            Entry(7, UtteranceOutcome.Voiced, Ms(1_500), new(Ms(200), null, Ms(1_100), Ms(200), LocalModelsHardware.ProcessorWithoutCard)) with { TranslatedText = null },
        ];
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            .. entries.Select(entry => Deliver(WindowMessages.Entry(entry))),
            PointerClick("#entry-1-delay-button"),
            Inspect(new { open = 1, list = "Recognizing 0.4 s · Translating 1.6 s · Voicing 0.3 s", waited = "Waited 0.3 s", hint = "Engines offers Try card on next load" }),
            PointerClick("#entry-2-delay-button"),
            Inspect(new { open = 2, hint = "Google" }),
            PointerClick("#entry-3-delay-button"),
            Inspect(new { open = 3, list = "Recognizing 0.4 s · Translating 1.3 s · Voicing 0.3 s", waited = "Waited 0.2 s", hint = "shorter conversation memory" }),
            PointerClick("#entry-4-delay-button"),
            Inspect(new { open = 4, hint = "shorter turns" }),
            PointerClick("#entry-5-delay-button"),
            Inspect(new { open = 5, list = "Recognizing 0.4 s · Voicing 0.3 s", noWaited = true, hint = "recognized and voiced sooner" }),
            PointerClick("#entry-6-delay-button"),
            Inspect(new { open = 6, hint = "no supported graphics card" }),
            // Voicing runs on the processor with any hardware: no graphics card hint when it took most of the time.
            PointerClick("#entry-7-delay-button"),
            Inspect(new { open = 7, hint = "recognized and voiced sooner" }),
        ], Inspection);
    }

    [Fact]
    public void Enter_and_space_open_it_and_escape_a_click_elsewhere_and_a_copy_menu_close_it()
    {
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            Deliver(WindowMessages.Entry(Entry(1, UtteranceOutcome.Voiced, Ms(2_200), LocalOnCard))),
            Deliver(WindowMessages.Entry(Entry(2, UtteranceOutcome.Voiced, Ms(2_200), LocalOnCard))),
            FocusId("entry-1-delay-button"),
            PressKey("entry-1-delay-button", "Enter"),
            Inspect(new { described = 1 }),
            Inspect(new { open = 1, expanded = "true" }),
            PressKey("entry-1-delay-button", "Escape"),
            Inspect(new { closed = 1, focused = "entry-1-delay-button", expanded = "false" }),
            PressKey("entry-1-delay-button", " "),
            Inspect(new { open = 1 }),
            PointerClick("#entry-2-translated"),
            Inspect(new { closed = 1 }),
            PointerClick("#entry-1-delay-button"),
            Inspect(new { open = 1 }),
            Click("entry-1-copy"),
            Inspect(new { closed = 1, copyMenuOpen = "entry-1-copy-menu" }),
        ], Inspection);
        Assert.Equal("entry-1-copy-both", page.FocusedId);
    }

    [Fact]
    public void An_arriving_revision_closes_it_before_acknowledgment_while_the_delay_keeps_focus_through_its_own()
    {
        var voicing = Entry(1, null, Ms(1_200), LocalOnCard) with { Revision = 5 };
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            Deliver(WindowMessages.Entry(voicing)),
            Inspect(new { watchAcknowledgments = true }),
            FocusId("entry-1-delay-button"),
            PressKey("entry-1-delay-button", "Enter"),
            Inspect(new { open = 1 }),
            Deliver(WindowMessages.Entry(voicing with { Revision = 6, Outcome = UtteranceOutcome.Voiced })),
            Inspect(new { closed = 1, focused = "entry-1-delay-button" }),
            PressKey("entry-1-delay-button", "Enter"),
            Inspect(new { open = 1 }),
            Deliver(WindowMessages.Entry(Entry(2, null, null, null) with { Revision = 3, TranslatedText = "Watch the left" })),
            Inspect(new { closed = 1, focused = "entry-1-delay-button", noneOpenAtAcknowledgment = true }),
        ], Inspection);
        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(2, 3)], "The arriving text was covered when acknowledged.");
    }

    [Theory]
    [InlineData(false, 1280, 800)]
    [InlineData(true, 800, 580)]
    public void The_pinned_strips_copy_of_a_row_being_voiced_holds_no_focusable_delay(bool dock, int width, int height)
    {
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Entry(number, UtteranceOutcome.Voiced, Ms(900), LocalOnCard)))),
            .. dock ? [Click("nav-audio-devices")] : Array.Empty<PageStep>(),
            Deliver(WindowMessages.Entry(Entry(17, null, null, null) with { Revision = 1, RecognizedText = null, TranslatedText = null })),
            Inspect(new { scrollTop = true }),
            Deliver(WindowMessages.Entry(Entry(17, null, null, null) with { Revision = 3 })),
            Deliver(WindowMessages.Entry(Entry(17, null, Ms(1_100), LocalOnCard) with { Revision = 4 })),
            Inspect(new { pinned = 17 }),
        ], Inspection);
    }

    private const string Inspection = """
        function fail(message) { throw new Error(message); }
        function popoverOf(number) { return document.getElementById('entry-' + number + '-delay-steps'); }
        function inspectPage(step) {
          if (step.fit) {
            for (const row of document.querySelectorAll('#transcript .entry')) {
              const number = Number(row.dataset.number);
              const button = row.querySelector('button.delay');
              if ([1, 3, 4].includes(number) !== Boolean(button)) fail(row.id + (button ? ' has' : ' lacks') + ' a delay button');
              if ([5, 6, 7].includes(number) && row.querySelector('.delay')) fail(row.id + ' shows a delay');
              const status = row.querySelector('.entry-status');
              const texts = row.querySelector('.entry-texts').getBoundingClientRect();
              if (status.scrollWidth > status.clientWidth + 0.5) fail(row.id + ': its status overflows');
              if (status.getBoundingClientRect().height > 22.5 && getComputedStyle(row.querySelector('.entry-meta')).display === 'contents') fail(row.id + ': its status wraps');
              if (getComputedStyle(row.querySelector('.entry-meta')).display === 'contents' && status.getBoundingClientRect().right > texts.left + 0.5) fail(row.id + ': its status reaches into the texts');
            }
            // The same cut-short entry with the button and with the plain text: the same texts, the same delay width.
            const [withButton, withText] = [1, 2].map(n => document.getElementById('entry-' + n));
            for (const part of ['.entry-texts', '.delay', '.entry-status']) {
              const a = withButton.querySelector(part).getBoundingClientRect();
              const b = withText.querySelector(part).getBoundingClientRect();
              if (Math.abs(a.left - b.left) > 0.5 || Math.abs(a.width - b.width) > 0.5 || Math.abs(a.height - b.height) > 0.5) {
                fail(part + ' differs with the button: ' + [a.left, a.width, a.height] + ' against ' + [b.left, b.width, b.height]);
              }
            }
            const button = withButton.querySelector('button.delay');
            if (!/123\.4 s delay/.test(button.textContent) && button.querySelector('.delay-words').textContent !== '123.4 s delay') fail('The button is not named by its delay');
          }
          if (step.open) {
            const popover = popoverOf(step.open);
            if (!popover || popover.hidden) fail('The popover of entry ' + step.open + ' is not open');
            const open = [...document.querySelectorAll('.delay-popover, .chip-menu, .info-popover')].filter(each => !each.hidden);
            if (open.length !== 1) fail(open.length + ' popovers are open');
            const box = popover.getBoundingClientRect();
            if (box.left < 0 || box.top < 0 || box.right > innerWidth || box.bottom > innerHeight) fail('The popover leaves the window: ' + JSON.stringify(box));
            const text = popover.textContent;
            if (step.list && document.getElementById(popover.id + '-list').textContent !== step.list) fail('The steps read "' + document.getElementById(popover.id + '-list').textContent + '"');
            if (step.waited && !text.includes(step.waited)) fail('No "' + step.waited + '" in "' + text + '"');
            if (step.noWaited && document.getElementById(popover.id + '-waited')) fail('A wait under 0.05 s is shown');
            if (step.hint && !document.getElementById(popover.id + '-hint').textContent.includes(step.hint)) fail('The hint reads "' + document.getElementById(popover.id + '-hint').textContent + '"');
            if (step.list && !step.list.includes('Translating') && text.includes('Translating')) fail('Translating is listed for an untranslated entry');
          }
          if (step.watchAcknowledgments) {
            // Records any delay popover still open as an entry is acknowledged: it must close before (G18).
            const webview = window.chrome.webview;
            const post = webview.postMessage;
            window.openAtAcknowledgment = [];
            webview.postMessage = (message) => {
              if (message?.type === 'acknowledged' && document.querySelector('.delay-popover:not([hidden])')) {
                window.openAtAcknowledgment.push(message.number + '/' + message.revision);
              }
              return post.call(webview, message);
            };
          }
          if (step.noneOpenAtAcknowledgment && window.openAtAcknowledgment.length > 0) fail('A delay popover was open as ' + window.openAtAcknowledgment + ' was acknowledged');
          if (step.described) {
            // Focus stays on the button, so its description carries the steps even before the popover opens.
            const button = document.getElementById('entry-' + step.described + '-delay-button');
            const description = document.getElementById(button.getAttribute('aria-describedby'));
            if (!description || !description.textContent.includes('Recognizing 0.4 s · Translating 1.3 s · Voicing 0.3 s')) fail('The delay is not described by its steps');
          }
          if (step.closed && !popoverOf(step.closed).hidden) fail('The popover of entry ' + step.closed + ' is still open');
          if (step.expanded && document.getElementById('entry-1-delay-button').getAttribute('aria-expanded') !== step.expanded) fail('aria-expanded is not ' + step.expanded);
          if (step.focused && document.activeElement?.id !== step.focused) fail('Focus is on ' + (document.activeElement?.id || document.activeElement?.tagName) + ', not ' + step.focused);
          if (step.copyMenuOpen && document.getElementById(step.copyMenuOpen).hidden) fail('The Copy menu did not open');
          if (step.scrollTop) {
            const list = document.getElementById('transcript');
            list.scrollTop = 0;
            list.dispatchEvent(new Event('scroll'));
          }
          if (step.pinned) {
            const strip = document.getElementById('transcript-pinned');
            if (strip.hidden) fail('The strip is not shown');
            const copied = strip.querySelector('button.delay');
            if (!copied) fail('The strip shows no delay');
            if (!copied.closest('[inert]')) fail('The strip\'s delay can take focus');
            for (const each of strip.querySelectorAll('[aria-hidden="true"] :is(button, a, input, [tabindex])')) {
              if (!each.closest('[inert]') && each.tabIndex >= 0) fail(each.className + ' is focusable inside the strip\'s hidden copy');
            }
            if (!document.getElementById('entry-' + step.pinned + '-delay-button')) fail('The list row lost its delay button');
          }
        }
        """;

    [Fact]
    public void A_providers_hint_names_that_provider_and_its_maker_from_its_description()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        var provider = new StepTimes(Ms(400), Ms(1_600), Ms(300), Ms(300), null);
        var gemini = WindowMessages.Entry(Entry(1, UtteranceOutcome.Voiced, Ms(2_600), provider) with { Engine = EngineName.Gemini });
        var stamped = JsonNode.Parse(WindowMessages.Entry(Entry(2, UtteranceOutcome.Voiced, Ms(2_600), provider)))!.AsObject();
        // An entry made by a provider of the stand-in catalogue, stamped with its stored name as the host stamps one.
        stamped["engine"] = StandInEngineCatalogue.Providers[0].Name;
        var local = WindowMessages.Entry(Entry(3, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.GraphicsCard)));

        string Hint(string view, string entry, int number) => OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(view), Deliver(entry)], "", page =>
        {
            page.ClickId($"entry-{number}-delay-button");
            return page.TextOf($"entry-{number}-delay-steps-hint");
        });

        Assert.Equal("Google's service and your network set how long Gemini's steps take.", Hint(app.View.ToJsonString(), gemini, 1));
        Assert.Equal("Aurora's service and your network set how long Aurora's steps take.",
            Hint(StandInEngineCatalogue.WithCatalogue(app.View.ToJsonString()), stamped.ToJsonString(), 2));
        Assert.Equal("A shorter conversation memory can make translating faster.", Hint(app.View.ToJsonString(), local, 3));
    }

    // G2: Processor only is "the models ran on the processor by your choice", true whether or not the entry was translated
    // (G17); a card that could not be used leads to Try card on next load. Each hint is told from the entry's own steps,
    // so neither a later load's placement nor a reloaded page rewords an earlier entry.
    [Fact]
    public void Where_the_models_ran_is_told_from_each_entrys_own_steps_and_later_loads_reword_none()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        TranscriptEntry[] entries =
        [
            Entry(1, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.ProcessorByChoice)),
            Entry(2, UtteranceOutcome.Voiced, Ms(1_000), new(Ms(600), null, Ms(300), Ms(100), LocalModelsHardware.ProcessorByChoice))
                with { TranslatedText = null, TranslatedLanguage = Language.Japanese },
            Entry(3, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.ProcessorAfterCardFailed)),
            Entry(4, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(1_600), Ms(400), Ms(300), Ms(300), LocalModelsHardware.ProcessorWithoutCard)),
            Entry(5, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.GraphicsCard)),
        ];
        // A later load on the card, as the host says it, and an entry it served.
        var laterLoad = JsonNode.Parse(WindowMessages.LocalModels(new LocalModelsState(true, true, 100, null, null), removing: false, 100,
            LocalModelsHardware.GraphicsCard))!.AsObject();
        laterLoad["compute"] = new JsonObject
        {
            ["preference"] = "automatic",
            ["lastLoad"] = "graphics-card",
            ["canRetryCard"] = false,
            ["retryArmed"] = false,
            ["reloadPending"] = false,
        };
        var later = Entry(6, UtteranceOutcome.Voiced, Ms(2_600), new(Ms(400), Ms(1_600), Ms(300), Ms(300), LocalModelsHardware.GraphicsCard));
        string[] Hints(PageStep[] steps) => OperateAtCssViewport(1280, 800, steps, "", page =>
            Enumerable.Range(1, 5).Select(number =>
            {
                page.ClickId($"entry-{number}-delay-button");
                var hint = page.TextOf($"entry-{number}-delay-steps-hint");
                page.Key("Escape", 0x1B);
                return hint;
            }).ToArray());

        PageStep[] first = [.. app.Sent.Select(Deliver), .. entries.Select(entry => Deliver(WindowMessages.Entry(entry)))];
        var before = Hints(first);
        var after = Hints([.. first, Deliver(laterLoad.ToJsonString()), Deliver(WindowMessages.Entry(later))]);
        // A reloaded page is sent every entry again, after the latest state.
        var reloaded = Hints([.. app.Sent.Select(Deliver), Deliver(laterLoad.ToJsonString()),
            .. entries.Append(later).Select(entry => Deliver(WindowMessages.Entry(entry)))]);

        Assert.Equal(
        [
            "The models ran on the processor by your choice.",
            "The models ran on the processor by your choice.",
            "The models ran on the processor because the graphics card could not be used. After such a fallback, Engines offers Try card on next load.",
            "The models ran on the processor, as no supported graphics card was found, which is slower.",
            "A shorter conversation memory can make translating faster.",
        ], before);
        Assert.Equal(before, after);
        Assert.Equal(before, reloaded);
    }

    private static TranscriptEntry Entry(int number, UtteranceOutcome? outcome, TimeSpan? delay, StepTimes? steps) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", outcome, null, delay,
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local, Steps: steps);

    private static PageStep[] ReadySession()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}

using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Copy menus name languages (G18, G16): an entry's offers Both lines and each of its texts by the language its
/// utterance was stamped with, so an incoming entry's translation is the user's language; the transcript's offers the
/// whole run, every language the run holds (the governing profiles' first), and the run as shown. Plain choices carry no
/// label. The menus answer the keyboard, and an arriving entry closes an open one before it is acknowledged, focus
/// returning to the Copy that opened it. Through the page's files in headless Edge, the composed app supplying the view.
/// </summary>
public sealed class TranscriptCopyMenuPageTests
{
    private static readonly TranscriptEntry Outgoing = new(1, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right",
        UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(1234), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

    private static readonly TranscriptEntry Incoming = new(2, 4, Direction.Incoming, "Nice, let's push now", "いいね、今行こう",
        UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(2200), RecognizedLanguage: Language.English, TranslatedLanguage: Language.Japanese);

    private static readonly TranscriptEntry Failed = new(3, 3, Direction.Outgoing, "もう一回言って", null, UtteranceOutcome.Failed,
        new StepFailure(FailureCause.EngineError, "The local engine stopped while translating."),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

    private static readonly TranscriptEntry Recognizing = new(4, 1, Direction.Outgoing, null, null, null, null,
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

    private static readonly TranscriptEntry Heard = new(5, 2, Direction.Incoming, "Where did Wraith go?", null, UtteranceOutcome.Heard, null,
        RecognizedLanguage: Language.English, TranslatedLanguage: Language.Japanese);

    [Fact]
    public void An_incoming_entry_and_a_mixed_run_copy_each_language_by_its_stamp_without_labels()
    {
        TranscriptEntry[] run = [Outgoing, Incoming, Failed, Recognizing, Heard];
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. run.Select(entry => Deliver(WindowMessages.Entry(entry))),
            Click("entry-2-copy"),
            Inspect(new { menu = "entry-2-copy-menu", items = new[] {
                new[] { "entry-2-copy-both", "Both lines", "Nice, let's push now · いいね、今行こう" },
                ["entry-2-copy-ja", "Japanese", "いいね、今行こう"],
                ["entry-2-copy-en", "English", "Nice, let's push now"] } }),
            Click("entry-2-copy-ja"),
            Click("entry-3-copy"),
            Inspect(new { menu = "entry-3-copy-menu", items = new[] {
                new[] { "entry-3-copy-both", "Both lines", "もう一回言って · The local engine stopped while translating." },
                ["entry-3-copy-ja", "Japanese", "もう一回言って"] } }),
            Click("entry-3-copy-both"),
            // One text: Copy copies it at once and offers no menu.
            Inspect(new { direct = "entry-5-copy", previews = new[] { "entry-2-copy-ja", "ja", "entry-2-copy-en", "en" } }),
            Click("entry-5-copy"),
            Click("copy-transcript"),
            Inspect(new { menu = "copy-transcript-menu", items = new[] {
                new[] { "copy-transcript-whole", "Whole run", "Both languages, 4 entries" },
                ["copy-transcript-only-ja", "Japanese only", "One line per entry"],
                ["copy-transcript-only-en", "English only", "One line per entry"],
                ["copy-transcript-as-shown", "As shown", "With direction, outcome and delay"] } }),
            Click("copy-transcript-only-ja"),
            Click("copy-transcript"),
            Click("copy-transcript-only-en"),
            Click("copy-transcript"),
            Click("copy-transcript-whole"),
        ], InspectMenu);

        Assert.Equal(
            [
                "いいね、今行こう",
                "もう一回言って\nThe local engine stopped while translating.",
                "Where did Wraith go?",
                "右に敵が二人いる\nいいね、今行こう\nもう一回言って",
                "Two enemies on the right\nNice, let's push now\nWhere did Wraith go?",
                "右に敵が二人いる\nTwo enemies on the right\n\nNice, let's push now\nいいね、今行こう\n\n"
                    + "もう一回言って\nThe local engine stopped while translating.\n\nWhere did Wraith go?",
            ],
            page.Clipboard);
    }

    [Fact]
    public void A_separate_incoming_profile_and_an_earlier_profiles_language_each_get_their_own_choice_in_profile_order()
    {
        // Outgoing Japanese to English; Incoming under its own profile, English to Mandarin; an entry from an earlier
        // English-to-Japanese profile, before the selection changed.
        var mandarin = Incoming with { Number = 6, TranslatedText = "不错，我们现在推进", TranslatedLanguage = Language.MandarinChinese };
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(separateIncoming: true),
            Deliver(WindowMessages.Entry(Incoming)),
            Deliver(WindowMessages.Entry(Outgoing)),
            Deliver(WindowMessages.Entry(mandarin)),
            Click("copy-transcript"),
            Inspect(new { menu = "copy-transcript-menu", items = new[] {
                new[] { "copy-transcript-whole", "Whole run", "Every language, 3 entries" },
                ["copy-transcript-only-ja", "Japanese only", "One line per entry"],
                ["copy-transcript-only-en", "English only", "One line per entry"],
                ["copy-transcript-only-zh", "Mandarin Chinese only", "One line per entry"],
                ["copy-transcript-as-shown", "As shown", "With direction, outcome and delay"] } }),
            Click("copy-transcript-only-zh"),
            Click("entry-6-copy"),
            Inspect(new { menu = "entry-6-copy-menu", items = new[] {
                new[] { "entry-6-copy-both", "Both lines", "Nice, let's push now · 不错，我们现在推进" },
                ["entry-6-copy-en", "English", "Nice, let's push now"],
                ["entry-6-copy-zh", "Mandarin Chinese", "不错，我们现在推进"] } }),
            Click("entry-6-copy-zh"),
            Click("copy-transcript"),
            Click("copy-transcript-only-en"),
        ], InspectMenu);

        Assert.Equal(["不错，我们现在推进", "不错，我们现在推进", "Two enemies on the right\nNice, let's push now\nNice, let's push now"], page.Clipboard);
    }

    [Fact]
    public void The_menus_answer_the_keyboard_and_escape_returns_to_copy()
    {
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            Deliver(WindowMessages.Entry(Outgoing)),
            PressKey("entry-1-copy", "Enter"),
            Inspect(new { focused = "entry-1-copy-both", expanded = "entry-1-copy" }),
            PressKey("entry-1-copy-both", "ArrowDown"),
            Inspect(new { focused = "entry-1-copy-ja" }),
            PressKey("entry-1-copy-ja", "End"),
            Inspect(new { focused = "entry-1-copy-en" }),
            PressKey("entry-1-copy-en", "Escape"),
            Inspect(new { focused = "entry-1-copy", closed = "entry-1-copy-menu" }),
            PressKey("copy-transcript", "Enter"),
            Inspect(new { focused = "copy-transcript-whole", expanded = "copy-transcript" }),
            PressKey("copy-transcript-whole", "ArrowUp"),
            Inspect(new { focused = "copy-transcript-as-shown" }),
            PressKey("copy-transcript-as-shown", "Enter"),
            Inspect(new { focused = "copy-transcript", closed = "copy-transcript-menu" }),
        ], InspectMenu);

        Assert.Equal(["Outgoing\nRecognized: 右に敵が二人いる\nTranslated: Two enemies on the right\nVoiced · 1.2 s delay"], page.Clipboard);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_arriving_entry_closes_an_open_menu_over_its_row_before_its_text_is_acknowledged_and_focus_stays_on_copy(bool dock)
    {
        var second = Outgoing with { Number = 2, Revision = 3, Outcome = null, Delay = null, RecognizedText = "左の建物に入った", TranslatedText = "She went into the building on the left" };
        // On Session the menu opens below its Copy, over the rows; in the dock, short of room below, it opens above the
        // row and covers none of the arriving text, so it stays open there.
        object Answered() => dock
            ? new { focused = "entry-1-copy-both", expanded = "entry-1-copy" }
            : new { focused = "entry-1-copy", closed = "entry-1-copy-menu" };
        PageStep[] Reopen() => dock ? [] : [PressKey("entry-1-copy", "Enter"), Inspect(new { focused = "entry-1-copy-both", expanded = "entry-1-copy" })];
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            // An entry still being recognized keeps the dock open while the others reach their outcomes.
            Deliver(WindowMessages.Entry(Recognizing with { Number = 9 })),
            Deliver(WindowMessages.Entry(Outgoing with { Revision = 3, Outcome = null, Delay = null })),
            InstallPageTimers(),
            PressKey("entry-1-copy", "Enter"),
            Inspect(new { focused = "entry-1-copy-both", expanded = "entry-1-copy" }),
            // A revision of the menu's own entry.
            Deliver(WindowMessages.Entry(Outgoing)),
            Inspect(Answered()),
            .. Reopen(),
            // Another entry's text to be voiced, in the row below the menu's.
            Deliver(WindowMessages.Entry(second)),
            Inspect(Answered()),
            .. dock ? Array.Empty<PageStep>() : [PressKey("entry-1-copy", "Enter")],
            PressKey("entry-1-copy-en", "Enter"),
            Inspect(new { id = "entry-1-copy", label = "Copied" }),
        ], InspectMenu + TranscriptCopyPageTests.InspectLabel.Replace("function inspectPage", "function inspectLabel", StringComparison.Ordinal));

        var acknowledged = page.AcknowledgmentIndex(second.Number, second.Revision);
        Assert.True(page.TranslationVisibleWhenPosted[acknowledged]);
        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(Outgoing.Number, Outgoing.Revision)]);
        Assert.Equal([Outgoing.TranslatedText!], page.Clipboard);
    }

    [Fact]
    public void A_menu_over_the_pinned_strip_closes_before_the_text_there_is_acknowledged()
    {
        var earlier = Enumerable.Range(1, 16)
            .Select(number => Deliver(WindowMessages.Entry(Outgoing with { Number = number, TranslatedText = "This is utterance number " + number })))
            .ToArray();
        var arriving = Outgoing with { Number = 17, Revision = 2, Outcome = null, Delay = null };
        var page = RunAtCssViewport(800, 580, [
            .. ReadySession(), .. earlier,
            // The reader holds the list with entry 5's Copy low in it; an entry being recognized then shows in the strip.
            Inspect(new { holdWithCopyLow = "entry-5-copy" }),
            Deliver(WindowMessages.Entry(Recognizing with { Number = 17 })),
            PointerClick("#entry-5-copy"),
            Inspect(new { menuOverStrip = "entry-5-copy-menu" }),
            // Its translation, to be voiced, arrives in the strip: the menu over it closes before the acknowledgment.
            Deliver(WindowMessages.Entry(arriving)),
        ], InspectMenu);

        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(17, 2)]);
        Assert.True(page.IsHidden("entry-5-copy-menu"));
    }

    private static PageStep[] ReadySession(bool separateIncoming = false)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        if (separateIncoming)
        {
            var mandarin = app.Settings.CreateProfile("Work calls – Mandarin", Language.MandarinChinese, Language.English, "Work calls.");
            Assert.True(app.Settings.SelectIncomingProfile(mandarin.ProfileId!).IsSaved);
        }

        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private const string InspectMenu = """
        function inspectPage(step) {
          const { menu, items, direct, previews, focused, expanded, closed, id, holdWithCopyLow, menuOverStrip } = step;
          if (holdWithCopyLow) {
            // The reader's own scroll, then the event the browser sends after it.
            const list = document.getElementById('transcript');
            const copy = document.getElementById(holdWithCopyLow).getBoundingClientRect();
            list.scrollTop += copy.bottom - (list.getBoundingClientRect().top + list.clientHeight * 0.75);
            list.dispatchEvent(new Event('scroll'));
            return;
          }
          if (menuOverStrip) {
            const panel = document.getElementById(menuOverStrip);
            const strip = document.getElementById('transcript-pinned');
            const a = panel.getBoundingClientRect();
            const b = strip.getBoundingClientRect();
            if (panel.hidden || strip.hidden || a.bottom <= b.top || a.top >= b.bottom || a.right <= b.left || a.left >= b.right)
              throw new Error('#' + menuOverStrip + ' does not lie over the strip: ' + JSON.stringify([a, b]));
            return;
          }
          for (let i = 0; previews && i < previews.length; i += 2) {
            const preview = document.getElementById(previews[i])?.querySelector('.end');
            if (preview?.lang !== previews[i + 1]) throw new Error('#' + previews[i] + ' previews in ' + preview?.lang + ', not ' + previews[i + 1]);
          }
          if (id) return inspectLabel(step);
          if (menu) {
            const panel = document.getElementById(menu);
            if (panel.hidden) throw new Error('#' + menu + ' is not open');
            const shown = [...panel.querySelectorAll('[role="menuitem"]')].map(item =>
              [item.id, item.querySelector('.menu-item-name').textContent, item.querySelector('.end').textContent]);
            if (JSON.stringify(shown) !== JSON.stringify(items)) throw new Error('#' + menu + ' offers ' + JSON.stringify(shown));
            const box = panel.getBoundingClientRect();
            if (box.left < 0 || box.right > innerWidth || box.top < 0 || box.bottom > innerHeight) throw new Error('#' + menu + ' leaves the window');
            for (const item of panel.querySelectorAll('[role="menuitem"]')) {
              if (item.scrollWidth > item.clientWidth + 0.5) throw new Error(item.id + ' overflows its menu');
            }
          }
          if (direct) {
            const button = document.getElementById(direct);
            if (button.hasAttribute('aria-haspopup')) throw new Error('#' + direct + ' says it opens a menu');
          }
          if (focused && document.activeElement?.id !== focused) throw new Error('Focus is on #' + document.activeElement?.id + ', not #' + focused);
          if (expanded) {
            const button = document.getElementById(expanded);
            if (button.getAttribute('aria-haspopup') !== 'menu' || button.getAttribute('aria-expanded') !== 'true') throw new Error('#' + expanded + ' does not say its menu is open');
          }
          if (closed && !document.getElementById(closed).hidden) throw new Error('#' + closed + ' is still open');
        }
        """;
}

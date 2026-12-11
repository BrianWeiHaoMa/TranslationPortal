using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// An entry that leaves the transcript (G18), an utterance with no words (G19) or one a cancel discarded before any
/// (G12), leaves the page only when the host says so (Composition Window): gone from the list, from Copy, and from a page
/// loaded again, with the reader's place unmoved; and the Outgoing card says "No speech heard" while the view says so.
/// Through the page's files in headless Edge, the composed app supplying the messages.
/// </summary>
public sealed class NoWordsTranscriptPageTests
{
    private const string Card = "capture-style-status";
    private const string SpareLine = "session-outgoing-push-to-talk";
    private const string NoSpeech = "No speech heard";

    [Fact]
    public void A_hold_with_no_words_leaves_no_row_nothing_to_copy_and_nothing_on_a_page_loaded_again()
    {
        using var app = Translating();
        Speak(app, "一番", "First");
        var beforeHold = app.Sent.Count;
        app.Hold();
        app.Steps.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        app.Settle();
        Assert.Equal([2], app.WithdrawnSent);

        PageStep[] copyWhole = [Click("copy-transcript"), Click("copy-transcript-whole")];
        var before = Run([.. app.Sent.Take(beforeHold).Select(Deliver), .. copyWhole]);
        var after = Run([.. app.Sent.Select(Deliver), .. copyWhole]);
        Assert.Equal([1], after.RowNumbers());
        Assert.Equal(before.Clipboard, after.Clipboard);
        Assert.Contains(NoSpeech, after.TextOf(Card), StringComparison.Ordinal);

        var reloadedFrom = app.Sent.Count;
        app.PageFails();
        app.PageLoaded();
        app.Settle();
        var reloaded = Run([.. app.Sent.Skip(reloadedFrom).Select(Deliver)]);
        Assert.Equal([1], reloaded.RowNumbers());
        Assert.Contains(NoSpeech, reloaded.TextOf(Card), StringComparison.Ordinal);
    }

    [Fact]
    public void The_page_removes_a_row_only_when_the_host_says_it_left_and_acknowledges_nothing_for_it()
    {
        using var app = Translating();
        app.Hold();
        app.Steps.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        app.Settle();
        var withdrawal = app.Sent.ToList().FindIndex(text => JsonNode.Parse(text)!["type"]!.GetValue<string>() == TranscriptWithdrawalMessages.WithdrawnType);
        Assert.True(withdrawal > 0);

        var held = Run([.. app.Sent.Take(withdrawal).Select(Deliver)]);
        Assert.Equal([1], held.RowNumbers());

        var page = Run([.. app.Sent.Select(Deliver)]);
        Assert.Empty(page.RowNumbers());
        Assert.Equal(held.Posted.Count, page.Posted.Count(text => !text.Contains("\"type\":\"intent\"", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_runs_only_entry_leaving_brings_back_the_empty_transcript_with_its_start_button(int width, int height)
    {
        using var app = Translating();
        var fresh = RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver)]);
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True((bool)app.PageAsks(900, Intent.CancelName)["accepted"]!);
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        Assert.Equal([1], app.WithdrawnSent);

        var page = RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver)]);
        Assert.Empty(page.RowNumbers());
        Assert.True(page.IsShown("transcript-empty"));
        Assert.True(page.IsHidden("transcript"));
        Assert.True(page.IsDisabled("copy-transcript"));
        // The empty state as the run first showed it in this mode, its start buttons included.
        string[] empty = ["transcript-empty-title", "transcript-empty-hint", "start-call", "start-headphone-test", "incoming-key-line"];
        Assert.Equal(empty.Select(fresh.IsShown), empty.Select(page.IsShown));
        Assert.True(page.IsShown("transcript-empty-title"));
        Assert.DoesNotContain(NoSpeech, page.TextOf(Card), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void A_reader_held_at_an_older_entry_keeps_their_place_and_the_strip_never_shows_what_left(int width, int height)
    {
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            Inspect(new { scrollTo = 300 }),
            Deliver(WindowMessages.Entry(Capturing(17))),
            Inspect(new { held = true, strip = 17 }),
            Deliver(TranscriptWithdrawalMessages.Withdrawn(17)),
            Inspect(new { held = true, noStrip = true, gone = 17 }),
            Deliver(WindowMessages.Entry(Capturing(18))),
            Inspect(new { held = true, strip = 18 }),
            Deliver(WindowMessages.Entry(Capturing(19))),
            Deliver(TranscriptWithdrawalMessages.Withdrawn(19)),
            Inspect(new { held = true, strip = 18, gone = 19 }),
            Deliver(TranscriptWithdrawalMessages.Withdrawn(18)),
            Inspect(new { held = true, noStrip = true, gone = 18 }),
        ], InspectPlace);
    }

    [Fact]
    public void A_following_list_whose_newest_row_leaves_stays_at_its_newest_line()
    {
        RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            Deliver(WindowMessages.Entry(Capturing(17))),
            Deliver(TranscriptWithdrawalMessages.Withdrawn(17)),
            Inspect(new { following = true, noStrip = true, gone = 17 }),
        ], InspectPlace);
    }

    [Fact]
    public void No_speech_heard_stays_on_the_card_through_pass_through_and_off_and_goes_when_the_next_hold_begins()
    {
        using var app = Translating();
        app.Hold();
        app.Steps.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        app.Settle();
        var translatingAt = Run([.. app.Sent.Select(Deliver)]);
        Assert.Contains(NoSpeech, CardSays(translatingAt), StringComparison.Ordinal);

        Assert.True((bool)app.PageAsks("pass-through", 901)["accepted"]!);
        var passThrough = Run([.. app.Sent.Select(Deliver)]);
        Assert.Contains("Pass-through", passThrough.TextOf("session-outgoing-speak"), StringComparison.Ordinal);
        Assert.Contains(NoSpeech, CardSays(passThrough), StringComparison.Ordinal);

        Assert.True((bool)app.PageAsks("off", 902)["accepted"]!);
        var off = Run([.. app.Sent.Select(Deliver)]);
        Assert.Contains(NoSpeech, CardSays(off), StringComparison.Ordinal);

        Assert.True((bool)app.PageAsks("translating", 903)["accepted"]!);
        app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
        Assert.Contains(NoSpeech, CardSays(Run([.. app.Sent.Select(Deliver)])), StringComparison.Ordinal);

        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        Assert.DoesNotContain(NoSpeech, CardSays(Run([.. app.Sent.Select(Deliver)])), StringComparison.Ordinal);
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        Assert.DoesNotContain(NoSpeech, CardSays(Run([.. app.Sent.Select(Deliver)])), StringComparison.Ordinal);
    }

    [Fact]
    public void A_test_hold_with_no_words_is_answered_on_the_card_where_the_tests_copy_stands_and_the_test_stays_on()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks(904, Intent.StartHeadphoneTestName)["accepted"]!);
        app.Settle();
        var before = Run([.. app.Sent.Select(Deliver)]);
        Assert.Contains("Only you hear the test", before.TextOf(Card), StringComparison.Ordinal);

        app.Hold();
        app.Steps.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        app.Settle();

        var page = Run([.. app.Sent.Select(Deliver)]);
        Assert.Empty(page.RowNumbers());
        Assert.Equal(NoSpeech, page.TextOf(Card));
        Assert.Contains("Headphone test", page.TextOf("session-outgoing-speak"), StringComparison.Ordinal);
        Assert.True((bool)app.View["headphoneTest"]!["active"]!);
    }

    private static string CardSays(PageRun page) =>
        page.TextOf(Card) + (page.IsShown(SpareLine) ? " " + page.TextOf(SpareLine) : "");

    // Translating in push-to-talk with F8 assigned and headphones present; the page has the host's own messages.
    private static AppRig Translating()
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
        return app;
    }

    private static void Speak(AppRig app, string recognized, string translated)
    {
        app.Hold();
        var number = (int)app.EntriesSent[^1]["number"]!;
        app.Steps.EndRecognize(recognized);
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize();
        app.Acknowledge(number);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(number)["outcome"]);
    }

    private static PageStep[] ReadySession()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private static TranscriptEntry Earlier(int number) => new(number, 4, Direction.Outgoing, $"{number}番目の発話です", $"This is utterance number {number}",
        UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

    private static TranscriptEntry Capturing(int number) => new(number, 1, Direction.Outgoing, null, null, null, null,
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local, Capturing: true);

    private const string InspectPlace = """
        function inspectPage(step) {
          const list = document.getElementById('transcript');
          const strip = document.getElementById('transcript-pinned');
          const fail = (words) => { throw new Error(words + ' (' + JSON.stringify(step) + ')'); };
          if (step.scrollTo) {
            // The reader's own scroll: the position, then the event the browser sends after it.
            list.scrollTop = step.scrollTo;
            list.dispatchEvent(new Event('scroll'));
            window.readerTop = list.scrollTop;
            return;
          }
          if (step.held && list.scrollTop !== window.readerTop) fail('The list moved from ' + window.readerTop + ' to ' + list.scrollTop);
          if (step.following && list.scrollHeight - list.clientHeight - list.scrollTop > 1) fail('The list is above its bottom');
          if (step.noStrip && !strip.hidden) fail('The strip is shown');
          if (step.strip) {
            if (strip.hidden) fail('No strip');
            const rows = strip.querySelectorAll('.entry');
            if (rows.length !== 1 || rows[0].id !== 'pinned-entry-' + step.strip) fail('The strip shows ' + [...rows].map(row => row.id));
          }
          if (step.gone) {
            if (document.getElementById('entry-' + step.gone) || document.getElementById('pinned-entry-' + step.gone)) fail('Entry ' + step.gone + ' is still shown');
            if (document.getElementById('entry-' + step.gone + '-copy-menu')) fail('Entry ' + step.gone + "'s Copy menu is still in the page");
          }
        }
        """;
}

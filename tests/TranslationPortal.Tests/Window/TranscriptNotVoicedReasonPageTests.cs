using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A not voiced row says why under its outcome, which still reads "Not voiced" (G18): the reason Directions put on the
/// entry, shown on the row, said to a screen reader and copied as shown in the same words, shown again to a page that
/// recovers, and absent, never blank or "undefined", from an entry that carries none. Through the composed app's
/// messages and the page's files in headless Edge.
/// </summary>
public sealed class TranscriptNotVoicedReasonPageTests
{
    private const string Inspection = """
        function inspectPage({ rows, says }) {
          for (const [number, reason] of rows) {
            const row = document.getElementById('entry-' + number);
            if (!row) throw new Error('No row for entry ' + number);
            const outcome = document.getElementById('entry-' + number + '-outcome').textContent;
            if (outcome !== 'Not voiced') throw new Error('Entry ' + number + "'s outcome reads " + JSON.stringify(outcome));
            const why = document.getElementById('entry-' + number + '-reason');
            // Rendered, though a row scrolled above the list's edge is not in view.
            const shown = why && why.getClientRects().length > 0 && getComputedStyle(why).visibility === 'visible' ? why.textContent : null;
            if (shown !== reason) throw new Error('Entry ' + number + ' says why as ' + JSON.stringify(shown) + ', not ' + JSON.stringify(reason));
            if (/undefined|null/.test(row.innerText)) throw new Error('Entry ' + number + ' reads ' + JSON.stringify(row.innerText));
          }
          if (says) {
            const lines = Array.from(document.getElementById('transcript-announcer').children).map((line) => line.textContent);
            if (JSON.stringify(lines) !== JSON.stringify(says)) throw new Error('A screen reader is told ' + JSON.stringify(lines));
          }
        }
        """;

    [Fact]
    public void A_cancelled_and_an_ended_utterance_say_why_on_the_row_to_a_screen_reader_in_the_copy_and_again_after_recovery()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("やっぱりやめた");
        Assert.True((bool)app.PageAsks(901, "cancel")["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("待って");
        Assert.True((bool)app.PageAsks("pass-through", 902)["accepted"]!);
        app.Settle();
        Assert.Equal("cancelled", (string?)app.Entry(1)["notVoicedReason"]);
        Assert.Equal("ended", (string?)app.Entry(2)["notVoicedReason"]);

        var live = RunAtCssViewport(1280, 800, [
            .. app.Sent.Select(Deliver),
            Inspect(new
            {
                rows = new object[] { new object[] { 1, "Cancelled" }, new object[] { 2, "Translating stopped" } },
                says = new[] { "Outgoing not voiced: Cancelled", "Outgoing not voiced: Translating stopped" },
            }),
            Click("copy-transcript"),
            Click("copy-transcript-as-shown"),
        ], Inspection);
        Assert.Equal(
            ["Outgoing\nRecognized: やっぱりやめた\nNot voiced · Cancelled\n\nOutgoing\nRecognized: 待って\nNot voiced · Translating stopped"],
            live.Clipboard);

        // A page that failed is sent everything again (G18): the same reasons, and nothing said again.
        app.DisconnectPage();
        app.ConnectPage();
        var before = app.Sent.Count;
        app.PageLoaded();
        Assert.All(app.Sent.Skip(before).Where(IsEntry), entry => Assert.True((bool)JsonNode.Parse(entry)!["replayed"]!));
        RunAtCssViewport(1280, 800, [
            .. app.Sent.Skip(before).Select(Deliver),
            Inspect(new
            {
                rows = new object[] { new object[] { 1, "Cancelled" }, new object[] { 2, "Translating stopped" } },
                says = Array.Empty<string>(),
            }),
        ], Inspection);
    }

    [Fact]
    public void Each_reason_has_its_own_words_and_an_entry_with_none_reads_not_voiced_alone()
    {
        var withoutKey = JsonNode.Parse(Entry(6, Direction.Outgoing, null, false))!.AsObject();
        Assert.True(withoutKey.Remove("notVoicedReason"));
        RunAtCssViewport(800, 580, [
            Deliver(Entry(1, Direction.Outgoing, NotVoicedReason.PastLagLimit, false)),
            Deliver(Entry(2, Direction.Incoming, NotVoicedReason.PastLagLimit, false)),
            Inspect(new
            {
                rows = Array.Empty<object>(),
                says = new[] { "Outgoing not voiced: Past the lag limit", "Incoming not voiced: Past the lag limit" },
            }),
            Deliver(Entry(3, Direction.Incoming, NotVoicedReason.Ended, false)),
            Deliver(Entry(4, Direction.Outgoing, NotVoicedReason.Ended, true)),
            Deliver(Entry(5, Direction.Outgoing, null, false)),
            Deliver(withoutKey.ToJsonString()),
            Deliver(Entry(7, Direction.Outgoing, NotVoicedReason.Cancelled, true)),
            Inspect(new
            {
                rows = new object?[]
                {
                    new object[] { 1, "Past the lag limit" }, new object[] { 2, "Past the lag limit" },
                    new object[] { 3, "Incoming stopped" }, new object[] { 4, "Test stopped" },
                    new object?[] { 5, null }, new object?[] { 6, null }, new object[] { 7, "Cancelled" },
                },
                // The region keeps the latest five lines; the first two were said before them.
                says = new[]
                {
                    "Incoming not voiced: Incoming stopped", "Outgoing test not voiced: Test stopped",
                    "Outgoing not voiced", "Outgoing not voiced", "Outgoing test not voiced: Cancelled",
                },
            }),
        ], Inspection);
    }

    [Fact]
    public void The_wire_names_each_reason_by_a_fixed_word_and_nothing_of_the_utterance()
    {
        foreach (var (reason, word) in new[] { (NotVoicedReason.Cancelled, "cancelled"), (NotVoicedReason.PastLagLimit, "lag-limit"), (NotVoicedReason.Ended, "ended") })
        {
            Assert.Equal(word, (string?)JsonNode.Parse(Entry(1, Direction.Outgoing, reason, false))!["notVoicedReason"]);
        }

        Assert.Null(JsonNode.Parse(Entry(1, Direction.Outgoing, null, false))!["notVoicedReason"]);
        Assert.Equal(3, Enum.GetValues<NotVoicedReason>().Length);
    }

    private static bool IsEntry(string message) => (string?)JsonNode.Parse(message)!["type"] == WindowMessages.EntryType;

    private static string Entry(int number, Direction direction, NotVoicedReason? reason, bool isTest) =>
        WindowMessages.Entry(new(number, 2, direction, direction == Direction.Outgoing ? "まだ" : "Wait", null, UtteranceOutcome.NotVoiced, null,
            IsTest: isTest, RecognizedLanguage: direction == Direction.Outgoing ? Language.Japanese : Language.English,
            TranslatedLanguage: direction == Direction.Outgoing ? Language.English : Language.Japanese, WhyNotVoiced: reason));
}

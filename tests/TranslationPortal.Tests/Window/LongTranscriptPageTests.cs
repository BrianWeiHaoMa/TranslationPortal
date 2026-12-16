using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Long transcripts (600–1,200+ entries) operated with real pointer, wheel, and keyboard input in headless Edge:
/// off-screen finished rows carry layout/paint containment while active/awaiting-voicing, focused, popover-open,
/// tail, and pinned-strip rows stay uncontained and reveal voiced text before acknowledgment; a collapsed dock
/// acknowledges and voices immediately without reopening; wheel scroll-hold, jump, whole and single-row Copy, Clear
/// finished (preserving in-progress entries), Replay, and Readings hold; and 600-entry reload recovery across
/// separated deliveries preserves exact order, revisions, withdrawals, clears, failure-streak banners, Replay, Copy,
/// and Session/dock surfaces (F3, G18, G19, G24, R1, R8).
/// </summary>
public sealed class LongTranscriptPageTests
{
    private static readonly TranscriptReadings Readings = new(AppContext.BaseDirectory);
    private static readonly StepFailure Unreachable = new(FailureCause.ProviderUnreachable, "Local engine could not be reached.");

    [Theory]
    [InlineData(600)]
    [InlineData(1200)]
    public void Long_transcript_containment_reveal_and_controls_hold_across_600_and_1200_entries(int priorCount)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();

        var sentCursor = app.Sent.Count;
        var prior = BuildFinishedReplayedEntries(1, priorCount);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            DeliverBatch(page, prior);
            WaitFrame(page);

            // Off-screen finished rows carry layout/paint containment with remembered intrinsic sizing.
            Assert.Equal(priorCount, page.Evaluate<int>("document.getElementById('transcript').childElementCount"));
            Assert.Equal("auto", page.Evaluate<string>("tpLong.contentVisibility('entry-1')"));
            Assert.StartsWith("auto", page.Evaluate<string>("tpLong.intrinsicBlockSize('entry-1')"), StringComparison.Ordinal);
            Assert.Equal("auto", page.Evaluate<string>("tpLong.contentVisibility('entry-100')"));
            Assert.True(page.Evaluate<bool>("tpLong.atBottom()"), "Transcript did not settle at the newest entry after replay.");

            // Live awaiting-voicing entry at priorCount + 1 stays uncontained, closes an overlapping popover, and reveals before acknowledgment.
            var liveNumber = priorCount + 1;
            page.ClickId($"entry-{priorCount}-copy");
            Assert.Equal("visible", page.Evaluate<string>($"tpLong.contentVisibility('entry-{priorCount}')"));
            Assert.Equal("true", page.Evaluate<string>($"document.getElementById('entry-{priorCount}-copy').getAttribute('aria-expanded')"));

            app.Hold();
            app.Steps.EndRecognize("右に敵が二人いる");
            app.Steps.EndTranslate("Two enemies on the right");
            app.Steps.EndSynthesize();
            DeliverShiftedAppMessages(app, page, ref sentCursor, priorCount);

            Assert.Equal("visible", page.Evaluate<string>($"tpLong.contentVisibility('entry-{liveNumber}')"));
            Assert.True(page.Evaluate<bool>($"tpLong.translationVisibleAtAck({liveNumber})"),
                "Awaiting-voicing translation was not visibly revealed before acknowledgment.");
            Assert.Equal("false", page.Evaluate<string>($"document.getElementById('entry-{priorCount}-copy').getAttribute('aria-expanded')"));

            // Forwarding acknowledgment to Directions releases the clip to the virtual microphone.
            ForwardLatestAck(app, page, liveNumber, priorCount);
            app.Advance(TimeSpan.FromSeconds(2));
            DeliverShiftedAppMessages(app, page, ref sentCursor, priorCount);
            Assert.NotEmpty(app.ClipFrames());
            Assert.Equal("Voiced", page.TextOf($"entry-{liveNumber}-outcome"));

            // Replay: entry liveNumber is held by AppRig; clicking its Replay button plays in headphones only.
            Assert.False(page.Evaluate<bool>($"document.getElementById('entry-{liveNumber}-replay').classList.contains('is-unheld')"));
            var vmBeforeReplay = app.ClipFrames().Count;
            var hpBeforeReplay = headphones.HandedToEveryStream.Length;
            page.ClickId($"entry-{liveNumber}-replay");
            var replayIntent = page.Intents()
                .Select(each => JsonNode.Parse(each)!.AsObject())
                .Last(each => (string?)each["name"] == "replay-entry");
            Assert.Equal(liveNumber.ToString(), (string?)replayIntent["arguments"]!["number"]);
            replayIntent["arguments"]!["number"] = "1";
            app.PageSays(replayIntent.ToJsonString());
            app.Advance(TimeSpan.FromSeconds(2));
            Assert.Equal(vmBeforeReplay, app.ClipFrames().Count);
            Assert.True(headphones.HandedToEveryStream.Length > hpBeforeReplay, "Replay did not play in headphones.");

            // Readings: real pointer click annotates Japanese lines with ruby without altering Copy.
            page.ClickId("transcript-readings");
            AnswerReadings(page, [liveNumber]);
            Assert.Equal("右[みぎ] 敵[てき] 二人[ふたり]", page.Evaluate<string>($"tpLong.rubies('entry-{liveNumber}-recognized')"));

            OperateScrollHoldCopyAndClear(page, priorCount, liveNumber);
            return true;
        });
    }

    private static void OperateScrollHoldCopyAndClear(PointerSession page, int priorCount, int liveNumber)
    {
        // Operate real wheel scroll-hold: scroll up past the tail so an older row enters view.
        var mid = page.Evaluate<double[]>("tpLong.listCenter()");
        page.Wheel(mid[0], mid[1], -1800);
        Assert.True(page.WaitForScrollSettled("transcript", "list.scrollTop < list.scrollHeight - list.clientHeight - 100"),
            "Wheel scroll did not move the transcript into scroll-hold.");
        var heldScrollTop = page.Evaluate<double>("document.getElementById('transcript').scrollTop");
        var visibleOlder = page.Evaluate<int>("tpLong.topVisibleRowNumber()");
        Assert.True(visibleOlder < priorCount - 24, $"Expected an older row in view after wheel scroll, saw #{visibleOlder}.");

        // Focus and open Copy popover on an older contained row via real keyboard/pointer keep it uncontained and copy its text.
        page.Evaluate<bool>($"(document.getElementById('entry-{visibleOlder}-copy').focus(), true)");
        Assert.Equal("visible", page.Evaluate<string>($"tpLong.contentVisibility('entry-{visibleOlder}')"));
        page.KeyWithText("Enter", 0x0D, "\r");
        Assert.Equal("true", page.Evaluate<string>($"document.getElementById('entry-{visibleOlder}-copy').getAttribute('aria-expanded')"));
        Assert.Equal("visible", page.Evaluate<string>($"tpLong.contentVisibility('entry-{visibleOlder}')"));
        page.Key("Escape", 0x1B);
        Assert.Equal("false", page.Evaluate<string>($"document.getElementById('entry-{visibleOlder}-copy').getAttribute('aria-expanded')"));
        page.Evaluate<bool>("(window.standInClipboard.length = 0, true)");
        page.ClickId($"entry-{visibleOlder}-copy");
        Assert.Equal("visible", page.Evaluate<string>($"tpLong.contentVisibility('entry-{visibleOlder}')"));
        page.ClickId($"entry-{visibleOlder}-copy-both");
        var singleCopied = page.Evaluate<string>("window.standInClipboard.at(-1) ?? ''");
        Assert.Contains($"Target utterance {visibleOlder}", singleCopied, StringComparison.Ordinal);

        // While scroll-held, a new awaiting-voicing entry stays in #transcript-pinned (uncontained), keeps scrollTop steady, and reveals before ack.
        var heldEntryNumber = priorCount + 2;
        page.Deliver(WindowMessages.Entry(new TranscriptEntry(
            heldEntryNumber, 3, Direction.Outgoing, "左の建物に入った", "She went into the building on the left",
            null, null, RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local)));
        Assert.Equal(heldScrollTop, page.Evaluate<double>("document.getElementById('transcript').scrollTop"), 2);
        Assert.False(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"));
        Assert.Equal("visible", page.Evaluate<string>($"tpLong.contentVisibility('pinned-entry-{heldEntryNumber}')"));
        Assert.True(page.Evaluate<bool>($"tpLong.translationVisibleAtAck({heldEntryNumber})"),
            "Pinned awaiting-voicing translation was not visible before acknowledgment.");

        // Clicking #transcript-jump ends scroll-hold and returns to the newest entry.
        page.ClickId("transcript-jump");
        Assert.True(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"));
        Assert.True(page.Evaluate<bool>("tpLong.atBottom()"));

        // Whole-transcript Copy includes both off-screen first entry and latest entry verbatim (no ruby).
        page.Evaluate<bool>("(window.standInClipboard.length = 0, true)");
        page.ClickId("copy-transcript");
        page.ClickId("copy-transcript-whole");
        var wholeCopied = page.Evaluate<string>("window.standInClipboard.at(-1) ?? ''");
        Assert.Contains("Target utterance 1", wholeCopied, StringComparison.Ordinal);
        Assert.Contains("Two enemies on the right", wholeCopied, StringComparison.Ordinal);
        Assert.Contains("She went into the building on the left", wholeCopied, StringComparison.Ordinal);

        // Clear finished removes all finished entries while preserving in-progress entry heldEntryNumber.
        page.ClickId("clear-transcript");
        Assert.Contains($"Clear {liveNumber} finished entries?", page.TextOf("clear-transcript-question"), StringComparison.Ordinal);
        Assert.Contains("1 entry still in progress stays.", page.TextOf("clear-transcript-stays"), StringComparison.Ordinal);
        page.ClickId("clear-transcript-confirm-button");
        Assert.Equal("clear-transcript", (string?)JsonNode.Parse(page.Intents()[^1])!["name"]);
        page.Deliver(TranscriptClearMessages.Cleared([.. Enumerable.Range(1, liveNumber)]));
        Assert.Equal([heldEntryNumber], page.Evaluate<int[]>("tpLong.rowNumbers()"));
    }

    [Fact]
    public void Collapsed_minimized_dock_over_600_entries_acknowledges_and_voices_immediately_without_reopening()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();

        const int priorCount = 600;
        var sentCursor = app.Sent.Count;
        var prior = BuildFinishedReplayedEntries(1, priorCount);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            DeliverBatch(page, prior);
            WaitFrame(page);

            page.ClickId("nav-engines");
            page.ClickId("dock-minimize");
            Assert.True(page.Evaluate<bool>("tpLong.visible('dock-minimized') && !tpLong.visible('session-view')"),
                "Dock did not collapse before live speech.");

            var liveNumber = priorCount + 1;
            app.Hold();
            app.Steps.EndRecognize("回復するから待って");
            DeliverShiftedAppMessages(app, page, ref sentCursor, priorCount);
            app.Steps.EndTranslate("Wait while I heal.");
            DeliverShiftedAppMessages(app, page, ref sentCursor, priorCount);
            app.Steps.EndSynthesize();
            ForwardLatestAck(app, page, liveNumber, priorCount);
            app.Advance(TimeSpan.FromSeconds(2));
            DeliverShiftedAppMessages(app, page, ref sentCursor, priorCount);
            ForwardLatestAck(app, page, liveNumber, priorCount);
            app.Advance(TimeSpan.FromSeconds(2));
            DeliverShiftedAppMessages(app, page, ref sentCursor, priorCount);

            // Speech voiced immediately while #dock-minimized stayed collapsed and counted the new entry.
            Assert.NotEmpty(app.ClipFrames());
            Assert.True(page.Evaluate<bool>("tpLong.visible('dock-minimized') && !tpLong.visible('session-view')"),
                "Collapsed dock reopened unasked on arriving speech.");
            Assert.Equal("1", page.TextOf("dock-unseen").Split(' ')[0]);

            // Restoring the dock shows the new entry cleanly.
            page.ClickId("dock-restore");
            Assert.True(page.Evaluate<bool>("tpLong.visible('session-view') && !tpLong.visible('dock-minimized')"));
            Assert.Equal("Wait while I heal.", page.TextOf($"entry-{liveNumber}-translated"));
            return true;
        });
    }

    [Fact]
    public void Replaying_600_entries_across_separated_deliveries_preserves_order_unblocks_waiting_entry_and_restores_all_surfaces()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();

        // Prepare a real utterance translated and synthesized while the page is failed so its clip waits on G18 ack.
        app.Hold();
        app.Steps.EndRecognize("高台を取ろう");
        app.PageFails();
        app.Steps.EndTranslate("Let us take the high ground.");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(app.ClipFrames());

        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        app.Settle();
        var reloadMessages = app.Sent.Skip(reloadAt).ToList();
        var setupBeforeEntries = reloadMessages.Where(each => (string?)JsonNode.Parse(each)!["type"] != WindowMessages.EntryType).ToList();
        var waitingEntryJson = ShiftEntryNumber(
            reloadMessages.Single(each => (string?)JsonNode.Parse(each)!["type"] == WindowMessages.EntryType),
            offset: 299);

        var firstChunk = BuildFinishedReplayedEntries(1, 299);
        var laterHistory = BuildFinishedReplayedEntries(301, 598);
        var trailingFailures = new[]
        {
            WindowMessages.Entry(new TranscriptEntry(599, 3, Direction.Outgoing, "失敗一", null, UtteranceOutcome.Failed, Unreachable,
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local), replayed: true),
            WindowMessages.Entry(new TranscriptEntry(600, 3, Direction.Outgoing, "失敗二", null, UtteranceOutcome.Failed, Unreachable,
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local), replayed: true),
        };
        var capturing601 = WindowMessages.Entry(new TranscriptEntry(601, 1, Direction.Outgoing, null, null, null, null,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local, Capturing: true), replayed: true);

        OperateAtCssViewport(1280, 800, [.. setupBeforeEntries.Select(Deliver)], Probes, page =>
        {
            // Separated delivery 1: entries 1..299 replayed.
            DeliverBatch(page, firstChunk);
            WaitFrame(page);

            // Separated delivery 2: unfinished entry 300 awaiting voicing precedes newer replayed history.
            page.Deliver(waitingEntryJson);
            Assert.True(page.Evaluate<bool>("tpLong.translationVisibleAtAck(300)"),
                "Waiting replayed entry 300 was not visible before acknowledgment.");
            ForwardLatestAck(app, page, pageNumber: 300, offset: 299);
            app.Advance(TimeSpan.FromSeconds(2));
            Assert.NotEmpty(app.ClipFrames());

            // Separated delivery 3: pure finished-replay burst ending in failures 599..600 must raise #engine-fallback on flush.
            DeliverBatch(page, laterHistory);
            DeliverBatch(page, trailingFailures);
            WaitFrame(page);
            Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"),
                "Coalesced replay flush did not raise the engine-fallback banner for trailing replayed failures.");
            Assert.Equal("Local engine could not be reached · the last 2 utterances were not voiced",
                page.TextOf("engine-fallback-title"));

            // Interleaved capturing entry 601, live revision of 300 (now Voiced), and withdrawal of 601.
            page.Deliver(capturing601);
            page.Deliver(WindowMessages.Entry(new TranscriptEntry(
                300, 10, Direction.Outgoing, "高台を取ろう", "Let us take the high ground.", UtteranceOutcome.Voiced, null,
                TimeSpan.FromMilliseconds(600), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local),
                replayed: false));
            page.Deliver(TranscriptWithdrawalMessages.Withdrawn(601));
            page.Deliver(ReplayMessages.State(new ReplayState([299, 300], null)));
            WaitFrame(page);

            // Exact ascending order 1..600, live revision intact, withdrawn 601 never resurrected.
            var numbers = page.Evaluate<int[]>("tpLong.rowNumbers()");
            Assert.Equal(Enumerable.Range(1, 600), numbers);
            Assert.Equal("Voiced", page.TextOf("entry-300-outcome"));
            Assert.Equal("Let us take the high ground.", page.TextOf("entry-300-translated"));
            Assert.False(page.Evaluate<bool>("Boolean(document.getElementById('entry-601'))"));

            // Engine-fallback streak banner restored for trailing failures 599..600.
            Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"));
            Assert.Equal("Local engine could not be reached · the last 2 utterances were not voiced",
                page.TextOf("engine-fallback-title"));

            // Replay availability restored for entries 299 and 300.
            Assert.False(page.Evaluate<bool>("document.getElementById('entry-300-replay').classList.contains('is-unheld')"));
            Assert.False(page.Evaluate<bool>("document.getElementById('entry-299-replay').classList.contains('is-unheld')"));

            // Copy output preserves exact order and omits withdrawn 601.
            page.Evaluate<bool>("(window.standInClipboard.length = 0, true)");
            page.ClickId("copy-transcript");
            page.ClickId("copy-transcript-whole");
            var copied = page.Evaluate<string>("window.standInClipboard.at(-1) ?? ''");
            var firstIndex = copied.IndexOf("Target utterance 1", StringComparison.Ordinal);
            var waitingIndex = copied.IndexOf("Let us take the high ground.", StringComparison.Ordinal);
            var lastIndex = copied.IndexOf("失敗二", StringComparison.Ordinal);
            Assert.True(firstIndex >= 0 && waitingIndex > firstIndex && lastIndex > waitingIndex,
                "Copied transcript did not preserve entry order across separated recovery.");

            // Session and #live-transcript-dock both restore cleanly across navigation.
            Assert.True(page.Evaluate<bool>("tpLong.visible('session-view')"));
            page.ClickId("nav-profiles");
            Assert.True(page.Evaluate<bool>("tpLong.visible('live-transcript-dock') && tpLong.visible('session-view')"));
            page.ClickId("dock-open-session");
            Assert.True(page.Evaluate<bool>("tpLong.visible('session-view') && !tpLong.visible('live-transcript-dock')"));

            // transcript-cleared removes finished entries and never resurrects them on subsequent frames.
            page.Deliver(WindowMessages.Entry(new TranscriptEntry(
                602, 1, Direction.Outgoing, "進行中", null, null, null,
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local), replayed: false));
            page.Deliver(TranscriptClearMessages.Cleared([.. Enumerable.Range(1, 600)]));
            WaitFrame(page);
            Assert.Equal([602], page.Evaluate<int[]>("tpLong.rowNumbers()"));
            return true;
        });
    }

    [Fact]
    public void Out_of_order_insertion_and_bounded_replay_work_preserve_exact_order_and_containment_deterministically()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();

        var ordered = BuildFinishedReplayedEntries(1, 600);
        // Move entries 50 and 350 to arrive after 600 to exercise the binary-search insertion fallback.
        var reordered = ordered.Where((_, index) => index is not (49 or 349))
            .Concat([ordered[49], ordered[349]])
            .ToArray();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            // During a synchronous 600-entry finished replay burst, scroll settles once on flush rather than per entry.
            var beforeFlushTop = page.Evaluate<double>($"((msgs) => {{ for (const raw of msgs) window.chrome.webview.dispatchEvent(new MessageEvent('message', {{ data: JSON.parse(raw) }})); return document.getElementById('transcript').scrollTop; }})({JsonSerializer.Serialize(reordered)})");
            Assert.Equal(0, beforeFlushTop);
            WaitFrame(page);

            Assert.Equal(Enumerable.Range(1, 600), page.Evaluate<int[]>("tpLong.rowNumbers()"));
            Assert.True(page.Evaluate<bool>("tpLong.atBottom()"));
            Assert.Equal(576, page.Evaluate<int>("document.querySelectorAll('#transcript > .entry.is-contained').length"));
            Assert.Equal("auto", page.Evaluate<string>("tpLong.contentVisibility('entry-50')"));
            Assert.Equal("auto", page.Evaluate<string>("tpLong.contentVisibility('entry-350')"));
            Assert.Equal("visible", page.Evaluate<string>("tpLong.contentVisibility('entry-600')"));

            // A live tall entry arriving immediately after a pending finished-replay burst (before rAF) flushes and cancels
            // the pending replay scroll so the tall translation stays anchored at its start instead of snapping to bottom.
            var tallBurst = string.Join("\n", Enumerable.Range(1, 45).Select(i => $"Tall line {i}: hold position at the entrance."));
            var tallEntryJson = WindowMessages.Entry(new TranscriptEntry(
                611, 3, Direction.Outgoing, "長い発話", tallBurst, UtteranceOutcome.Voiced, null,
                TimeSpan.FromMilliseconds(650), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local),
                replayed: false);
            var replayChunk601To610 = BuildFinishedReplayedEntries(601, 610);
            DeliverBatch(page, [.. replayChunk601To610, tallEntryJson]);
            WaitFrame(page);
            Assert.False(page.Evaluate<bool>("tpLong.atBottom()"),
                "Pending replay flush overrode a tall live entry's start reveal and snapped to the bottom.");

            // A reader scroll before a subsequent replay batch flushes holds the reader's place instead of snapping to bottom.
            var midRow = page.Evaluate<int>("(() => { const list = document.getElementById('transcript'); list.scrollTop = Math.floor(list.scrollHeight / 2); return tpLong.topVisibleRowNumber(); })()");
            DeliverBatch(page, BuildFinishedReplayedEntries(612, 620));
            WaitFrame(page);
            Assert.False(page.Evaluate<bool>("tpLong.atBottom()"));
            Assert.InRange(page.Evaluate<int>("tpLong.topVisibleRowNumber()"), midRow - 2, midRow + 2);

            // Under a profile dialog below 1100 px with a held list whose pinned strip fills the dock, a tall awaiting-voicing
            // entry still expands the dock and reveals its translation before posting acknowledgment (G18).
            page.ResizeViewport(900, 650);
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            var dockBefore = page.Evaluate<double>("document.getElementById('live-transcript-dock').getBoundingClientRect().height");
            var tallText = string.Join("\n", Enumerable.Range(1, 5).Select(i => $"Line {i}: watch the flank carefully."));
            page.Deliver(WindowMessages.Entry(new TranscriptEntry(
                621, 3, Direction.Outgoing, "気をつけて", tallText, null, null,
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local)));
            var dockAfter = page.Evaluate<double>("document.getElementById('live-transcript-dock').getBoundingClientRect().height");
            Assert.True(dockAfter > dockBefore + 10, $"Expected dock to expand for pinned awaiting translation: {dockBefore} -> {dockAfter}");
            Assert.True(page.Evaluate<bool>("tpLong.translationVisibleAtAck(621)"),
                "Tall pinned awaiting-voicing translation under profile dialog was clipped before acknowledgment.");
            return true;
        });
    }

    private static string[] BuildFinishedReplayedEntries(int start, int end) =>
        [.. Enumerable.Range(start, end - start + 1).Select(number => WindowMessages.Entry(
            new TranscriptEntry(
                number, 6, number % 2 == 0 ? Direction.Incoming : Direction.Outgoing,
                number is 1 or 50 or 350 or 600 or 1200 ? $"元の発話 {number}" : $"元の発話 {(number - 1) % 8 + 1}",
                $"Target utterance {number}", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(700),
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local),
            replayed: true))];

    private static void DeliverBatch(PointerSession page, string[] messages) =>
        page.Evaluate<bool>($"((msgs) => {{ for (const raw of msgs) window.chrome.webview.dispatchEvent(new MessageEvent('message', {{ data: JSON.parse(raw) }})); return true; }})({JsonSerializer.Serialize(messages)})");

    private static void WaitFrame(PointerSession page) =>
        page.Evaluate<bool>("new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))))");

    private static string ShiftEntryNumber(string json, int offset)
    {
        var node = JsonNode.Parse(json)!.AsObject();
        if ((string?)node["type"] == WindowMessages.EntryType && node["number"] is not null)
        {
            node["number"] = (int)node["number"]! + offset;
        }
        else if ((string?)node["type"] == ReplayMessages.StateType)
        {
            if (node["available"] is JsonArray available)
            {
                for (var i = 0; i < available.Count; i++)
                {
                    available[i] = (int)available[i]! + offset;
                }
            }

            if (node["playing"] is not null)
            {
                node["playing"] = (int)node["playing"]! + offset;
            }
        }

        return node.ToJsonString();
    }

    private static void DeliverShiftedAppMessages(AppRig app, PointerSession page, ref int cursor, int offset)
    {
        for (var messages = app.Sent; cursor < messages.Count; cursor++)
        {
            page.Deliver(ShiftEntryNumber(messages[cursor], offset));
        }
    }

    private static void ForwardLatestAck(AppRig app, PointerSession page, int pageNumber, int offset)
    {
        var ackText = page.Evaluate<string[]>("window.standInPosted")
            .Last(message => JsonNode.Parse(message) is { } parsed && (string?)parsed["type"] == WindowMessages.AcknowledgedType && (int?)parsed["number"] == pageNumber);
        var node = JsonNode.Parse(ackText)!.AsObject();
        node["number"] = pageNumber - offset;
        app.PageSays(node.ToJsonString());
        app.Settle();
    }

    private static void AnswerReadings(PointerSession page, int[] targetEntryNumbers)
    {
        var targetTexts = targetEntryNumbers.Select(number => page.TextOf($"entry-{number}-recognized")).ToHashSet(StringComparer.Ordinal);
        var intents = page.Intents().Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(intent => (string?)intent["name"] == TranscriptReadingIntents.ReadName && targetTexts.Contains((string)intent["arguments"]!["text"]!)).ToList();
        Assert.NotEmpty(intents);
        foreach (var intent in intents)
        {
            var id = (long)intent["id"]!;
            Assert.True(LanguageNames.TryParse((string?)intent["arguments"]!["language"], out var language));
            page.Deliver(TranscriptReadingIntents.Message(id, Readings.Read((string)intent["arguments"]!["text"]!, language)));
            page.Deliver(WindowMessages.Answer(id, IntentAnswer.Yes));
        }
    }

    private const string Probes = """
        window.tpLong = {
          visible: (id) => { const each = document.getElementById(id); return Boolean(each && each.checkVisibility({ visibilityProperty: true })); },
          contentVisibility: (id) => getComputedStyle(document.getElementById(id)).contentVisibility,
          intrinsicBlockSize: (id) => getComputedStyle(document.getElementById(id)).containIntrinsicBlockSize,
          atBottom: () => { const list = document.getElementById('transcript'); return list.scrollHeight > list.clientHeight && Math.abs(list.scrollTop + list.clientHeight - list.scrollHeight) <= 2; },
          listCenter: () => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; },
          topVisibleRowNumber: () => {
            const list = document.getElementById('transcript');
            const top = list.getBoundingClientRect().top + list.clientTop;
            const row = [...list.children].find((each) => each.getBoundingClientRect().bottom > top);
            return row ? Number(row.dataset.number) : -1;
          },
          rowNumbers: () => [...document.getElementById('transcript').children].map((each) => Number(each.dataset.number)),
          rubies: (id) => [...(document.getElementById(id)?.querySelectorAll('ruby') ?? [])]
            .map((ruby) => ruby.firstChild.textContent + '[' + ruby.querySelector('rt').textContent + ']').join(' '),
          translationVisibleAtAck: (number) => {
            for (let i = window.standInPosted.length - 1; i >= 0; i--) {
              const msg = JSON.parse(window.standInPosted[i]);
              if (msg.type === 'acknowledged' && msg.number === number) return Boolean(window.standInShown[i]?.TranslationVisible);
            }
            return false;
          },
        };
        """;
}

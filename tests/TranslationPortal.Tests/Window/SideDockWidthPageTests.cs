using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The transcript docked beside a non-Session view takes about a third of the workspace width (280 to 440 px) and keeps
/// every entry's text, outcome pill, delay and Copy inside it while the adjacent view's controls stay reachable; below
/// a view on narrower windows it keeps the full workspace width (G18).
/// </summary>
public sealed class SideDockWidthPageTests
{
    private static readonly (string Nav, string ReachableControl)[] NonSessionViews =
    [
        ("nav-profiles", "new-profile"),
        ("nav-engines", "compare-engines"),
        ("nav-audio-devices", "microphone-choice"),
        ("nav-outgoing", "outgoing-capture-push-to-talk"),
        ("nav-incoming", "listening"),
        ("nav-hotkeys", "assign-push-to-talk-hotkey"),
        ("nav-voices", "voices-used-now-title"),
        ("nav-general", "export-settings"),
    ];

    private static TranscriptEntry[] EveryOutcomeEntries() =>
    [
        new(1, 4, Direction.Outgoing, "右に敵が二人いる、気をつけて", "Two enemies on the right, watch out.", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(1250), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English,
            Steps: new StepTimes(TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(100), null)),
        new(2, 4, Direction.Outgoing, "左の建物に入ったから押そう", "They went into the building on the left, let's push now.", UtteranceOutcome.CutShort, null,
            TimeSpan.FromMilliseconds(12340), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English),
        new(3, 3, Direction.Outgoing, "やっぱりやめた", "Never mind.", UtteranceOutcome.NotVoiced, null, null,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, WhyNotVoiced: NotVoicedReason.PastLagLimit),
        new(4, 2, Direction.Incoming, "Where did they rotate after the ring closed?", null, UtteranceOutcome.Heard, null, null,
            RecognizedLanguage: Language.English, TranslatedLanguage: Language.Japanese),
        new(5, 3, Direction.Outgoing, "回復してから行こう", "Let's heal first and then go.", UtteranceOutcome.Failed,
            new StepFailure(FailureCause.ProviderUnreachable, "The cloud provider could not be reached before the timeout expired."), null,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English),
        new(6, 4, Direction.Outgoing, "テストです", "This is a headphone test line.", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(900), IsTest: true, RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English),
        new(7, 4, Direction.Outgoing, "とても長いテストの文章で折り返しを確認します",
            "Gather at the north entrance before the ring closes and leave extra ammunition beside the bridge tower supercalifragilisticexpialidocious-continuous-token-check.",
            UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(2400), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English),
    ];

    [Theory]
    [InlineData(1920, 1009, true)]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, false)]
    public void The_dock_width_and_every_entry_fit_beside_each_view_or_span_full_width_below(int width, int height, bool beside)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 900)["accepted"]!);
        rig.Settle();
        PageStep[] steps = [.. rig.Sent.Select(Deliver), .. EveryOutcomeEntries().Select(e => Deliver(WindowMessages.Entry(e)))];

        var faults = OperateAtCssViewport(width, height, steps, "", page =>
        {
            var found = new List<string>();
            foreach (var (nav, control) in NonSessionViews)
            {
                page.ClickId(nav);
                var check = page.Evaluate<string[]>($$"""
                    (() => {
                      const issues = [];
                      const expectBeside = {{(beside ? "true" : "false")}};
                      const dock = document.getElementById('live-transcript-dock');
                      if (dock.hidden || !dock.getClientRects().length) return ['{{nav}}: dock is hidden'];
                      const main = document.getElementById('view-main').getBoundingClientRect();
                      const pane = document.querySelector('[data-panel]:not([hidden]) > .page').getBoundingClientRect();
                      const d = dock.getBoundingClientRect();
                      const isBeside = d.left >= pane.right - 1;
                      const isBelow = d.top >= pane.bottom - 1;
                      if (expectBeside) {
                        if (!isBeside) issues.push('{{nav}}: dock is not beside the view at ' + innerWidth + 'x' + innerHeight);
                        const expectedWidth = Math.min(440, Math.max(280, main.width * 0.34));
                        if (Math.abs(d.width - expectedWidth) > 1.5) issues.push('{{nav}}: side dock width is ' + d.width.toFixed(1) + ' px (expected clamp(280, 34%, 440) = ' + expectedWidth.toFixed(1) + ' px)');
                      } else {
                        if (!isBelow) issues.push('{{nav}}: dock is not below the view at ' + innerWidth + 'x' + innerHeight);
                        if (Math.abs(d.width - main.width) > 1.5) issues.push('{{nav}}: bottom dock width ' + d.width.toFixed(1) + ' px does not match workspace ' + main.width.toFixed(1) + ' px');
                      }
                      const list = document.getElementById('transcript');
                      if (list.scrollWidth > list.clientWidth + 1) issues.push('{{nav}}: transcript scrolls sideways');
                      for (const row of list.querySelectorAll('.entry')) {
                        row.scrollIntoView({ block: 'nearest' });
                        const rb = row.getBoundingClientRect();
                        if (rb.left < d.left - 0.5 || rb.right > d.right + 0.5) issues.push('{{nav}}: ' + row.id + ' leaves the dock');
                        for (const part of row.querySelectorAll('.outcome, .test-marker, .delay, .entry-copy, .line, .cause-row, .not-voiced-reason')) {
                          if (!part.getClientRects().length) continue;
                          const pb = part.getBoundingClientRect();
                          if (pb.left < d.left - 0.5 || pb.right > d.right + 0.5) issues.push('{{nav}}: ' + row.id + ' ' + part.className + ' leaves the dock');
                          if (part.scrollWidth > part.clientWidth + 1) issues.push('{{nav}}: ' + row.id + ' ' + part.className + ' is cut');
                        }
                      }
                      const target = document.getElementById({{System.Text.Json.JsonSerializer.Serialize(control)}});
                      target.scrollIntoView({ block: 'nearest' });
                      const tb = target.getBoundingClientRect();
                      if (tb.width <= 0 || tb.height <= 0 || tb.left < 0 || tb.right > innerWidth + 0.5 || tb.top < 0 || tb.bottom > innerHeight + 0.5) {
                        issues.push('{{nav}}: ' + target.id + ' is not reachable beside the dock');
                      }
                      return issues;
                    })()
                    """);
                found.AddRange(check);
            }

            // Real pointer operation inside the narrowed dock: open delay steps and click entry Copy.
            page.ClickId("nav-audio-devices");
            page.ClickId("entry-1-delay-button");
            if (page.Evaluate<string>("document.getElementById('entry-1-delay-button').getAttribute('aria-expanded')") != "true")
            {
                found.Add("Delay breakdown did not open from the narrowed dock.");
            }

            page.ClickId("entry-4-copy");
            if (!page.Evaluate<bool>("window.standInClipboard.length > 0"))
            {
                found.Add("Entry Copy did not copy from the narrowed dock.");
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }
}

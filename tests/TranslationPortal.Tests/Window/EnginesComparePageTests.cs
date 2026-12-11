using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Engines' *Compare all*, operated with a real pointer and keys on the composition's two engines and on the stand-in
/// catalogue of five, at `1280 × 800` and `800 × 580`, idle and with the transcript docked: one row for every engine,
/// every cell's words readable whole by wrapping or by scrolling inside the table with the keys and the wheel, the page
/// never scrolling sideways; pressed again, the detail that was open returns with the focus on the button; and a lead
/// into Engines while the table shows opens the detail it is about (G1, G21).
/// </summary>
public sealed class EnginesComparePageTests
{
    // What is wrong with the table as the user now sees it.
    private const string Faults = """
        ((names) => {
          const faults = [];
          const region = document.getElementById('engine-comparison');
          const table = region.querySelector('table');
          if (region.hidden || !table || !region.getClientRects().length) return ['the table is not shown'];
          if (document.getElementById('engine-browser').getClientRects().length) faults.push('the list and the detail are still shown');
          const rows = [...table.tBodies[0].rows].map((row) => row.id);
          if (JSON.stringify(rows) !== JSON.stringify(names.map((name) => name + '-engine-compared'))) faults.push('the rows are ' + rows.join(', '));
          const pane = document.querySelector('#engines-view > .page');
          if (pane.scrollWidth > pane.clientWidth + 1) faults.push('the view scrolls sideways');
          // The window's own scroller is clipped (page.css); what could still run past its edge is the view's content.
          for (const element of document.querySelectorAll('#engines-view *')) {
            if (!region.contains(element) && element.getClientRects().length && element.getBoundingClientRect().right > innerWidth + 0.5)
              faults.push((element.id || element.className) + ' runs past the window\'s edge');
          }
          const box = region.getBoundingClientRect();
          if (box.left < -0.5 || box.right > innerWidth + 0.5) faults.push('the table leaves the window');
          for (const cell of table.querySelectorAll('th, td')) {
            const rect = cell.getBoundingClientRect();
            if (rect.width < 72) faults.push('"' + cell.textContent + '" stands in a column ' + Math.round(rect.width) + ' px wide');
            for (const words of [cell, ...cell.querySelectorAll('*')]) {
              if (words.clientWidth > 0 && (words.scrollWidth > words.clientWidth + 1 || words.scrollHeight > words.clientHeight + 1)) faults.push('"' + words.textContent + '" is cut');
            }
          }
          return faults;
        })
        """;

    // The scroll that the last key or tilt began, once it has settled.
    private const string SettledScroll = """
        new Promise((done) => {
          const region = document.getElementById('engine-comparison');
          let last = -1, still = 0;
          const tick = () => {
            still = region.scrollLeft === last ? still + 1 : 0;
            last = region.scrollLeft;
            if (still > 5) done([region.scrollLeft, region.scrollWidth - region.clientWidth]); else requestAnimationFrame(tick);
          };
          requestAnimationFrame(tick);
        })
        """;

    // Each engine's first five cells as its description in the delivered view says them: its label and kind, cost,
    // privacy, speed, and its languages by the names the view gives them, else by their stored names.
    private static string[][] Described(PageStep[] steps)
    {
        var view = JsonNode.Parse(steps.Last(step => step.Kind == "deliver" && (string?)JsonNode.Parse(step.Value)!["type"] == WindowMessages.ViewType).Value)!;
        var names = view["profiles"]!["languages"]!.AsArray().ToDictionary(language => (string)language!["id"]!, language => (string)language!["label"]!);
        return [.. view["engines"]!.AsArray().Select(engine => new[]
        {
            (string)engine!["label"]! + ((bool)engine["isLocal"]! ? "Local" : "Cloud"),
            (string)engine["rows"]!["cost"]!,
            (string)engine["rows"]!["privacy"]!,
            (string)engine["rows"]!["speed"]!,
            string.Join(", ", engine["languages"]!.AsArray().Select(code => names.GetValueOrDefault((string)code!, (string)code!))),
        })];
    }

    [Theory]
    [InlineData(1280, 800, false, false)]
    [InlineData(1280, 800, true, false)]
    [InlineData(800, 580, false, false)]
    [InlineData(800, 580, true, false)]
    [InlineData(1280, 800, false, true)]
    [InlineData(1280, 800, true, true)]
    [InlineData(800, 580, false, true)]
    [InlineData(800, 580, true, true)]
    public void Compare_all_shows_every_engine_readably_and_pressed_again_returns_the_detail_that_was_open(int width, int height, bool five, bool docked)
    {
        var (steps, _) = five ? EnginesListPageTests.Catalogue(docked) : EnginesListPageTests.Composition(docked);
        var seen = OperateAtCssViewport(width, height, [.. steps, Click("nav-engines")], "", page =>
        {
            var found = new List<string>();
            var names = page.Evaluate<string[]>("[...document.querySelectorAll('.engine-row')].map((row) => row.dataset.engine)");
            var opened = names[^1];
            page.ClickId(opened + "-engine-row");
            page.ClickId("compare-engines");
            found.AddRange(page.Evaluate<string[]>(Faults + "(" + JsonSerializer.Serialize(names) + ")"));
            var cells = page.Evaluate<string[][]>(
                "[...document.querySelectorAll('#engine-comparison tbody tr')].map((row) => [...row.cells].slice(0, 5).map((cell) => cell.textContent))");
            found.AddRange(JsonSerializer.Serialize(cells) == JsonSerializer.Serialize(Described(steps))
                ? [] : ["the cells say " + JsonSerializer.Serialize(cells)]);

            // Whatever the pane cannot hold is reached inside the table: by the keys from the button, and by the wheel.
            var (scroll, most) = Scroll(page.Evaluate<double[]>(SettledScroll));
            if (most > 0)
            {
                page.Key("Tab", 9);
                found.AddRange(page.Evaluate<string>("document.activeElement.id") == "engine-comparison" ? [] : ["Tab does not reach the table"]);
                for (var press = 0; press < 40 && scroll < most - 1; press++)
                {
                    page.Key("ArrowRight", 39);
                    (scroll, most) = Scroll(page.Evaluate<double[]>(SettledScroll));
                }

                found.AddRange(scroll >= most - 1 ? [] : [$"the keys scroll the table to {scroll} of {most} px"]);
                found.AddRange(page.Evaluate<string[]>("""
                    (() => { const region = document.getElementById('engine-comparison').getBoundingClientRect();
                      return [...document.querySelectorAll('#engine-comparison tr > :last-child')].filter((cell) => cell.getBoundingClientRect().right > region.right + 0.5)
                        .map((cell) => '"' + cell.textContent + '" stays out of reach'); })()
                    """));
                var middle = page.Evaluate<double[]>("(() => { const box = document.getElementById('engine-comparison').getBoundingClientRect(); return [box.left + box.width / 2, box.top + 24]; })()");
                page.WheelSideways(middle[0], middle[1], -2000);
                (scroll, _) = Scroll(page.Evaluate<double[]>(SettledScroll));
                found.AddRange(scroll <= 0.5 ? [] : [$"the wheel leaves the table at {scroll} px"]);
            }

            page.ClickId("compare-engines");
            var shown = page.Evaluate<string[]>("[...document.querySelectorAll('.engine-card[data-engine]')].filter((card) => card.getClientRects().length).map((card) => card.dataset.engine)");
            found.AddRange(shown.SequenceEqual([opened]) ? [] : ["back from the table, the details shown are " + string.Join(", ", shown)]);
            found.AddRange(page.Evaluate<string>("document.activeElement.id") == "compare-engines" ? [] : ["the focus left the button"]);
            found.AddRange(page.Evaluate<bool>("document.getElementById('engine-comparison').getClientRects().length === 0") ? [] : ["the table stays"]);

            // The keys alone open it and close it again.
            page.KeyWithText("Enter", 13, "\r");
            found.AddRange(page.Evaluate<string>("document.getElementById('compare-engines').getAttribute('aria-pressed')") == "true" ? [] : ["Enter does not open the table"]);
            page.KeyWithText("Enter", 13, "\r");
            found.AddRange(page.Evaluate<bool>("document.getElementById('engine-browser').getClientRects().length > 0") ? [] : ["Enter does not bring back the list"]);
            return (found, page.Intents());
        });

        Assert.True(seen.found.Count == 0, string.Join(Environment.NewLine, seen.found));
        Assert.Empty(seen.Item2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_lead_into_Engines_while_the_table_shows_opens_the_detail_it_is_about(bool five)
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Local.SetReady(false);
        rig.Settle();
        var models = WindowMessages.LocalModels(new LocalModelsState(false, false, 4 * 1024 * 1024, null, null), removing: false);
        IEnumerable<string> sent = five ? StandInEngineCatalogue.Messages(rig.Sent) : rig.Sent;
        var (lead, control, detail) = five ? ("use-cloud-provider-from-setup", "aurora-engine-row", (string?)null)
            : ("use-gemini-from-setup", "gemini-key", "gemini");

        var landed = OperateAtCssViewport(800, 580, [.. sent.Select(Deliver), Deliver(models), Click("nav-engines")], "", page =>
        {
            page.ClickId("compare-engines");
            page.ClickId("nav-session");
            var words = page.TextOf(lead);
            page.ClickId(lead);
            return (words, page.Evaluate<string>("document.activeElement.id"),
                page.Evaluate<bool>("document.getElementById('engine-comparison').getClientRects().length === 0"),
                page.Evaluate<string[]>("[...document.querySelectorAll('.engine-card[data-engine]')].filter((card) => card.getClientRects().length).map((card) => card.dataset.engine)"),
                page.Evaluate<bool>("(() => { const box = document.activeElement.getBoundingClientRect(); return box.top >= 0 && box.bottom <= innerHeight && box.left >= 0 && box.right <= innerWidth; })()"));
        });

        Assert.Equal(five ? "Use a cloud provider" : "Use Gemini", landed.words);
        Assert.Equal(control, landed.Item2);
        Assert.True(landed.Item3, "The table still shows.");
        if (detail is not null)
        {
            Assert.Equal([detail], landed.Item4);
        }

        Assert.True(landed.Item5, "The control the lead landed on lies outside the window.");
    }

    private static (double Scroll, double Most) Scroll(double[] measured) => (measured[0], measured[1]);
}

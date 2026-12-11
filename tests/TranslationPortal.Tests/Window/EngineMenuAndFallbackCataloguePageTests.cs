using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The chip's menu and the fallback banner on the stand-in catalogue of five engines: the menu lists every engine with
/// its kind and cause inside the window, chooses a ready one and leads an unready one to Engines (G1); after failures
/// under the engine in effect, the banner offers by name an engine that is ready, never one that is not, and nothing to
/// switch to when none is (G21). Operated with a real pointer.
/// </summary>
public sealed class EngineMenuAndFallbackCataloguePageTests
{
    private static string Key(string engine, bool stored) => new JsonObject
    {
        ["type"] = EngineMessages.CloudKeyType,
        ["engine"] = engine,
        ["stored"] = stored,
        ["checked"] = stored,
        ["lastFour"] = stored ? "QR56" : null,
        ["busy"] = false,
        ["feedback"] = null,
    }.ToJsonString();

    private static string Failed(int number) => WindowMessages.Entry(new TranscriptEntry(number, 3, Direction.Outgoing, "こんにちは", null,
        UtteranceOutcome.Failed, new StepFailure(FailureCause.EngineError, "The engine stopped with an error."), Engine: EngineName.Local));

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void The_menu_lists_all_five_with_kind_and_cause_inside_the_window_and_chooses_or_leads_each(int width, int height)
    {
        var (steps, selected) = EnginesListPageTests.Catalogue(docked: false);
        var seen = OperateAtCssViewport(width, height, steps, "", page =>
        {
            page.ClickId("engine-chip");
            var items = page.Evaluate<string[][]>("""
                [...document.querySelectorAll('#engine-menu .menu-item[id^="engine-menu-"]:not(#engine-menu-manage)')].map((item) => {
                  item.scrollIntoView({ block: 'nearest' });
                  const box = item.getBoundingClientRect();
                  const at = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                  const inside = box.top >= 0 && box.left >= 0 && box.bottom <= innerHeight + 0.5 && box.right <= innerWidth + 0.5;
                  return [item.id, item.querySelector('.tag').textContent, item.querySelector('.menu-cause')?.textContent ?? '',
                    String(inside && (at === item || item.contains(at)))];
                })
                """);
            // An engine without a key leads to its key field in Engines, the comparison closed, and selects nothing.
            page.Key("Escape", 0x1B);
            page.ClickId("nav-engines");
            page.ClickId("compare-engines");
            page.ClickId("engine-chip");
            page.ClickId("engine-menu-cirrus");
            var led = (page.Intents().Length, page.Evaluate<string>(
                "[document.getElementById('engines-view').hidden, document.getElementById('engine-comparison').hidden, " +
                "document.activeElement?.id].join(' ')"));
            page.ClickId("engine-chip");
            page.ClickId("engine-menu-aurora");
            return (items, page.Intents(), led.Item1, led.Item2);
        });

        Assert.Equal("local", selected);
        Assert.Equal(
            [
                ["engine-menu-local", "Local", "", "true"],
                ["engine-menu-aurora", "Cloud", "", "true"],
                ["engine-menu-brightwave", "Cloud", "Unchecked", "true"],
                ["engine-menu-cirrus", "Cloud", "No key", "true"],
                ["engine-menu-dovetail", "Cloud", "No key", "true"],
            ], seen.items);
        var intent = JsonNode.Parse(Assert.Single(seen.Item2))!;
        Assert.Equal("choose-engine", (string?)intent["name"]);
        Assert.Equal("aurora", (string?)intent["arguments"]!["engine"]);
        Assert.Equal(0, seen.Item3);
        Assert.Equal("false true cirrus-key", seen.Item4);
    }

    [Fact]
    public void After_failures_the_banner_offers_a_ready_engine_by_name_never_an_unready_one_and_none_when_none_is_ready()
    {
        var (steps, _) = EnginesListPageTests.Catalogue(docked: false);
        var view = steps.Last(step => step.Kind == "deliver" && (string?)JsonNode.Parse(step.Value)!["type"] == WindowMessages.ViewType).Value;
        var offered = OperateAtCssViewport(1280, 800, steps, "", page =>
        {
            string Offer()
            {
                page.Deliver(view);
                return page.Evaluate<bool>("document.getElementById('engine-fallback-switch').getClientRects().length > 0")
                    ? page.TextOf("engine-fallback-switch") : "";
            }

            page.Deliver(Failed(1));
            page.Deliver(Failed(2));
            var first = Offer();
            page.Deliver(Key("aurora", false));
            var second = Offer();
            page.Deliver(Key("brightwave", false));
            var none = Offer();
            var banner = page.Evaluate<bool>("document.getElementById('engine-fallback').getClientRects().length > 0");
            return (first, second, none, banner, page.Intents());
        });

        Assert.Equal("Switch to Aurora", offered.first);
        Assert.Equal("Switch to " + StandInEngineCatalogue.Providers[1].Label, offered.second);
        Assert.Equal("", offered.none);
        Assert.True(offered.banner, "The banner is gone when no other engine is ready.");
        Assert.Empty(offered.Item5);
    }
}

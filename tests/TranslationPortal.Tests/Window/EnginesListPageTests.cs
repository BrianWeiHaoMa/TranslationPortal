using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Engines as a list beside the chosen engine's detail, operated with a real pointer on the composition's two engines and
/// on the stand-in catalogue of five, at `1280 × 800` and `800 × 580`, idle and with the transcript docked: every row is
/// reached and chosen, the chosen detail's controls lie in the window or in the view's one scroll owner, nothing
/// overlaps, a cut word keeps its whole text on hover, and choosing a row selects nothing and moves no mark (G1).
/// </summary>
public sealed class EnginesListPageTests
{
    // What is wrong with the chosen engine's detail and the list around it, as the user now sees them.
    private const string Faults = """
        ((name) => {
          const faults = [];
          const card = document.getElementById(name + '-engine-card');
          if (!card || card.hidden) faults.push(name + ': its detail is not shown');
          for (const other of document.querySelectorAll('.engine-card')) {
            if (other !== card && !other.hidden) faults.push(name + ': ' + other.id + ' is shown beside it');
          }
          const row = document.getElementById(name + '-engine-row');
          if (row.getAttribute('aria-current') !== 'true') faults.push(name + ': its row is not marked as the one shown');
          const pane = document.querySelector('#engines-view > .page');
          if (pane.scrollWidth > pane.clientWidth + 1) faults.push(name + ': the view scrolls sideways');
          for (const owner of [document.getElementById('engine-list'), document.getElementById('engine-detail'), card]) {
            if (owner && getComputedStyle(owner).overflowY !== 'visible') faults.push(name + ': ' + owner.id + ' scrolls on its own');
          }
          const ids = ['select-' + name, name + '-key-label', name + '-key', 'save-' + name + '-key', 'replace-' + name + '-key', 'remove-' + name + '-key',
            'check-' + name + '-key', 'download-local-models', 'cancel-local-models-download', 'remove-local-models'];
          for (const control of ids.map((id) => card.querySelector('#' + id)).filter((element) => element && !element.hidden && element.getClientRects().length)) {
            control.scrollIntoView({ block: 'nearest' });
            const box = control.getBoundingClientRect();
            const at = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            if (!(at === control || control.contains(at))) faults.push(name + ': ' + control.id + ' is covered by ' + (at?.id || at?.className));
            if (box.top < 0 || box.left < 0 || box.bottom > innerHeight + 0.5 || box.right > innerWidth + 0.5) faults.push(name + ': ' + control.id + ' lies outside the window');
          }
          const rows = [...document.querySelectorAll('.engine-row')].map((item) => [item.id, item.getBoundingClientRect()]);
          rows.forEach(([id, a], index) => rows.slice(index + 1).forEach(([other, b]) => {
            if (a.left < b.right - 1 && b.left < a.right - 1 && a.top < b.bottom - 1 && b.top < a.bottom - 1) faults.push(id + ' overlaps ' + other);
          }));
          const detail = card.getBoundingClientRect();
          rows.forEach(([id, a]) => {
            if (a.left < detail.right - 1 && detail.left < a.right - 1 && a.top < detail.bottom - 1 && detail.top < a.bottom - 1) faults.push(id + ' overlaps the detail');
          });
          for (const words of document.querySelectorAll('.engine-row-name, .engine-row-readiness, .engine-row-summary')) {
            const box = words.getBoundingClientRect();
            const head = words.closest('.engine-row').getBoundingClientRect();
            if (box.right > head.right + 0.5) faults.push(words.textContent + ' spills out of its row');
            if (words.scrollWidth > words.clientWidth + 1 && words.title !== words.textContent) faults.push(words.textContent + ' is cut without its whole text on hover');
          }
          return faults;
        })
        """;

    [Theory]
    [InlineData(1280, 800, false, false)]
    [InlineData(1280, 800, true, false)]
    [InlineData(800, 580, false, false)]
    [InlineData(800, 580, true, false)]
    [InlineData(1280, 800, false, true)]
    [InlineData(1280, 800, true, true)]
    [InlineData(800, 580, false, true)]
    [InlineData(800, 580, true, true)]
    public void Every_engine_is_reached_and_chosen_and_its_detail_fits_without_selecting_it(int width, int height, bool five, bool docked)
    {
        var (steps, selected) = five ? Catalogue(docked) : Composition(docked);
        var (faults, intents, marked, chip) = OperateAtCssViewport(width, height, [.. steps, Click("nav-engines")], "", page =>
        {
            var found = new List<string>();
            if (docked)
            {
                found.AddRange(page.Evaluate<bool>("document.getElementById('live-transcript-dock').getClientRects().length > 0") ? [] : ["the transcript is not docked"]);
            }

            foreach (var name in page.Evaluate<string[]>("[...document.querySelectorAll('.engine-row')].map((row) => row.dataset.engine)"))
            {
                page.ClickId(name + "-engine-row");
                found.AddRange(page.Evaluate<string[]>(Faults + "(" + System.Text.Json.JsonSerializer.Serialize(name) + ")"));
            }

            return (found, page.Intents(),
                page.Evaluate<string[]>("[...document.querySelectorAll('.engine-row')].filter((row) => !row.querySelector('.engine-row-mark').hidden).map((row) => row.dataset.engine)"),
                page.TextOf("engine-name"));
        });

        Assert.Empty(faults);
        Assert.Empty(intents);
        Assert.Equal([selected], marked);
        Assert.Equal(selected == "local" ? "Local engine" : "Gemini", chip);
    }

    [Fact]
    public async Task The_mark_stays_on_the_engine_in_effect_while_another_prepares_and_a_details_Select_selects_its_own_engine()
    {
        var gemini = new ScriptedGeminiEngine();
        using var rig = new AppRig(gemini: gemini);
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-MARK"));
        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        rig.Settle();
        PageStep[] ready = [.. rig.Sent.Select(Deliver), Click("nav-engines")];

        var (selectIntent, focusedAfterRow) = OperateAtCssViewport(1280, 800, ready, "", page =>
        {
            page.ClickId("gemini-engine-row");
            var noIntent = page.Intents().Length;
            page.ClickId("select-gemini");
            return (page.Intents(), noIntent);
        });
        Assert.Equal(0, focusedAfterRow);
        var intent = JsonNode.Parse(Assert.Single(selectIntent))!;
        Assert.Equal("choose-engine", (string?)intent["name"]);
        Assert.Equal("gemini", (string?)intent["arguments"]!["engine"]);

        // Gemini chosen and preparing: the mark and the chip stay on the engine in effect.
        using var preparing = gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await preparing.Entered.WaitAsync(EventWait.Limit);
        rig.Settle();
        var marked = OperateAtCssViewport(800, 580, [.. rig.Sent.Select(Deliver), Click("nav-engines")], "", page =>
        {
            page.ClickId("gemini-engine-row");
            return (page.Evaluate<string[]>("[...document.querySelectorAll('.engine-row')].filter((row) => !row.querySelector('.engine-row-mark').hidden).map((row) => row.dataset.engine)"),
                page.TextOf("select-gemini"), page.TextOf("engine-name"), page.Intents());
        });
        Assert.Equal(["local"], marked.Item1);
        Assert.Equal("Preparing…", marked.Item2);
        Assert.Equal("Local engine", marked.Item3);
        Assert.Empty(marked.Item4);
    }

    [Fact]
    public void The_selected_engines_detail_is_shown_until_the_user_picks_another()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();
        var localSelected = rig.Sent.Count;
        // Gemini is selected elsewhere (the chip's menu) while Engines has not been opened.
        rig.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-SHOW"));
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        rig.Settle();
        Assert.Equal("gemini", (string)rig.View["engine"]!["name"]!);
        const string Shown = "[...document.querySelectorAll('.engine-card[data-engine]')].filter((card) => !card.hidden).map((card) => card.dataset.engine)";

        var followed = OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-engines")], "", page => page.Evaluate<string[]>(Shown));
        Assert.Equal(["gemini"], followed);

        var kept = OperateAtCssViewport(1280, 800, [.. rig.Sent.Take(localSelected).Select(Deliver), Click("nav-engines")], "", page =>
        {
            page.ClickId("local-engine-row");
            foreach (var message in rig.Sent.Skip(localSelected))
            {
                page.Deliver(message);
            }

            return (page.Evaluate<string[]>(Shown),
                page.Evaluate<string[]>("[...document.querySelectorAll('.engine-row')].filter((row) => !row.querySelector('.engine-row-mark').hidden).map((row) => row.dataset.engine)"));
        });
        Assert.Equal(["local"], kept.Item1);
        Assert.Equal(["gemini"], kept.Item2);
    }

    // The composition's two engines: Gemini in effect with a key; the local engine as the rig gives it.
    internal static (PageStep[] Steps, string Selected) Composition(bool docked)
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-TWO2"));
        if (docked)
        {
            Assert.True((bool)rig.PageAsks("translating")["accepted"]!);
        }

        rig.Settle();
        return ([.. rig.Sent.Select(Deliver)], (string)rig.View["engine"]!["name"]!);
    }

    // The stand-in catalogue of five around the composition's local engine, which is in effect.
    internal static (PageStep[] Steps, string Selected) Catalogue(bool docked)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        if (docked)
        {
            Assert.True((bool)rig.PageAsks("translating")["accepted"]!);
        }

        rig.Settle();
        Assert.Equal("local", (string)rig.View["engine"]!["name"]!);
        return ([.. StandInEngineCatalogue.Messages(rig.Sent).Select(Deliver)], "local");
    }
}

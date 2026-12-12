using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Engines' detail places selecting and readying actions at the same structural spot whichever engine is chosen — local
/// or cloud, ready or not — with the detail ending in its actions footer and reached without scrolling past unrelated
/// text (G1, G2, G3).
/// </summary>
public sealed class EnginesDetailActionsPageTests
{
    private static string Models(bool ready) =>
        WindowMessages.LocalModels(new LocalModelsState(ready, ready, 4L * 1024 * 1024, null, null), removing: false);

    private static string Key(bool stored, bool isChecked) => new JsonObject
    {
        ["type"] = EngineMessages.CloudKeyType,
        ["engine"] = "gemini",
        ["stored"] = stored,
        ["checked"] = stored && isChecked,
        ["lastFour"] = stored ? "1234" : null,
        ["busy"] = false,
        ["feedback"] = null,
    }.ToJsonString();

    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    public void Local_and_cloud_details_keep_selecting_and_readying_actions_at_the_same_place(int width, int height, bool ready)
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        if (!ready)
        {
            rig.Local.SetReady(false);
        }

        rig.PageLoaded();
        if (ready)
        {
            rig.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-1234"));
        }

        rig.Settle();
        PageStep[] steps = [.. rig.Sent.Select(Deliver), Deliver(Models(ready)), Deliver(Key(ready, isChecked: ready)), Click("nav-engines")];

        var seen = OperateAtCssViewport(width, height, steps, "", page =>
        {
            JsonObject Measure(string engine)
            {
                page.ClickId(engine + "-engine-row");
                return page.Evaluate<JsonObject>($$"""
                    (() => {
                      const pane = document.querySelector('#engines-view > .page');
                      pane.scrollTop = 0;
                      const card = document.getElementById('{{engine}}-engine-card');
                      const head = card.querySelector('.card-head');
                      const actions = card.querySelector('.engine-actions');
                      const selectEl = card.querySelector('#select-{{engine}}:not([hidden]), #select-{{engine}}-badge:not([hidden])');
                      const visibleChildren = [...card.children].filter((el) => !el.hidden && el.getClientRects().length);
                      const lastChildIsActions = visibleChildren[visibleChildren.length - 1] === actions;
                      const actionButtons = [...actions.querySelectorAll('button')].filter((b) => !b.hidden && b.getClientRects().length).map((b) => b.id);
                      const midButtons = [...card.querySelectorAll('.engine-details button')].filter((b) => !b.hidden && b.getClientRects().length && !b.classList.contains('hardware-disclosure')).map((b) => b.id);
                      const headBox = head.getBoundingClientRect();
                      const selectBox = selectEl ? selectEl.getBoundingClientRect() : null;
                      const actionsBox = actions.getBoundingClientRect();
                      const cardBox = card.getBoundingClientRect();
                      return {
                        headTop: headBox.top,
                        selectInHead: Boolean(selectEl && head.contains(selectEl)),
                        selectVisibleAtTop: Boolean(selectBox && selectBox.top >= 0 && selectBox.bottom <= innerHeight + 0.5),
                        selectTop: selectBox ? selectBox.top : null,
                        actionsShown: !actions.hidden && actions.getClientRects().length > 0,
                        lastChildIsActions,
                        actionButtons,
                        midButtons,
                        actionsNearFoot: Math.abs((cardBox.bottom - parseFloat(getComputedStyle(card).paddingBottom)) - actionsBox.bottom) <= 1.5,
                      };
                    })()
                    """);
            }

            var local = Measure("local");
            var gemini = Measure("gemini");

            // Operate Replace and Cancel in Gemini's footer with a real pointer when ready.
            var replaceWorked = true;
            if (ready)
            {
                page.ClickId("replace-gemini-key");
                replaceWorked = page.Evaluate<bool>("!document.getElementById('gemini-key-form').hidden && document.activeElement.id === 'gemini-key'");
                page.ClickId("cancel-gemini-key-replacement");
                replaceWorked = replaceWorked && page.Evaluate<bool>("document.getElementById('gemini-key-form').hidden && !document.getElementById('replace-gemini-key').hidden");
            }

            return (local, gemini, replaceWorked);
        });

        foreach (var (name, info) in new[] { ("local", seen.local), ("gemini", seen.gemini) })
        {
            Assert.True((bool)info["actionsShown"]!, $"{name} has no visible .engine-actions footer (ready={ready}).");
            Assert.True((bool)info["lastChildIsActions"]!, $"{name} detail does not end in .engine-actions (ready={ready}).");
            Assert.True((bool)info["actionsNearFoot"]!, $"{name} .engine-actions is not at the foot of its card (ready={ready}).");
            Assert.Empty(info["midButtons"]!.AsArray());
            Assert.NotEmpty(info["actionButtons"]!.AsArray());
            if (ready)
            {
                Assert.True((bool)info["selectInHead"]!, $"{name} Select/Selected is not in the detail head.");
                Assert.True((bool)info["selectVisibleAtTop"]!, $"{name} Select/Selected is not reachable without scrolling.");
            }
        }

        Assert.True(Math.Abs((double)seen.local["headTop"]! - (double)seen.gemini["headTop"]!) <= 1.5,
            "Local and Gemini detail heads do not start at the same vertical position.");
        if (ready)
        {
            Assert.True(Math.Abs((double)seen.local["selectTop"]! - (double)seen.gemini["selectTop"]!) <= 1.5,
                "Local and Gemini selecting controls do not sit at the same vertical position.");
        }

        Assert.True(seen.replaceWorked, "Replace/Cancel in Gemini's footer did not operate cleanly.");
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_one_primary_button_on_Engines_is_the_selected_unready_engines_readying_button_and_clears_once_ready(int width, int height)
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.Local.SetReady(false);
        rig.PageLoaded();
        rig.Settle();
        var localUnreadyView = rig.View.ToJsonString();

        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();
        var geminiUnreadyView = rig.View.ToJsonString();

        rig.Gemini.SetReady(true);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini" && (bool)view["engine"]!["ready"]!);
        var geminiReadyView = rig.View.ToJsonString();

        rig.Local.SetReady(true);
        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "local" && (bool)view["engine"]!["ready"]!);
        var localReadyView = rig.View.ToJsonString();

        OperateAtCssViewport(width, height, [Deliver(localUnreadyView), Deliver(Models(false)), Deliver(Key(false, false)), Click("nav-engines")], "", page =>
        {
            string[] Primaries() => page.Evaluate<string[]>(
                "[...document.querySelectorAll('#engines-view button.btn-primary')].map(b => b.id).sort()");

            // Local selected and unready -> download-local-models is the sole primary; inspecting Gemini adds none.
            Assert.Equal(["download-local-models"], Primaries());
            page.ClickId("gemini-engine-row");
            Assert.Equal(["download-local-models"], Primaries());

            // Gemini selected and unready -> save-gemini-key is the sole primary; Local's download is demoted.
            page.Deliver(geminiUnreadyView);
            Assert.Equal(["save-gemini-key"], Primaries());
            page.ClickId("local-engine-row");
            Assert.Equal(["save-gemini-key"], Primaries());

            // Gemini selected and ready (checked or unchecked) -> no primary readying button anywhere on Engines.
            page.Deliver(Key(true, isChecked: false));
            page.Deliver(geminiReadyView);
            Assert.Empty(Primaries());
            page.Deliver(Key(true, isChecked: true));
            Assert.Empty(Primaries());

            // Local selected and ready, Gemini unready -> no primary readying button anywhere on Engines.
            page.Deliver(Models(true));
            page.Deliver(Key(false, isChecked: false));
            page.Deliver(localReadyView);
            page.ClickId("gemini-engine-row");
            Assert.Empty(Primaries());
            return true;
        });
    }
}

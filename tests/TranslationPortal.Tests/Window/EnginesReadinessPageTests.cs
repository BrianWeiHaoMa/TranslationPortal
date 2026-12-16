using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Engines cards while an engine is not ready, and their removals and comparison: no Select on a card that cannot
/// serve, its readying action in the card's action row, Enter still submitting the key, removals asked inline first,
/// where the local models run once loaded, and the rows that tell the engines apart (G1, G2, G3, G21, P4, P5, R3).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EnginesReadinessPageTests
{
    private const string Candidate = "synthetic-readiness-key-Q7R8";
    private const string OpenEngines = "nav-engines";

    [Fact]
    public void A_card_that_is_not_ready_shows_no_Select_and_leads_its_action_row_with_what_readies_it()
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(gemini: new ScriptedGeminiEngine(), openLocalModels: path => Open(path, source), scriptedCloud: true);
        app.MakeEverythingPresent();
        app.PageLoaded();

        // One engine's detail is shown at a time: each is chosen in the list before its row is read.
        // Only the selected unready engine's readying button is primary; an unselected engine's stays plain.
        var neither = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"),
            Inspect(new { Action = "action-row", Card = "gemini-engine-card", Lead = "save-gemini-key", Primary = false }), Click("local-engine-row"),
            Inspect(new { Action = "action-row", Card = "local-engine-card", Lead = "download-local-models", Primary = true })], Inspection);
        Assert.True(neither.IsHidden("select-gemini"));
        Assert.False(neither.IsHidden("save-gemini-key"));
        Assert.True(neither.IsShown("download-local-models"));
        // The saved choice keeps its Selected words, not a button, though it cannot serve yet.
        Assert.True(neither.IsHidden("select-local"));
        Assert.False(neither.IsHidden("select-local-badge"));
        Assert.Equal("Selected", neither.TextOf("select-local-badge"));

        // A key saved while Local is not ready selects Gemini; Local's card then offers only its download.
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var geminiChosen = Run([.. app.Sent.Select(Deliver), Click(OpenEngines)]);
        Assert.True(geminiChosen.IsHidden("select-local"));
        Assert.False(geminiChosen.IsHidden("download-local-models"));
        Assert.True(geminiChosen.IsHidden("save-gemini-key"));

        // Once the models are downloaded, Local can be selected.
        Assert.True(Ask(app, "download-local-models", 901));
        WaitFor(app, state => (bool)state["ready"]!);
        var bothReady = Run([.. app.Sent.Select(Deliver), Click(OpenEngines)]);
        Assert.False(bothReady.IsHidden("select-local"));
        Assert.False(bothReady.IsDisabled("select-local"));
        Assert.Equal("Select", bothReady.TextOf("select-local"));
    }

    [Fact]
    public void The_key_form_keeps_Check_and_save_key_as_its_own_submit_button_so_Enter_submits_the_key()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(OpenEngines), TypeIn("gemini-key", Candidate),
            Inspect(new { Action = "enter-submits" })], Inspection);

        var intent = Assert.Single(Intents(page));
        Assert.Equal("enter-cloud-key", (string?)intent["name"]);
    }

    [Fact]
    public void Removing_the_local_models_waits_for_an_inline_answer_with_Keep_focused_and_Escape_keeping_them()
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 900));
        var ready = WaitFor(app, state => (bool)state["ready"]!);
        PageStep[] shown = [.. app.Sent.Select(Deliver), Deliver(ready.ToJsonString()), Click(OpenEngines), Click("remove-local-models")];

        var asked = Run(shown);
        Assert.Empty(Intents(asked));
        Assert.True(asked.IsShown("local-remove-confirm"));
        Assert.Equal("keep-local-models", asked.FocusedId);
        Assert.Contains("Remove the 2.6 MB of local models? Getting them back is a new download.", asked.TextOf("local-remove-question"), StringComparison.Ordinal);

        var escaped = Run([.. shown, PressKey("keep-local-models", "Escape")]);
        Assert.Empty(Intents(escaped));
        Assert.False(escaped.IsShown("local-remove-confirm"));
        Assert.Equal("remove-local-models", escaped.FocusedId);

        var kept = Run([.. shown, Click("keep-local-models")]);
        Assert.Empty(Intents(kept));
        Assert.False(kept.IsShown("local-remove-confirm"));

        var confirmed = Run([.. shown, Click("confirm-remove-local-models")]);
        Assert.Equal("remove-local-models", (string?)Assert.Single(Intents(confirmed))["name"]);
    }

    [Fact]
    public void Removing_the_key_waits_for_an_inline_answer_with_Keep_focused_and_Escape_keeping_it()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        app.Settle();
        PageStep[] shown = [.. app.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click("remove-gemini-key")];

        var asked = Run(shown);
        Assert.Empty(Intents(asked));
        Assert.True(asked.IsShown("gemini-remove-confirm"));
        Assert.Equal("keep-gemini-key", asked.FocusedId);

        var escaped = Run([.. shown, PressKey("keep-gemini-key", "Escape")]);
        Assert.Empty(Intents(escaped));
        Assert.False(escaped.IsShown("gemini-remove-confirm"));
        Assert.Equal("remove-gemini-key", escaped.FocusedId);

        var kept = Run([.. shown, Click("keep-gemini-key")]);
        Assert.Empty(Intents(kept));

        var confirmed = Run([.. shown, Click("confirm-remove-gemini-key")]);
        Assert.Equal("remove-cloud-key", (string?)Assert.Single(Intents(confirmed))["name"]);
    }

    // G2: the detail says where the last successful load placed the models; a new graphics-card attempt is asked for
    // through `Try card on next load` when the host's policy offers one (LocalComputeChoicePageTests), not by a restart.
    [Theory]
    [InlineData(null, "")]
    [InlineData(LocalModelsHardware.GraphicsCard, "Graphics card")]
    [InlineData(LocalModelsHardware.ProcessorWithoutCard, "Processor · no supported graphics card")]
    [InlineData(LocalModelsHardware.ProcessorAfterCardFailed, "Processor · the graphics card could not be used")]
    [InlineData(LocalModelsHardware.ProcessorByChoice, "Processor · your choice")]
    public void The_local_card_says_where_the_last_load_ran_once_it_settled_and_the_header_chip_never_does(LocalModelsHardware? runningOn, string words)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var total = 5_583_457_484L;
        var loaded = WindowMessages.LocalModels(new LocalModelsState(true, true, total, null, null), removing: false, total, runningOn);

        // The view's lede can push the hint below the first screen; it is read after a scroll.
        var page = Run([.. app.Sent.Select(Deliver), Deliver(loaded), Click(OpenEngines), .. runningOn is null ? Array.Empty<PageStep>() : [Reveal("local-last-load-field")]]);

        Assert.Equal(runningOn is not null, page.IsShown("local-last-load-field"));
        Assert.Equal(words, page.TextOf("local-last-load"));
        // One set's own state carries no processing policy: no choice and no attempt is offered from it.
        Assert.False(page.IsShown("try-card-on-next-load"));
        Assert.False(page.IsShown("local-processing-field"));

        Assert.DoesNotMatch("Processor|Graphics card", page.TextOf("engine-chip"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Both_cards_tell_the_engines_apart_in_their_rows_price_only_the_cloud_and_fit_sideways(int width, int height)
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(gemini: new ScriptedGeminiEngine(), openLocalModels: path => Open(path, source));
        app.PageLoaded();

        var page = RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click(OpenEngines), Inspect(new { Action = "sideways" })], Inspection);

        const string Rows = "Models|Get ready|Speed|Cost|What leaves this PC";
        var local = page.TextOf("local-engine-card");
        Assert.Equal(["Get ready", "Speed", "Cost", "What leaves this PC"], Regex.Matches(local, Rows).Select(match => match.Value));
        Assert.DoesNotMatch(@"[$€£¥]|\d\s*(USD|EUR|GBP|dollars?|cents?)\b|\bprice", local);

        // The cloud engine names its models and gives a ballpark of what an hour costs, so the user can tell what a call will charge.
        var gemini = page.TextOf("gemini-engine-card");
        Assert.Equal(["Models", "Get ready", "Speed", "Cost", "What leaves this PC"], Regex.Matches(gemini, Rows).Select(match => match.Value));
        foreach (var text in new[] { local, gemini })
        {
            Assert.DoesNotContain("Languages offered", text, StringComparison.Ordinal);
        }

        foreach (var part in new[] { "Free tier", "limited per model", "voice can run out first", "Google AI Studio", "roughly $0.40 an hour", "charged by Google", "outside the EEA, the UK and Switzerland", "improve its products", "send nothing personal", "aistudio.google.com" })
        {
            Assert.Contains(part, gemini, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("about 300 utterances a day", gemini, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\b\d+\s+utterances?\s+a\s+day\b", gemini);

        Assert.Contains("GeForce RTX 4080 (16 GB)", page.TextOf("local-model-hardware"), StringComparison.Ordinal);
    }

    private static JsonObject[] Intents(PageRun page) => page.Posted.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == "intent").ToArray();

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const box = element => element.getBoundingClientRect();

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        function inspectPage(expected) {
          const { Action } = expected;
          if (Action === 'action-row') {
            const row = byId(expected.Card).querySelector('.engine-actions');
            const shown = [...row.querySelectorAll('button')].filter(isRenderedVisible);
            check(shown.length > 0 && shown[0].id === expected.Lead, expected.Card + ' leads its action row with ' + (shown[0]?.id || 'nothing'));
            check(shown[0].classList.contains('btn-primary') === expected.Primary, expected.Lead + (expected.Primary ? ' is not' : ' should not be') + ' the primary action');
          } else if (Action === 'enter-submits') {
            const form = byId('gemini-key-form');
            const save = byId('save-gemini-key');
            // Implicit submission presses the form's first submit button: Enter in the key field reaches it only so.
            const first = [...form.elements].find(element => element.type === 'submit');
            check(byId('gemini-key').form === form && save.form === form && first === save, 'Check and save key is not the key form’s default button');
            form.requestSubmit();
          } else if (Action === 'sideways') {
            const pane = document.querySelector('#engines-view > .page');
            check(pane.scrollWidth <= pane.clientWidth + 1, 'The Engines view scrolls sideways');
            for (const card of document.querySelectorAll('.engine-card')) {
              check(card.scrollWidth <= card.clientWidth + 1, card.id + ' overflows sideways');
              for (const element of card.querySelectorAll('dt, dd, button, p')) {
                if (!isRenderedVisible(element)) continue;
                const c = box(card);
                const e = box(element);
                check(e.left >= c.left - 0.5 && e.right <= c.right + 0.5, element.id || element.textContent.slice(0, 30) + ' leaves ' + card.id);
              }
            }
          } else {
            throw new Error('Unknown inspection ' + Action);
          }
        }
        """;
}

using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Engines view's two cards once an engine is ready: the stored key's last four characters whole and shown once at
/// every admitted size, its checked or unchecked mark, the replace-key form opening only when asked for, while a check
/// runs or after a rejection, key answers confirmed in a toast and refused in the card, and the whole view fitting
/// `1280 × 800` with a key stored and the models downloaded (G3, P5).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EnginesCardsPageTests
{
    private const string LastFour = "MWQW";
    private const string Candidate = "synthetic-key-only-for-tests-" + LastFour;
    private const string Replacement = "synthetic-replacement-only-for-tests-WMWM";
    private const string OpenEngines = "nav-engines";

    [Theory]
    [InlineData("retry")]
    [InlineData("replace")]
    [InlineData("remove")]
    public void Unreadable_key_survives_page_loss_and_only_the_deliberate_action_recovers_it(string action)
    {
        using var folder = new ScratchFolder();
        var path = folder.File("gemini.key");
        byte[] original = [0xA5, 1];
        File.WriteAllBytes(path, original);
        var requests = 0;
        var protection = new KeyProtection();
        using var rig = new AppRig(storage: folder, openProductionKeys: root => CloudKeys.Open(root, GeminiProvider.Keys,
            (request, _) =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Interlocked.Increment(ref requests);
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
            }, protection));
        rig.PageLoaded();
        if (action != "replace")
        {
            Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        }
        rig.PageFails();
        var from = rig.Sent.Count;
        rig.PageLoaded();
        PageStep[] card = [.. rig.Sent.Skip(from).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")];
        var page = Run(card);
        Assert.Contains("can't read", page.TextOf("gemini-key-status"), StringComparison.OrdinalIgnoreCase);
        Assert.True(page.IsHidden("gemini-key-form"));
        Assert.True(page.IsHidden("gemini-stored-key-box"));
        Assert.True(page.IsHidden("check-gemini-key"));
        Assert.True(page.IsHidden("select-gemini"));
        Assert.False(page.IsHidden("retry-gemini-key"));
        Assert.False(page.IsHidden("replace-gemini-key"));
        Assert.False(page.IsHidden("remove-gemini-key"));
        if (action != "replace")
        {
            Assert.Equal("Key unreadable", page.TextOf("engine-readiness"));
            Assert.Contains("can't read", page.TextOf("setup-engine-state"), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(0, requests);
        protection.Fails = false;
        var clicked = action switch
        {
            "retry" => Run([.. card, Click("retry-gemini-key")]),
            "replace" => Run([.. card, Click("replace-gemini-key"), TypeIn("gemini-key", Replacement), Click("save-gemini-key")]),
            _ => Run([.. card, Click("remove-gemini-key"), Click("confirm-remove-gemini-key")]),
        };
        var intent = Assert.Single(Intents(clicked));
        Assert.Equal(action + "-cloud-key", (string?)intent["name"]);
        Assert.Equal(action == "replace" ? 2 : 1, intent["arguments"]!.AsObject().Count);
        var beforeChange = rig.Sent.Count;
        rig.PageSays(intent.ToJsonString());
        rig.Settle();
        Assert.Equal(action == "replace" ? 1 : 0, requests);
        Assert.Equal(EngineName.Gemini, rig.Settings.Current.Engine);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var recovered = Run([.. rig.Sent.Skip(from).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
        Assert.True(recovered.IsHidden("retry-gemini-key"));
        Assert.Equal(action == "remove", !recovered.IsHidden("gemini-key-form"));
        Assert.Equal(action switch
        {
            "retry" => "Ready",
            "replace" => "Unchecked",
            _ => "Gemini is not ready: no API key is stored.",
        }, recovered.TextOf("setup-engine-state"));
        if (action == "remove")
        {
            Assert.False(File.Exists(path));
            // Removal changes the reason even though Gemini was already unavailable.
            var beforeView = rig.Sent.Skip(beforeChange).Select(text => JsonNode.Parse(text)!)
                .TakeWhile(message => (string?)message["type"] != WindowMessages.ViewType);
            var key = beforeView.Last(message => (string?)message["type"] == EngineMessages.CloudKeyType);
            Assert.False((bool)key["unreadable"]!);
        }
        else
        {
            Assert.Equal(action == "retry" ? original : new byte[] { 0xA5, 0 }, File.ReadAllBytes(path));
            Assert.DoesNotContain(rig.Sent, message => message.Contains(Replacement, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(964, 800, false)]
    [InlineData(964, 800, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void The_stored_key_shows_its_last_four_characters_whole_and_once_at_every_admitted_size(int width, int height, bool translating)
    {
        // Translating docks the transcript: a strip under the view below 1080 wide, a column beside it from there.
        var dock = !translating ? "none" : width < 1080 ? "strip" : "beside";
        var page = RunAtCssViewport(width, height, [
            .. StoredKey(GeminiKeyCheckResult.Accepted, translating), Click(OpenEngines), Click("gemini-engine-row"), Reveal("gemini-key-mask"),
            Inspect(new { Action = "dock", Dock = dock }),
            Inspect(new { Action = "last-four", LastFour, Hidden = Candidate[..^4] }),
        ], Inspection);
        Assert.Equal("Checked with Google", page.TextOf("gemini-key-status"));
    }

    [Fact]
    public void An_unchecked_key_is_said_once_and_marked_by_more_than_the_colour_of_its_words()
    {
        var page = RunAtCssViewport(800, 580, [
            .. StoredKey(GeminiKeyCheckResult.Unchecked), Click(OpenEngines), Click("gemini-engine-row"), Reveal("gemini-key-status"),
            Inspect(new { Action = "unchecked-mark" }),
        ], Inspection);
        Assert.Equal("Google could not confirm this key", page.TextOf("gemini-key-status"));
        Assert.True(page.IsHidden("gemini-key-feedback"));
    }

    [Fact]
    public void With_no_key_stored_the_entry_form_stands_open()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
        Assert.False(page.IsHidden("gemini-key-form"));
        Assert.True(page.IsHidden("replace-gemini-key"));
        Assert.True(page.IsHidden("cancel-gemini-key-replacement"));
        Assert.True(page.IsHidden("gemini-stored-key-box"));
        Assert.Equal("No API key stored.", page.TextOf("gemini-key-status"));
    }

    [Fact]
    public void Replace_opens_the_form_which_stays_open_while_checking_and_after_a_rejection_and_folds_on_acceptance()
    {
        var engine = new ScriptedGeminiEngine();
        using var rig = new AppRig(gemini: engine);
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(900, Candidate));

        PageStep[] stored = [InstallPageTimers(), .. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")];
        var collapsed = RunAtCssViewport(1280, 800, stored);
        Assert.True(collapsed.IsHidden("gemini-key-form"));
        Assert.False(collapsed.IsHidden("replace-gemini-key"));
        Assert.False(collapsed.IsHidden("remove-gemini-key"));
        Assert.Empty(ToastsShown(collapsed));

        PageStep[] opened = [.. stored, Click("replace-gemini-key")];
        var asked = Run(opened);
        Assert.False(asked.IsHidden("gemini-key-form"));
        Assert.True(asked.IsHidden("replace-gemini-key"));
        Assert.Equal("gemini-key", asked.FocusedId);

        // Cancel folds it again without asking anything.
        var cancelled = Run([.. opened, TypeIn("gemini-key", Replacement), Click("cancel-gemini-key-replacement")]);
        Assert.True(cancelled.IsHidden("gemini-key-form"));
        Assert.Empty(cancelled.FieldValues["gemini-key"]);
        Assert.Empty(Intents(cancelled));

        PageStep[] submit = [.. opened, TypeIn("gemini-key", Replacement), Click("save-gemini-key")];
        var checking = Run(submit);
        Assert.False(checking.IsHidden("gemini-key-form"));
        Assert.True(checking.IsDisabled("gemini-key"));
        Assert.True(checking.IsDisabled("save-gemini-key"));
        var intent = Assert.Single(Intents(checking));

        engine.Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged));
        var beforeRejection = rig.Sent.Count;
        rig.PageSays(intent.ToJsonString());
        var rejected = Run([.. submit, .. rig.Sent.Skip(beforeRejection).Select(Deliver), Reveal("gemini-key-feedback")]);
        Assert.False(rejected.IsHidden("gemini-key-form"));
        Assert.False(rejected.IsDisabled("gemini-key"));
        Assert.Contains("Google rejected this key, so it was not saved", rejected.TextOf("gemini-key-feedback"), StringComparison.Ordinal);
        Assert.Contains("is-error", rejected.Dom.Split("id=\"gemini-key-feedback\"")[0].Split('<')[^1], StringComparison.Ordinal);
        Assert.Equal(LastFour, rejected.TextOf("gemini-key-mask"));
        Assert.Equal("Checked with Google", rejected.TextOf("gemini-key-status"));
        Assert.Empty(ToastsShown(rejected));

        // A page reloaded after the rejection still says it in the card and offers Replace.
        var reloadAt = rig.Sent.Count;
        rig.PageFails();
        rig.PageLoaded();
        var reloaded = Run([InstallPageTimers(), .. rig.Sent.Skip(reloadAt).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
        Assert.Contains("Google rejected this key, so it was not saved", reloaded.TextOf("gemini-key-feedback"), StringComparison.Ordinal);
        Assert.False(reloaded.IsHidden("replace-gemini-key"));
        Assert.Empty(ToastsShown(reloaded));

        engine.Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved));
        // The reloaded page, which never saw the earlier page's intent ids, asks again.
        PageStep[] fresh = [InstallPageTimers(), .. rig.Sent.Skip(reloadAt).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"),
            Click("replace-gemini-key"), TypeIn("gemini-key", Replacement), Click("save-gemini-key")];
        var retry = Assert.Single(Intents(Run(fresh)));
        var beforeAcceptance = rig.Sent.Count;
        // The earlier page's rejection carried the same intent id, so wait for this answer itself.
        rig.PageSays(retry.ToJsonString());
        Assert.True(SpinWait.SpinUntil(() => rig.Sent.Skip(beforeAcceptance).Any(IsAnswer), EventWait.Limit));
        var accepted = Run([.. fresh, .. rig.Sent.Skip(beforeAcceptance).Select(Deliver)]);
        Assert.True(accepted.IsHidden("gemini-key-form"));
        Assert.Empty(accepted.FieldValues["gemini-key"]);
        Assert.True(accepted.IsHidden("gemini-key-feedback"));
        Assert.Equal("WMWM", accepted.TextOf("gemini-key-mask"));
        Assert.Equal("replace-gemini-key", accepted.FocusedId);
        Assert.Equal(["Gemini accepted the API key. The key was saved."], ToastsShown(accepted));

        // The same answer replayed to a reloaded page confirms nothing again and leaves no words in the card.
        var afterAcceptance = rig.Sent.Count;
        rig.PageFails();
        rig.PageLoaded();
        var replayed = Run([InstallPageTimers(), .. rig.Sent.Skip(afterAcceptance).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
        Assert.Empty(ToastsShown(replayed));
        Assert.True(replayed.IsHidden("gemini-key-feedback"));
        Assert.True(replayed.IsHidden("gemini-key-form"));
    }

    [Fact]
    public void A_removed_key_confirms_in_a_toast_and_a_failed_removal_is_said_in_the_card()
    {
        var engine = new ScriptedGeminiEngine { RemovalSucceeds = false };
        using var rig = new AppRig(gemini: engine);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(900, Candidate));

        PageStep[] remove = [InstallPageTimers(), .. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click("remove-gemini-key"), Click("confirm-remove-gemini-key")];
        var asked = Run(remove);
        Assert.True(asked.IsHidden("gemini-key-form"));
        var intent = Assert.Single(Intents(asked));

        var beforeFailure = rig.Sent.Count;
        rig.PageSays(intent.ToJsonString());
        var failed = Run([.. remove, .. rig.Sent.Skip(beforeFailure).Select(Deliver)]);
        Assert.Equal("The Gemini API key could not be removed.", failed.TextOf("gemini-key-feedback-text"));
        Assert.True(failed.IsHidden("gemini-key-form"));
        Assert.Equal("remove-gemini-key", failed.FocusedId);
        Assert.Empty(ToastsShown(failed));

        engine.RemovalSucceeds = true;
        var reloadAt = rig.Sent.Count;
        rig.PageFails();
        rig.PageLoaded();
        PageStep[] again = [InstallPageTimers(), .. rig.Sent.Skip(reloadAt).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click("remove-gemini-key"), Click("confirm-remove-gemini-key")];
        var retry = Assert.Single(Intents(Run(again)));
        var beforeRemoval = rig.Sent.Count;
        rig.PageSays(retry.ToJsonString());
        Assert.True(SpinWait.SpinUntil(() => rig.Sent.Skip(beforeRemoval).Any(IsAnswer), EventWait.Limit));
        var removed = Run([.. again, .. rig.Sent.Skip(beforeRemoval).Select(Deliver)]);
        Assert.Equal(["The Gemini API key was removed."], ToastsShown(removed));
        Assert.True(removed.IsHidden("gemini-key-feedback"));
        Assert.False(removed.IsHidden("gemini-key-form"));
        Assert.Equal("gemini-key", removed.FocusedId);
        Assert.Equal("No API key stored.", removed.TextOf("gemini-key-status"));
    }

    [Fact]
    public void With_a_key_stored_and_the_models_downloaded_the_view_fits_1280_by_800_and_scrolls_in_its_pane_at_800_by_580()
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(gemini: new ScriptedGeminiEngine(), openLocalModels: path => Open(path, source), scriptedCloud: true);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        Assert.True(Ask(app, "download-local-models", 901));
        WaitFor(app, state => (bool)state["ready"]!);
        PageStep[] ready = [.. app.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")];

        // Each engine's detail fits; the switch hint stands only in the detail of the ready engine not selected.
        var wide = RunAtCssViewport(1280, 800, [.. ready, Inspect(new { Action = "dock", Dock = "none" }), Inspect(new { Action = "fits", Hints = 0 }),
            Click("local-engine-row"), Inspect(new { Action = "fits", Hints = 1 })], Inspection);
        Assert.True(wide.IsHidden("local-model-hardware"));
        Assert.True(wide.IsHidden("gemini-key-form"));
        RunAtCssViewport(800, 580, [.. ready, Inspect(new { Action = "scrolls" })], Inspection);
    }

    private static PageStep[] StoredKey(GeminiKeyCheckResult check, bool translating = false)
    {
        var engine = new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(check, GeminiKeyChange.Saved)),
        };
        using var app = new AppRig(gemini: engine);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private static bool IsAnswer(string text) => (string?)JsonNode.Parse(text)?["type"] == "answer";

    private static JsonObject[] Intents(PageRun page) => page.Posted.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == "intent").ToArray();

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const box = element => element.getBoundingClientRect();

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        // Every element from the text's own up that clips its content must hold the text whole.
        function wholeInClippingAncestors(range, element) {
          const r = range.getBoundingClientRect();
          for (let up = element; up; up = up.parentElement) {
            const style = getComputedStyle(up);
            if (style.overflowX === 'visible' && style.overflowY === 'visible') continue;
            const c = box(up);
            if (r.left < c.left - 0.5 || r.right > c.right + 0.5 || r.top < c.top - 0.5 || r.bottom > c.bottom + 0.5) {
              return up.id || up.className;
            }
          }
          return '';
        }

        function textNodes(root) {
          const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
          const found = [];
          while (walker.nextNode()) found.push(walker.currentNode.nodeValue);
          return found;
        }

        function inspectPage(expected) {
          const { Action } = expected;
          if (Action === 'dock') {
            const dock = byId('live-transcript-dock');
            const pane = box(document.querySelector('[data-panel]:not([hidden]) > .page'));
            const placed = !isRenderedVisible(dock) ? 'none' : box(dock).left >= pane.right - 1 ? 'beside' : box(dock).top >= pane.bottom - 1 ? 'strip' : 'over';
            check(placed === expected.Dock, 'Expected the transcript dock ' + expected.Dock + ', found ' + placed);
          } else if (Action === 'last-four') {
            const mask = byId('gemini-key-mask');
            check(mask.textContent === expected.LastFour, 'The stored key shows ' + JSON.stringify(mask.textContent));
            check(isRenderedVisible(mask) && window.standInTextVisible(mask), 'The last four characters are not readable');
            const range = document.createRange();
            range.selectNodeContents(mask);
            const clipper = wholeInClippingAncestors(range, mask);
            check(clipper === '', 'The last four characters are cut by ' + clipper + ' at ' + innerWidth + 'x' + innerHeight);
            check(range.getBoundingClientRect().width >= 3 * parseFloat(getComputedStyle(mask).fontSize), 'The last four characters are squeezed');
            check(getComputedStyle(mask).textOverflow !== 'ellipsis', 'The stored key is drawn with an ellipsis');
            const shown = textNodes(document.body).join('\n');
            check(shown.split(expected.LastFour).length - 1 === 1, 'The last four characters appear ' + (shown.split(expected.LastFour).length - 1) + ' times');
            check(!document.documentElement.outerHTML.includes(expected.Hidden), 'More of the key than its last four reached the page');
            const card = byId('gemini-engine-card');
            check(card.scrollWidth <= card.clientWidth + 1, 'The Gemini card overflows sideways');
            const marks = (card.innerText.match(/\b(Un)?checked\b/gi) || []);
            check(marks.length === 1, 'The card says checked or unchecked ' + marks.length + ' times: ' + marks.join(', '));
          } else if (Action === 'unchecked-mark') {
            const status = byId('gemini-key-status');
            const words = getComputedStyle(status);
            const mark = getComputedStyle(status, '::before');
            check(mark.content !== 'none' && parseFloat(mark.width) >= 8, 'An unchecked key has no mark beside its words');
            check(mark.backgroundColor !== words.color, 'The unchecked mark is drawn in the colour of the words');
            check(mark.backgroundColor !== getComputedStyle(document.body).color, 'The unchecked mark is drawn in body-text colour');
            check(/url\(/.test(mark.maskImage || mark.webkitMaskImage), 'The unchecked mark has no shape of its own');
            const marks = (byId('gemini-engine-card').innerText.match(/\b(Un)?checked\b/gi) || []);
            check(marks.length === 1, 'The card says checked or unchecked ' + marks.length + ' times');
          } else if (Action === 'fits') {
            const pane = document.querySelector('#engines-view > .page');
            check(pane.scrollHeight <= pane.clientHeight, 'The Engines view scrolls: ' + pane.scrollHeight + ' > ' + pane.clientHeight);
            check(![...pane.querySelectorAll('.banner')].some(item => /Changing engines/.test(item.textContent)), 'The always-on Changing engines banner is back');
            // With both engines ready, the switch hint stands under the one that is not selected, uncut.
            const hints = [...pane.querySelectorAll('.engine-switch-hint')].filter(isRenderedVisible);
            check(hints.length === expected.Hints, 'The switch hint shows ' + hints.length + ' times');
            for (const note of hints) {
              check(!note.closest('.engine-card').classList.contains('is-selected'), 'The switch hint is under the selected engine');
              const n = box(note);
              const p = box(pane);
              check(n.top >= p.top && n.bottom <= p.bottom + 0.5, 'The switch hint is cut at ' + JSON.stringify(n));
            }
          } else if (Action === 'scrolls') {
            const pane = document.querySelector('#engines-view > .page');
            check(pane.scrollHeight > pane.clientHeight && /auto|scroll/.test(getComputedStyle(pane).overflowY),
              'The Engines view does not scroll in its pane at ' + innerWidth + 'x' + innerHeight);
            check(document.scrollingElement.scrollHeight <= innerHeight, 'The window scrolls instead of the pane');
          } else {
            throw new Error('Unknown inspection ' + Action);
          }
        }
        """;
}

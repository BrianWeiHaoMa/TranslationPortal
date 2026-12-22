using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's Translation context operated with real pointer and keys over the running composition: what the next
/// translations are given and where they go, each remembered utterance with its stamped languages, Forget removing one
/// utterance and never its transcript entry, and the transcript docked uncovered while it is open (G1, G2, G3, G16, G17,
/// G18, G24).
/// </summary>
public sealed class ConversationContextInspectorPageTests
{
    private const string Open = "conversation-context-open";

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Forget_by_pointer_and_keys_removes_one_utterance_keeps_the_transcript_and_moves_focus(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        Voice(app, "一つ目", "First");
        Voice(app, "二つ目", "Second");
        // The first two leave the transcript and stay remembered (G18, G24).
        Assert.True((bool)app.PageAsks(901, Intent.ClearTranscriptName)["accepted"]!);
        Voice(app, "三つ目", "Third");

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(Open);
            Assert.False(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.Equal("conversation-context-title", page.Evaluate<string>("document.activeElement.id"));
            AssertTranscriptDockedUncovered(page);
            Assert.Equal([1, 2, 3], Rows(page));
            Assert.Equal("You · Japanese → English", page.Evaluate<string>("document.querySelector('[data-number=\"2\"] .context-turn-meta').textContent"));
            AssertFits(page);

            // The middle one, whose transcript entry was cleared, by pointer: focus goes to the next row's Forget.
            page.ClickId("context-forget-2");
            page.Relay(app, 0);
            Assert.Equal([1, 3], Rows(page));
            Assert.Equal("context-forget-3", page.Evaluate<string>("document.activeElement.id"));
            Assert.Contains("transcript entry stays", page.Evaluate<string>("document.querySelector('.context-feedback').textContent"), StringComparison.Ordinal);

            // The last one, still in the transcript, by keys: its entry stays and focus goes to the remaining row.
            page.KeyWithText("Enter", 0x0D, "\r");
            page.Relay(app, 1);
            Assert.Equal([1], Rows(page));
            Assert.Equal("context-forget-1", page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal("Third", page.TextOf("entry-3-translated"));
            Assert.Empty(app.WithdrawnSent);

            page.Key("Escape", 0x1B);
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.Equal(Open, page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal("view-content", page.Evaluate<string>("document.getElementById('session-view').parentElement.className.split(' ')[0]"));
            return 0;
        });

        // The next translation is given only what was not forgotten, and no older turn comes back (G24).
        app.Hold();
        app.Steps.EndRecognize("四つ目");
        var given = app.Steps.EndTranslate("Fourth");
        Assert.Equal([new ConversationTurn(Direction.Outgoing, "一つ目", "First")], given.Conversation);
    }

    [Fact]
    public void An_empty_memory_shows_the_profile_alone_and_Close_returns_focus_to_the_card()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(Open);
            Assert.Equal("No remembered utterances.", Text(page, ".context-empty"));
            Assert.False(page.Evaluate<bool>("document.querySelector('.context-empty').hidden"));
            Assert.Equal("Both directions", Text(page, ".context-profile h3"));
            page.ClickId("conversation-context-close");
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.Equal(Open, page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(533, 387)]
    public void Speech_voiced_while_the_inspector_is_open_is_visible_when_acknowledged(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        var before = app.Sent.Count;
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人いる");
        app.Steps.EndTranslate("Two enemies on the right, watch out");
        app.Steps.EndSynthesize();
        var run = RunAtCssViewport(width, height,
            [.. app.Sent.Take(before).Select(Deliver), Click(Open), .. app.Sent.Skip(before).Select(Deliver)]);
        var post = run.AcknowledgmentIndex(1, (int)app.Entry(1)["revision"]!);
        Assert.True(run.TranslationVisibleWhenPosted[post]);
        Assert.Contains("conversation-context", run.VisibleIds);
    }

    [Fact]
    public void Split_profiles_same_language_and_a_preparing_engine_are_told_as_they_govern()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var view = app.View;
        var profiles = view["profiles"]!.AsObject();
        var items = profiles["items"]!.AsArray();
        var first = items[0]!.AsObject();
        var incoming = (JsonObject)first.DeepClone();
        incoming["id"] = "incoming-profile";
        incoming["name"] = "Echo";
        incoming["userLanguage"] = "en";
        incoming["callLanguage"] = "en";
        items.Add(incoming);
        profiles["incomingId"] = "incoming-profile";
        first["context"] = "";
        var engine = view["engine"]!.AsObject();
        var effective = (string)engine["name"]!;
        var other = view["engines"]!.AsArray().Select(each => each!.AsObject()).First(each => (string?)each["name"] != effective);
        engine["savedName"] = (string)other["name"]!;
        var context = ConversationContextMessages.Context(new ConversationContext(7,
            [new RetainedConversationTurn(4, Language.English, Language.Japanese, new ConversationTurn(Direction.Incoming, "Where did she go?", null))]));
        var updated = ConversationContextMessages.Context(new ConversationContext(8,
            [new RetainedConversationTurn(4, Language.English, Language.Japanese, new ConversationTurn(Direction.Incoming, "Where did she go?", "どこに行った？"))]));

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString()), Deliver(context)], "", page =>
        {
            page.ClickId(Open);
            var engineWords = Text(page, ".context-engine");
            Assert.Contains((string)engine["label"]!, engineWords, StringComparison.Ordinal);
            Assert.Contains((string)other["label"]! + " takes over once its preparation ends", engineWords, StringComparison.Ordinal);
            Assert.Equal(["Outgoing", "Incoming"], page.Evaluate<string[]>("Array.from(document.querySelectorAll('.context-profile h3'), (each) => each.textContent)"));
            Assert.Equal("No profile context.", Text(page, ".context-profile:first-child .context-note"));
            Assert.Equal("No translation for this direction: speech is shown, not voiced.", Text(page, ".context-profile:last-child .context-note"));
            Assert.Equal("Recognized only", Text(page, "[data-number=\"4\"] .is-translated"));
            page.ClickId("context-forget-4");
            page.Key("Tab", 0x09, shift: true);
            var focused = page.Evaluate<string>("document.activeElement.id");
            page.Deliver(updated);
            Assert.Equal("どこに行った？", Text(page, "[data-number=\"4\"] .is-translated"));
            Assert.Equal("Call · English → Japanese", Text(page, "[data-number=\"4\"] .context-turn-meta"));
            Assert.Equal(focused, page.Evaluate<string>("document.activeElement.id"));

            // Focus the user moved after pressing Forget stays where they put it when the utterance leaves.
            page.Evaluate<bool>("(document.getElementById('conversation-context-close').focus(), true)");
            page.Deliver(ConversationContextMessages.Context(new ConversationContext(9, [])));
            Assert.Equal("conversation-context-close", page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    [Fact]
    public void A_selection_that_empties_memory_sends_the_empty_context_before_the_view_that_names_it()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        Voice(app, "一つ目", "First");
        Assert.True(app.Settings.CreateProfile("Second", Language.English, Language.Japanese, "").IsSaved);
        app.Settle();
        var second = app.Settings.Current.Profiles.Single(profile => profile.Name == "Second").Id;
        var before = app.Sent.Count;
        Assert.True(app.Settings.SelectProfile(second).IsSaved);
        app.Settle();
        var after = app.Sent.Skip(before).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var emptied = after.FindIndex(message => (string?)message["type"] == ConversationContextMessages.ContextType && message["items"]!.AsArray().Count == 0);
        var named = after.FindIndex(message => (string?)message["type"] == "view" && (string?)message["profiles"]!["selectedId"] == second);
        Assert.True(emptied >= 0 && named > emptied, $"empty context at {emptied}, view at {named}");
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void Long_content_and_split_profiles_fit_horizontally_with_coherent_styling_and_contrast(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();

        var view = app.View.DeepClone().AsObject();
        var profiles = view["profiles"]!.AsObject();
        var items = profiles["items"]!.AsArray();
        var outgoing = items[0]!.AsObject();
        outgoing["name"] = "SquadCallWithoutSpaces_" + new string('A', 64);
        outgoing["context"] = "Keep callouts concise and natural.\n" + new string('X', 120);
        var incoming = (JsonObject)outgoing.DeepClone();
        incoming["id"] = "incoming-profile";
        incoming["name"] = "Partner desk";
        incoming["context"] = "";
        items.Add(incoming);
        profiles["incomingId"] = "incoming-profile";
        var engine = view["engine"]!.AsObject();
        var effective = (string)engine["name"]!;
        var other = view["engines"]!.AsArray().Select(each => each!.AsObject()).First(each => (string?)each["name"] != effective);
        engine["savedName"] = (string)other["name"]!;

        var context = ConversationContextMessages.Context(new ConversationContext(5,
        [
            new RetainedConversationTurn(1, Language.English, Language.Japanese,
                new ConversationTurn(Direction.Outgoing, "Check " + new string('z', 96) + " behind the building.", "建物の裏に敵が二人いるから気をつけて。")),
            new RetainedConversationTurn(2, Language.Japanese, Language.English,
                new ConversationTurn(Direction.Incoming, "了解、今そっちにウルト投げるから少し待ってて。", "Got it, throwing my ultimate over there right now.")),
            new RetainedConversationTurn(3, Language.Japanese, Language.English,
                new ConversationTurn(Direction.Incoming, "左の建物に入ったよ。", null)),
        ]));

        var report = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString()), Deliver(context)], ContrastInspection.Script, page =>
        {
            page.ClickId(Open);
            var faults = page.Evaluate<List<string>>(InspectorLayoutCheck);

            // Undocked on a desktop window, the dialog widens beyond 520 px up to 680 px while still fitting its scrim.
            var dialogWidth = page.Evaluate<double>("document.getElementById('conversation-context').getBoundingClientRect().width");
            if (width == 1280 && (dialogWidth <= 520 || dialogWidth > 680.5))
            {
                faults.Add($"undocked desktop dialog width was {dialogWidth:0.##} px, expected (520, 680]");
            }

            // While feedback is hidden, the dialog keeps exactly two grid rows (no wasted empty third row).
            var rowsHidden = page.Evaluate<int>("getComputedStyle(document.getElementById('conversation-context')).gridTemplateRows.trim().split(/\\s+/).length");
            if (rowsHidden != 2)
            {
                faults.Add($"expected 2 grid rows while feedback is hidden, got {rowsHidden}");
            }

            // Every visible word in the dialog meets >= 4.5:1 contrast in both themes.
            faults.AddRange(page.Evaluate<JsonElement[]>("tpContrast.words('#conversation-context :is(h2, h3, p, span, button)')")
                .Where(word => word.GetProperty("ratio").GetDouble() < 4.5)
                .Select(word => $"contrast < 4.5: {word}"));

            // Delivering a Forget refusal shows the error feedback banner in row 2 (3 grid rows) without horizontal overflow.
            page.ClickId("context-forget-1");
            var intent = JsonNode.Parse(Assert.Single(page.Intents()))!;
            page.Deliver(WindowMessages.Answer((long)intent["id"]!, IntentAnswer.No("Could not forget utterance because memory is busy.")));
            var rowsShown = page.Evaluate<int>("getComputedStyle(document.getElementById('conversation-context')).gridTemplateRows.trim().split(/\\s+/).length");
            if (rowsShown != 3)
            {
                faults.Add($"expected 3 grid rows while feedback is visible, got {rowsShown}");
            }

            if (!page.Evaluate<bool>("document.querySelector('#conversation-context .context-feedback').classList.contains('is-error')"))
            {
                faults.Add("refused Forget did not mark .context-feedback with .is-error");
            }

            faults.AddRange(page.Evaluate<List<string>>(InspectorLayoutCheck).Select(f => "with feedback: " + f));
            faults.AddRange(page.Evaluate<JsonElement[]>("tpContrast.words('#conversation-context .context-feedback')")
                .Where(word => word.GetProperty("ratio").GetDouble() < 4.5)
                .Select(word => $"feedback contrast < 4.5: {word}"));
            return faults;
        });

        Assert.True(report.Count == 0, string.Join("\n", report));
    }

    [Theory]
    [InlineData(533, 387, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(667, 325, ThemeChoice.Dark)]
    public void Docked_short_viewport_with_preparing_engine_and_refusal_keeps_Forget_reachable_and_unclipped(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        Voice(app, "一つ目の長い発話です", "First remembered utterance");
        Voice(app, "二つ目の長い発話です", "Second remembered utterance");
        Voice(app, "三つ目の長い発話です", "Third remembered utterance");

        var view = app.View.DeepClone().AsObject();
        var engine = view["engine"]!.AsObject();
        var effective = (string)engine["name"]!;
        var other = view["engines"]!.AsArray().Select(each => each!.AsObject()).First(each => (string?)each["name"] != effective);
        engine["savedName"] = (string)other["name"]!;

        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())], ContrastInspection.Script, page =>
        {
            var found = new List<string>();
            page.ClickId(Open);
            AssertTranscriptDockedUncovered(page);

            // Trigger a Forget refusal so .context-feedback.is-error is visible beside .context-head.
            page.ClickId("context-forget-1");
            var intent = JsonNode.Parse(Assert.Single(page.Intents()))!;
            page.Deliver(WindowMessages.Answer((long)intent["id"]!, IntentAnswer.No("Could not forget utterance because conversation memory is busy.")));

            // Tab to the first and last Forget buttons: each must be wholly visible, hit-testable, and keep unclipped focus outlines.
            foreach (var targetId in new[] { "context-forget-1", "context-forget-3" })
            {
                for (var i = 0; i < 20 && page.Evaluate<string>("document.activeElement.id") != targetId; i++)
                {
                    page.Key("Tab", 9);
                }

                if (page.Evaluate<string>("document.activeElement.id") != targetId)
                {
                    found.Add($"Tab did not reach {targetId}");
                    continue;
                }

                found.AddRange(page.Evaluate<List<string>>($$"""
                    (() => {
                      const issues = [];
                      const dialog = document.getElementById('conversation-context');
                      const body = dialog.querySelector('.dialog-body');
                      const scroller = getComputedStyle(dialog).overflowY === 'auto' ? dialog : body;
                      const turns = dialog.querySelector('.context-turns');
                      const btn = document.getElementById('{{targetId}}');
                      const s = scroller.getBoundingClientRect();
                      const t = turns.getBoundingClientRect();
                      const r = btn.getBoundingClientRect();
                      const sTop = s.top + scroller.clientTop;
                      const sBottom = sTop + scroller.clientHeight;
                      const sRight = s.left + scroller.clientLeft + scroller.clientWidth;
                      const tTop = t.top + turns.clientTop;
                      const tBottom = tTop + turns.clientHeight;
                      const tRight = t.left + turns.clientLeft + turns.clientWidth;
                      if (scroller.clientHeight < 90) issues.push(`scroller too short: ${scroller.clientHeight}px`);
                      if (scroller.scrollWidth > scroller.clientWidth + 1) issues.push(`scroller overflows horizontally: ${scroller.scrollWidth} > ${scroller.clientWidth}`);
                      const vis = Math.max(0, Math.min(r.bottom, sBottom) - Math.max(r.top, sTop));
                      if (vis < r.height - 0.5) issues.push(`{{targetId}} clipped vertically: ${vis.toFixed(1)} of ${r.height.toFixed(1)}px visible`);
                      const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
                      if (!hit || !btn.contains(hit)) issues.push(`{{targetId}} not hit-testable (hit ${hit ? (hit.id || hit.className) : 'null'})`);
                      // Focus outline extends 3px outward (2px width + 1px offset).
                      if ((r.top - 3) < tTop - 0.5 || (r.bottom + 3) > tBottom + 0.5 || (r.right + 3) > tRight + 0.5) {
                        issues.push(`{{targetId}} focus outline clipped by .context-turns`);
                      }
                      if ((r.right + 3) > sRight + 0.5) {
                        issues.push(`{{targetId}} focus outline clipped on right by scroller`);
                      }
                      return issues;
                    })()
                    """));
            }

            // A real pointer click on the last Forget button posts forget-conversation-entry.
            var before = page.Intents().Length;
            page.ClickId("context-forget-3");
            if (page.Intents().Length != before + 1)
            {
                found.Add("clicking context-forget-3 did not post forget-conversation-entry");
            }

            // Closing and reopening resets scroll position back to the top.
            page.Key("Escape", 0x1B);
            page.ClickId(Open);
            if (page.Evaluate<double>("document.getElementById('conversation-context').scrollTop") != 0)
            {
                found.Add("reopening did not reset dialog scrollTop to 0");
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark, true)]
    [InlineData(1280, 800, ThemeChoice.Light, true)]
    [InlineData(1280, 800, ThemeChoice.Dark, false)]
    [InlineData(800, 580, ThemeChoice.Light, true)]
    [InlineData(800, 580, ThemeChoice.Dark, false)]
    [InlineData(533, 387, ThemeChoice.Dark, true)]
    [InlineData(533, 387, ThemeChoice.Light, false)]
    public void Vertical_overflow_with_stable_gutter_never_clips_horizontally_and_meets_edge_contrast(int width, int height, ThemeChoice theme, bool docked)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
            Voice(app, "一つ目", "First");
        }

        var turns = Enumerable.Range(1, 10).Select(n => new RetainedConversationTurn(
            n,
            n % 2 == 1 ? Language.English : Language.Japanese,
            n % 2 == 1 ? Language.Japanese : Language.English,
            new ConversationTurn(
                n % 2 == 1 ? Direction.Outgoing : Direction.Incoming,
                $"Turn {n} " + new string('w', 90),
                n == 3 ? null : $"Translated {n} " + new string('あ', 45)))).ToArray();
        var context = ConversationContextMessages.Context(new ConversationContext(20, turns));

        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(context)], ContrastInspection.Script, page =>
        {
            page.ClickId(Open);
            return page.Evaluate<List<string>>("""
                (() => {
                  const faults = [];
                  const dialog = document.getElementById('conversation-context');
                  const body = dialog.querySelector('.dialog-body');
                  const scroller = getComputedStyle(dialog).overflowY === 'auto' ? dialog : body;
                  if (scroller.scrollHeight <= scroller.clientHeight + 1) faults.push('test setup did not overflow vertically');
                  const bodyRect = body.getBoundingClientRect();
                  const bodyRight = bodyRect.left + body.clientWidth;
                  const bodyLeft = bodyRect.left;
                  if (scroller.scrollWidth > scroller.clientWidth + 1) faults.push('scroller horizontal overflow: ' + scroller.scrollWidth + ' > ' + scroller.clientWidth);
                  if (body.scrollWidth > body.clientWidth + 1) faults.push('body horizontal overflow: ' + body.scrollWidth + ' > ' + body.clientWidth);
                  for (const el of body.querySelectorAll('*')) {
                    if (el.hidden || el.getClientRects().length === 0) continue;
                    const r = el.getBoundingClientRect();
                    if (r.right > bodyRight + 0.5) faults.push((el.id || el.className || el.tagName) + ' clipped on right by dialog-body (' + r.right.toFixed(1) + ' > ' + bodyRight.toFixed(1) + ')');
                    if (r.left < bodyLeft - 0.5) faults.push((el.id || el.className || el.tagName) + ' clipped on left by dialog-body');
                    if (el.scrollWidth > el.clientWidth + 1) faults.push((el.id || el.className || el.tagName) + ' scrollWidth > clientWidth: ' + el.scrollWidth + ' > ' + el.clientWidth);
                  }
                  const turnsEl = body.querySelector('.context-turns');
                  const turnsRect = turnsEl.getBoundingClientRect();
                  const turnsRight = turnsRect.left + turnsEl.clientWidth;
                  for (const btn of body.querySelectorAll('.context-forget')) {
                    const r = btn.getBoundingClientRect();
                    if (r.right > turnsRight + 0.5) faults.push(btn.id + ' clipped by .context-turns');
                  }
                  // Operable edge contrast >= 3:1 for Close and Forget buttons.
                  function rgba(text) {
                    const parts = (String(text).match(/rgba?\(([^)]*)\)/) || [])[1];
                    if (!parts) return null;
                    const [r, g, b, a = 1] = parts.split(/[ ,\/]+/).filter(Boolean).map(Number);
                    return [r, g, b, a];
                  }
                  const over = (top, under) => top ? [0, 1, 2].map(i => top[i] * top[3] + under[i] * (1 - top[3])).concat(1) : under;
                  const ch = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
                  const lum = c => 0.2126 * ch(c[0]) + 0.7152 * ch(c[1]) + 0.0722 * ch(c[2]);
                  const ratio = (a, b) => { const [h, l] = [lum(a), lum(b)].sort((x, y) => y - x); return (h + 0.05) / (l + 0.05); };
                  function bg(el) {
                    const chain = [];
                    for (let at = el; at; at = at.parentElement) chain.unshift(at);
                    let c = [255, 255, 255, 1];
                    for (const at of chain) {
                      const col = rgba(getComputedStyle(at).backgroundColor);
                      if (col && col[3] > 0) c = over(col, c);
                    }
                    return c;
                  }
                  for (const btn of dialog.querySelectorAll('button')) {
                    const border = rgba(getComputedStyle(btn).borderTopColor);
                    const outside = bg(btn.parentElement);
                    const r = ratio(border, outside);
                    if (r < 3.0) faults.push(btn.id + ' border contrast ' + r.toFixed(2) + ':1 < 3.0');
                  }
                  for (const w of tpContrast.words('#conversation-context :is(h2, h3, p, span, button)')) {
                    if (w.ratio < 4.5) faults.push('word contrast < 4.5: ' + JSON.stringify(w));
                  }
                  return faults;
                })()
                """);
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Fact]
    public void In_place_updates_and_repeated_Forget_refusals_keep_classes_feedback_and_focus_clean()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var rev1 = ConversationContextMessages.Context(new ConversationContext(1,
        [
            new RetainedConversationTurn(1, Language.English, Language.Japanese, new ConversationTurn(Direction.Incoming, "Hey there", null)),
            new RetainedConversationTurn(2, Language.Japanese, Language.English, new ConversationTurn(Direction.Outgoing, "こんにちは", "Hello")),
        ]));
        var rev2 = ConversationContextMessages.Context(new ConversationContext(2,
        [
            new RetainedConversationTurn(1, Language.English, Language.Japanese, new ConversationTurn(Direction.Incoming, "Hey there", "やあ")),
            new RetainedConversationTurn(2, Language.Japanese, Language.English, new ConversationTurn(Direction.Outgoing, "こんにちは", "Hello")),
        ]));
        var rev3 = ConversationContextMessages.Context(new ConversationContext(3,
        [
            new RetainedConversationTurn(1, Language.Japanese, Language.Japanese, new ConversationTurn(Direction.Outgoing, "同じ言語", null)),
            new RetainedConversationTurn(2, Language.Japanese, Language.English, new ConversationTurn(Direction.Outgoing, "こんにちは", "Hello")),
        ]));

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(rev1)], "", page =>
        {
            page.ClickId(Open);
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-in')"));
            Assert.False(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-out')"));
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-recognized-only')"));
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"] .is-translated').classList.contains('is-missing')"));

            // Transition in place from recognized-only to translated.
            page.Deliver(rev2);
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-in')"));
            Assert.False(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-recognized-only')"));
            Assert.False(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"] .is-translated').classList.contains('is-missing')"));

            // Transition in place from incoming+translated to outgoing+same-language.
            page.Deliver(rev3);
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-out')"));
            Assert.False(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-in')"));
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"]').classList.contains('is-recognized-only')"));
            Assert.True(page.Evaluate<bool>("document.querySelector('[data-number=\"1\"] .is-translated').classList.contains('is-missing')"));

            // Async Forget refusal: after a painted frame blurs the disabled button, refusal re-enables it and restores focus.
            page.ClickId("context-forget-1");
            page.Evaluate<bool>("new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(true))))");
            var intent1 = JsonNode.Parse(page.Intents().Last())!;
            page.Deliver(WindowMessages.Answer((long)intent1["id"]!, IntentAnswer.No("First refusal")));
            Assert.True(page.Evaluate<bool>("document.querySelector('.context-feedback').classList.contains('is-error')"));
            Assert.False(page.Evaluate<bool>("document.getElementById('context-forget-1').disabled"));
            Assert.Equal("context-forget-1", page.Evaluate<string>("document.activeElement.id"));

            // Concurrent Forget: refusing row 1 re-enables only row 1, leaving row 2 disabled and user-moved focus untouched.
            page.ClickId("context-forget-1");
            var intent2 = JsonNode.Parse(page.Intents().Last())!;
            page.ClickId("context-forget-2");
            var intent3 = JsonNode.Parse(page.Intents().Last())!;
            page.Evaluate<bool>("(document.getElementById('conversation-context-close').focus(), true)");
            page.Deliver(WindowMessages.Answer((long)intent2["id"]!, IntentAnswer.No("Second refusal")));
            Assert.Equal("Second refusal", Text(page, ".context-feedback"));
            Assert.False(page.Evaluate<bool>("document.getElementById('context-forget-1').disabled"));
            Assert.True(page.Evaluate<bool>("document.getElementById('context-forget-2').disabled"));
            Assert.Equal("conversation-context-close", page.Evaluate<string>("document.activeElement.id"));

            // Accepted Forget clears .is-error.
            page.Deliver(WindowMessages.Answer((long)intent3["id"]!, new IntentAnswer(true, "Forgotten.")));
            Assert.Equal("Forgotten.", Text(page, ".context-feedback"));
            Assert.False(page.Evaluate<bool>("document.querySelector('.context-feedback').classList.contains('is-error')"));

            // Refusal followed by close and reopen clears .is-error and hides feedback.
            page.ClickId("context-forget-1");
            var intent4 = JsonNode.Parse(page.Intents().Last())!;
            page.Deliver(WindowMessages.Answer((long)intent4["id"]!, IntentAnswer.No("Refused before close")));
            Assert.True(page.Evaluate<bool>("document.querySelector('.context-feedback').classList.contains('is-error')"));
            page.ClickId("conversation-context-close");
            page.ClickId(Open);
            Assert.True(page.Evaluate<bool>("document.querySelector('.context-feedback').hidden"));
            Assert.False(page.Evaluate<bool>("document.querySelector('.context-feedback').classList.contains('is-error')"));
            Assert.Equal("", Text(page, ".context-feedback"));
            return 0;
        });
    }

    private const string InspectorLayoutCheck = """
        (() => {
          const faults = [];
          const dialog = document.getElementById('conversation-context');
          const box = dialog.getBoundingClientRect();
          const body = dialog.querySelector('.dialog-body');
          const privacy = dialog.querySelector('.context-privacy');
          const engine = dialog.querySelector('.context-engine');
          const profiles = dialog.querySelector('.context-profiles');
          if (!privacy?.contains(engine)) faults.push('engine privacy note is not in .context-privacy');
          if (getComputedStyle(profiles).backgroundColor === getComputedStyle(dialog).backgroundColor) {
            faults.push('profile context card does not sit on a distinct surface');
          }
          if (getComputedStyle(body).overflowX !== 'hidden') faults.push('dialog-body overflow-x is ' + getComputedStyle(body).overflowX);
          if (dialog.scrollWidth > dialog.clientWidth + 1) faults.push('dialog horizontal overflow: ' + dialog.scrollWidth + ' > ' + dialog.clientWidth);
          if (body.scrollWidth > body.clientWidth + 1) faults.push('dialog-body horizontal overflow: ' + body.scrollWidth + ' > ' + body.clientWidth);
          if (box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5) faults.push('dialog leaves viewport');
          const outTurn = dialog.querySelector('.context-turn[data-number="1"]');
          const inTurn = dialog.querySelector('.context-turn[data-number="2"]');
          const heardTurn = dialog.querySelector('.context-turn[data-number="3"]');
          if (!outTurn?.classList.contains('is-out')) faults.push('outgoing turn missing .is-out');
          if (!inTurn?.classList.contains('is-in')) faults.push('incoming turn missing .is-in');
          if (!heardTurn?.classList.contains('is-recognized-only')) faults.push('recognized-only turn missing .is-recognized-only');
          if (getComputedStyle(outTurn.querySelector('.context-turn-meta')).color === getComputedStyle(inTurn.querySelector('.context-turn-meta')).color) {
            faults.push('outgoing and incoming turn meta share one colour');
          }
          if (!getComputedStyle(outTurn).boxShadow.includes('inset') || !getComputedStyle(inTurn).boxShadow.includes('inset')) {
            faults.push('turn rows missing inset direction accent stripe');
          }
          for (const el of dialog.querySelectorAll('*')) {
            if (el.hidden || el.getClientRects().length === 0) continue;
            const r = el.getBoundingClientRect();
            if (r.right > box.right + 0.5) faults.push((el.className || el.tagName) + ' extends past dialog right edge');
            if (el.scrollWidth > el.clientWidth + 1) faults.push((el.className || el.tagName) + ' overflows horizontally: ' + el.scrollWidth + ' > ' + el.clientWidth);
          }
          return faults;
        })()
        """;

    private static void Voice(AppRig app, string recognized, string translated)
    {
        app.Hold();
        app.Steps.EndRecognize(recognized);
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
    }

    private static int[] Rows(PointerSession page) =>
        page.Evaluate<int[]>("Array.from(document.querySelectorAll('#conversation-context .context-turn'), (row) => Number(row.dataset.number))");

    private static string Text(PointerSession page, string selector) =>
        page.Evaluate<string>($"document.querySelector('#conversation-context {selector}').textContent");

    // The transcript stands in the dock beside or below the dialog, never under it, and never inert (G18).
    private static void AssertTranscriptDockedUncovered(PointerSession page) => Assert.True(page.Evaluate<bool>("""
        (() => {
          const pane = document.getElementById('session-view');
          if (pane.parentElement.id !== 'live-transcript-dock' || pane.closest('[inert]')) return false;
          const one = pane.getBoundingClientRect();
          const two = document.getElementById('conversation-context').getBoundingClientRect();
          return one.height > 0 && (one.right <= two.left || one.left >= two.right || one.top >= two.bottom || one.bottom <= two.top);
        })()
        """));

    // Nothing in the dialog spills sideways, and its title, Close, and every Forget can be reached.
    private static void AssertFits(PointerSession page) => Assert.True(page.Evaluate<bool>("""
        (() => {
          const dialog = document.getElementById('conversation-context');
          const box = dialog.getBoundingClientRect();
          if (dialog.scrollWidth > dialog.clientWidth + 1 || box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5) return false;
          const body = dialog.querySelector('.dialog-body');
          if (body.scrollWidth > body.clientWidth + 1) return false;
          const close = document.getElementById('conversation-context-close').getBoundingClientRect();
          return close.height > 0 && close.bottom <= box.bottom + 0.5;
        })()
        """));
}

using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings → Hotkeys &amp; sounds while a hotkey is assigned: the prompt waiting for a combination and the reason an
/// assignment was not saved sit on the row being assigned and move nothing else, and an accepted assignment confirms in
/// a toast once, on the page that asked (G11, G23, State).
/// </summary>
public sealed class HotkeysRowStatePageTests
{
    private const string OpenHotkeys = "nav-hotkeys";

    [Theory]
    [InlineData(800, 580, "pass-through", false, false)]
    [InlineData(800, 580, "off", true, false)]
    [InlineData(800, 580, "pass-through", false, true)]
    [InlineData(1280, 800, "pass-through", false, false)]
    [InlineData(1280, 800, "off", true, false)]
    [InlineData(1280, 800, "off", true, true)]
    public void Waiting_for_a_key_and_stopping_move_nothing_while_the_prompt_and_stop_stand_in_place_of_the_key(
        int width, int height, string hotkey, bool optionalUnassigned, bool translating)
    {
        using var app = new AppRig();
        AssignLongHotkeys(app, optionalUnassigned);
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        var loaded = app.Sent.Count;
        var assign = AskedBy(app, [.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("assign-" + hotkey + "-hotkey")]);
        var waiting = app.Sent.Count;
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", assign + 1)["accepted"]!);

        var page = RunAtCssViewport(width, height, [
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenHotkeys), Inspect(new { Action = "rest" }),
            Click("assign-" + hotkey + "-hotkey"), .. app.Sent.Take(waiting).Skip(loaded).Select(Deliver),
            Inspect(new { Action = "waiting", Hotkey = hotkey }),
            Click("stop-assigning-" + hotkey + "-hotkey"), .. app.Sent.Skip(waiting).Select(Deliver),
            Inspect(new { Action = "unchanged" }),
        ], Inspection);

        // The page's Stop is the intent this check answered for it.
        Assert.Contains(page.Posted, text => text.Contains($"\"id\":{assign + 1},\"name\":\"stop-assigning-hotkey\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void An_accepted_combination_changes_only_its_own_row_and_is_confirmed_in_one_toast_on_the_page_that_asked(int width, int height)
    {
        using var app = new AppRig();
        AssignLongHotkeys(app);
        app.PageLoaded();
        var loaded = app.Sent.Count;
        AskedBy(app, [.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("assign-pass-through-hotkey")]);
        PressForAssignment(app, KeyboardKey.F7);

        var page = RunAtCssViewport(width, height, [
            InstallPageTimers(), .. app.Sent.Take(loaded).Select(Deliver), Click(OpenHotkeys), Inspect(new { Action = "rest" }),
            Click("assign-pass-through-hotkey"), .. app.Sent.Skip(loaded).Select(Deliver),
            Inspect(new { Action = "accepted", Hotkey = "pass-through", Words = "Key 41" }),
        ], Inspection);
        Assert.Equal(["Key 41 is now the Translate on/off hotkey."], ToastsShown(page));

        // A page loaded afterwards shows the new words and no toast or words of the outcome.
        var reloaded = app.Sent.Count;
        app.PageLoaded();
        app.Settle();
        var later = Run([InstallPageTimers(), .. app.Sent.Skip(reloaded).Select(Deliver), Click(OpenHotkeys)]);
        Assert.Empty(ToastsShown(later));
        Assert.Equal("Key 41", later.TextOf("pass-through-hotkey-words"));
        Assert.DoesNotContain("is now the", later.Dom, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void A_save_that_failed_says_why_inside_its_row_moving_nothing_above_and_the_next_start_removes_it(int width, int height)
    {
        using var app = new AppRig();
        AssignLongHotkeys(app);
        app.PageLoaded();
        var loaded = app.Sent.Count;
        var assign = AskedBy(app, [.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("assign-cancel-hotkey")]);
        using (app.DenyCreatingSettingsFiles())
        {
            PressForAssignment(app, KeyboardKey.F7);
        }

        var refused = app.Sent.Count;
        Assert.True(Assign(app, "cancel", id: assign + 1));

        RunAtCssViewport(width, height, [
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenHotkeys), Inspect(new { Action = "rest" }),
            Click("assign-cancel-hotkey"), .. app.Sent.Take(refused).Skip(loaded).Select(Deliver),
            Inspect(new { Action = "refused", Hotkey = "cancel", Text = "The cancel hotkey was not changed. " }),
            Click("assign-cancel-hotkey"), .. app.Sent.Skip(refused).Select(Deliver),
            Inspect(new { Action = "waiting", Hotkey = "cancel" }),
        ], Inspection);
    }

    [Fact]
    public void A_refusal_lands_on_the_hotkey_the_host_names_after_a_reload_too_and_a_dismissed_one_returns_when_refused_again()
    {
        const string Conflict = "Key 43 is already the Translate on/off hotkey. Off stays unassigned.";
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "off", id: 1));
        PressForAssignment(app, KeyboardKey.F9);

        // A page loaded since, with nothing clicked, shows the host's words on the row that was being assigned.
        var reloaded = app.Sent.Count;
        app.PageLoaded();
        app.Settle();
        var sinceReload = app.Sent.Skip(reloaded).Select(Deliver).ToArray();
        var page = Run([.. sinceReload, Click(OpenHotkeys)]);
        Assert.Equal(Conflict, page.TextOf("off-hotkey-refusal-text"));
        Assert.False(page.IsHidden("off-hotkey-refusal"));
        Assert.Contains("is-error", Tag(page.Dom, "off-hotkey-box"), StringComparison.Ordinal);
        foreach (var other in new[] { "push-to-talk", "pass-through", "cancel", "incoming" })
        {
            Assert.True(page.IsHidden(other + "-hotkey-refusal"));
            Assert.DoesNotContain("is-error", Tag(page.Dom, other + "-hotkey-box"), StringComparison.Ordinal);
        }

        // The row comes from the hotkey the host names, never from the words: these name Off but concern Cancel.
        var named = Latest(app);
        named["refusal"] = new JsonObject { ["hotkey"] = "cancel", ["text"] = Conflict, ["occurrence"] = 999 };
        var placed = Run([.. sinceReload, Click(OpenHotkeys), Deliver(named.ToJsonString())]);
        Assert.Equal(Conflict, placed.TextOf("cancel-hotkey-refusal-text"));
        Assert.False(placed.IsHidden("cancel-hotkey-refusal"));
        Assert.True(placed.IsHidden("off-hotkey-refusal"));

        // Dismissed, it stays hidden while the host holds it, and returns when the same combination is refused again.
        var held = Latest(app).ToJsonString();
        var beforeAgain = app.Sent.Count;
        Assert.True(Assign(app, "off", id: 2));
        PressForAssignment(app, KeyboardKey.F9);
        PageStep[] clickedClose = [.. sinceReload, Click(OpenHotkeys), PointerClick("#off-hotkey-refusal .message-close")];
        var closed = Run(clickedClose);
        Assert.True(closed.IsHidden("off-hotkey-refusal"));
        Assert.DoesNotContain("is-error", Tag(closed.Dom, "off-hotkey-box"), StringComparison.Ordinal);
        PageStep[] dismissed = [.. clickedClose, Deliver(held)];
        var dismissedRun = Run(dismissed);
        Assert.True(dismissedRun.IsHidden("off-hotkey-refusal"));
        Assert.DoesNotContain("is-error", Tag(dismissedRun.Dom, "off-hotkey-box"), StringComparison.Ordinal);
        var again = Run([.. dismissed, .. app.Sent.Skip(beforeAgain).Select(Deliver)]);
        Assert.False(again.IsHidden("off-hotkey-refusal"));
        Assert.Contains("is-error", Tag(again.Dom, "off-hotkey-box"), StringComparison.Ordinal);
        Assert.Equal(Conflict, again.TextOf("off-hotkey-refusal-text"));
    }

    // The intent the page posts at the end of the steps, handed to the app; returns its number.
    private static long AskedBy(AppRig app, PageStep[] steps)
    {
        var intent = Run(steps).Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Last(message => (string?)message["type"] == "intent");
        app.PageSays(intent.ToJsonString());
        app.Settle();
        return (long)intent["id"]!;
    }

    private static string Tag(string dom, string id)
    {
        var start = dom.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing #{id}");
        var open = dom.LastIndexOf('<', start);
        return dom[open..dom.IndexOf('>', start)];
    }

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const pane = () => document.querySelector('#hotkeys-view > .page');
        const describe = element => element.id || element.className || element.tagName;

        function check(condition, message) {
          if (!condition) throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight);
        }

        // Where an element lies in the pane's content, whatever the pane is scrolled to.
        function place(element) {
          if (!element.getClientRects().length) return { left: 0, top: 0, width: 0, height: 0 };
          const r = element.getBoundingClientRect();
          return { left: r.left, top: r.top + pane().scrollTop, width: r.width, height: r.height };
        }

        function same(a, b) {
          return ['left', 'top', 'width', 'height'].every(key => Math.abs(a[key] - b[key]) <= 0.5);
        }

        function within(inner, outer, message) {
          const a = inner.getBoundingClientRect();
          const b = outer.getBoundingClientRect();
          check(a.width > 0 && a.left >= b.left - 0.5 && a.right <= b.right + 0.5 && a.top >= b.top - 0.5 && a.bottom <= b.bottom + 0.5, message);
        }

        function clipperOf(element) {
          const rect = element.getBoundingClientRect();
          for (let up = element.parentElement; up; up = up.parentElement) {
            const style = getComputedStyle(up);
            if (style.overflowX === 'visible' && style.overflowY === 'visible') continue;
            const c = up.getBoundingClientRect();
            if (rect.left < c.left - 0.5 || rect.right > c.right + 0.5 || rect.top < c.top - 0.5 || rect.bottom > c.bottom + 0.5) {
              return describe(up);
            }
          }
          return '';
        }

        function hitTestable(button, card) {
          button.scrollIntoView({ block: 'center', inline: 'nearest' });
          within(button, card, describe(button) + ' leaves its card');
          const b = button.getBoundingClientRect();
          const hit = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
          check(hit === button || button.contains(hit), describe(button) + ' is covered by ' + (hit && describe(hit)));
          check(clipperOf(button) === '', describe(button) + ' is cut by ' + clipperOf(button));
        }

        function card() {
          return byId('push-to-talk-hotkey-box').closest('.card');
        }

        function rowOf(hotkey) {
          return document.querySelector('[data-hotkey-row="' + hotkey + '"]');
        }

        function visibleRefusals() {
          return [...document.querySelectorAll('#hotkeys-view .hotkey-refusal')].filter(panel => !panel.hidden);
        }

        // Every element of the view, from the card's heading down, against where it lay at rest.
        function unmovedExcept(skip) {
          for (const [element, was] of window.hotkeysAtRest) {
            // The pane itself scrolls; what it holds is measured in its content.
            if (element === pane() || skip(element)) continue;
            const now = place(element);
            check(same(now, was), describe(element) + ' moved from ' + JSON.stringify(was) + ' to ' + JSON.stringify(now));
          }
        }

        function inspectRest() {
          check(visibleRefusals().length === 0, 'A refusal shows at rest');
          const above = [];
          for (const child of card().children) {
            if (child.classList.contains('hotkey-list')) break;
            if (getComputedStyle(child).display !== 'none') above.push(child);
          }
          check(above.length === 2 && above[0].classList.contains('card-head') && above[1].matches('p.dim'),
            'Above the rows stand ' + above.map(describe).join(', '));
          window.hotkeysAtRest = new Map([...document.querySelectorAll('#hotkeys-view *')].map(element => [element, place(element)]));
        }

        function inspectWaiting(expected) {
          const box = byId(expected.Hotkey + '-hotkey-box');
          check(box.classList.contains('is-recording'), 'The waiting row is not marked');
          check(visibleRefusals().length === 0, 'A refusal still shows while a key is awaited');
          unmovedExcept(element => element !== box && box.contains(element));
          const prompt = byId(expected.Hotkey + '-hotkey-prompt');
          const status = byId(expected.Hotkey + '-hotkey-status');
          const statuses = [...document.querySelectorAll('#hotkeys-view [role="status"]')].filter(element => element.textContent.trim().length > 0);
          check(statuses.length === 1 && statuses[0] === status && box.contains(status), 'The prompt is not the one populated status, on its row');
          check(getComputedStyle(prompt).visibility === 'visible' && prompt.textContent.trim().length > 0, 'The prompt is not shown');
          check(getComputedStyle(byId(expected.Hotkey + '-hotkey-words')).visibility === 'hidden', 'The key still shows beside the prompt');
          prompt.scrollIntoView({ block: 'nearest', inline: 'nearest' });
          within(prompt, box, 'The prompt leaves its row\'s key box');
          check(clipperOf(prompt) === '', 'The prompt is cut by ' + clipperOf(prompt));
          const stop = byId('stop-assigning-' + expected.Hotkey + '-hotkey');
          within(stop, box, 'Stop leaves its row\'s key box');
          for (const other of document.querySelectorAll('#hotkeys-view .hotkey-idle button')) {
            check(other.disabled, describe(other) + ' is enabled while a key is awaited');
          }
          hitTestable(stop, card());
        }

        function inspectAccepted(expected) {
          const row = rowOf(expected.Hotkey);
          const was = window.hotkeysAtRest.get(row);
          const now = place(row);
          check(Math.abs(now.top - was.top) <= 0.5, 'The assigned row moved');
          check(byId(expected.Hotkey + '-hotkey-words').textContent === expected.Words, 'The row does not show the new words');
          check(visibleRefusals().length === 0, 'Words of the outcome show in the card');
          const shift = now.height - was.height;
          for (const other of document.querySelectorAll('#hotkeys-view .hotkey-list > li')) {
            if (other === row) continue;
            const before = window.hotkeysAtRest.get(other);
            const after = place(other);
            const expectedTop = before.top < was.top ? before.top : before.top + shift;
            check(Math.abs(after.top - expectedTop) <= 0.5 && Math.abs(after.height - before.height) <= 0.5 && Math.abs(after.left - before.left) <= 0.5,
              describe(other) + ' changed beyond the assigned row\'s own words');
          }
          for (const box of document.querySelectorAll('#hotkeys-view .hotkey-row .hotkey')) {
            const before = window.hotkeysAtRest.get(box);
            check(Math.abs(place(box).left - before.left) <= 0.5 && Math.abs(place(box).width - before.width) <= 0.5, 'The key column changed');
          }
          for (const head of [...card().children].slice(0, 2)) {
            check(same(place(head), window.hotkeysAtRest.get(head)), describe(head) + ' moved');
          }
        }

        function inspectRefused(expected) {
          const row = rowOf(expected.Hotkey);
          const was = window.hotkeysAtRest.get(row);
          const panel = byId(expected.Hotkey + '-hotkey-refusal');
          check(visibleRefusals().length === 1 && visibleRefusals()[0] === panel && row.contains(panel), 'The refusal is not on its row alone');
          const words = byId(expected.Hotkey + '-hotkey-refusal-text');
          check(words.textContent.startsWith(expected.Text) && words.textContent.length > expected.Text.length, 'The refusal says ' + JSON.stringify(words.textContent));
          check(byId(expected.Hotkey + '-hotkey-box').classList.contains('is-error'), 'The refused row is not marked');
          const red = document.createElement('span');
          red.style.color = 'var(--red)';
          document.body.append(red);
          const colour = getComputedStyle(red).color;
          red.remove();
          check(getComputedStyle(words).color === colour, 'The refusal is ' + getComputedStyle(words).color + ', not red ' + colour);
          // Nothing above the row moves; only the row itself grows.
          check(Math.abs(place(row).top - was.top) <= 0.5, 'The refused row moved');
          unmovedExcept(element => row.contains(element) || !element.getClientRects().length || window.hotkeysAtRest.get(element).top + window.hotkeysAtRest.get(element).height > was.top + 0.5);
          panel.scrollIntoView({ block: 'nearest', inline: 'nearest' });
          within(panel, card(), 'The refusal leaves its card');
          check(clipperOf(words) === '', 'The refusal is cut by ' + clipperOf(words));
          hitTestable(panel.querySelector('.message-close'), card());
        }

        function inspectPage(expected) {
          const { Action } = expected;
          if (Action === 'rest') {
            inspectRest();
          } else if (Action === 'waiting') {
            inspectWaiting(expected);
          } else if (Action === 'unchanged') {
            check(visibleRefusals().length === 0 && !document.querySelector('#hotkeys-view .is-recording'), 'The view is not back at rest');
            unmovedExcept(() => false);
          } else if (Action === 'accepted') {
            inspectAccepted(expected);
          } else if (Action === 'refused') {
            inspectRefused(expected);
          } else {
            throw new Error('Unknown inspection ' + Action);
          }
        }
        """;
}

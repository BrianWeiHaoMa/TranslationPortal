using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Confirmations as short-lived toasts that push nothing, cover neither the transcript nor a control, take no focus and
/// answer one event once, while refusals stay where they are, red, until dismissed or resolved. "A 6 px-radius card on
/// the surface colour with a green check and a close ×, kept in the band, its timer paused under the pointer".
/// </summary>
public sealed class ToastPageTests
{
    private const int Lifetime = 4000;
    private const string EngineSaved = "Local engine selected.";

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void An_accepted_save_confirms_in_a_toast_that_moves_nothing_and_ends_by_itself(int width, int height, bool docked)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
        }
        var before = app.Sent.Count;
        Assert.True((bool)ThemePage.Choose(app, ThemePage.Shown(app).Choice, 2)["accepted"]!);

        var page = RunAtCssViewport(width, height,
            [
                .. app.Sent.Take(before).Select(Deliver),
                Click(docked ? "nav-outgoing" : "nav-session"),
                InstallPageTimers(),
                Inspect(new { record = "before" }),
                .. app.Sent.Skip(before).Select(Deliver),
                Inspect(new { record = "during", same = new[] { "before", "during" }, toasts = new[] { SaveFeedback.ChangeSaved }, clear = true }),
                AdvancePageTimers(Lifetime - 1),
                Inspect(new { toasts = new[] { SaveFeedback.ChangeSaved } }),
                AdvancePageTimers(1),
                Inspect(new { record = "after", same = new[] { "before", "after" }, toasts = Array.Empty<string>() }),
            ], ToastInspection);
        Assert.Equal(docked, page.IsShown("live-transcript-dock"));
        Assert.True(page.IsHidden("save-feedback"));
    }

    [Theory]
    [InlineData(800, 580, "nav-session")]
    [InlineData(800, 580, "nav-outgoing")]
    [InlineData(1280, 800, "nav-session")]
    [InlineData(1280, 800, "nav-outgoing")]
    public void A_toast_never_covers_the_newest_translation_the_dock_or_a_control(int width, int height, string view)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
        var before = app.Sent.Count;
        app.PageChoosesEngine(EngineName.Local, 2);
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人いる、気をつけて");
        app.Steps.EndTranslate("Two enemies on the right, watch out");
        app.Settle();

        PageStep[] reachEmpty = view == "nav-session" ? [RevealNearest("empty-conversation")] : [];
        var page = RunAtCssViewport(width, height,
            [
                .. app.Sent.Take(before).Select(Deliver),
                Click(view),
                .. app.Sent.Skip(before).Select(Deliver),
                Inspect(new { toasts = new[] { EngineSaved }, clear = true, entry = "entry-1-translated" }),
                RevealNearest("cancel"),
                .. reachEmpty,
                Inspect(new { toasts = new[] { EngineSaved }, clear = true, entry = "entry-1-translated" }),
            ], ToastInspection);
        Assert.Contains(page.Posted, message => JsonNode.Parse(message)!["type"]?.GetValue<string>() == "acknowledged"
            && (int)JsonNode.Parse(message)!["number"]! == 1);
    }

    [Fact]
    public void Ten_saves_leave_one_toast_with_the_latest_words_and_another_message_replaces_it()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var before = app.Sent.Count;
        for (var id = 1; id <= 9; id++)
        {
            Assert.True((bool)ThemePage.Choose(app, "dark", id)["accepted"]!);
        }
        app.PageChoosesEngine(EngineName.Local, 10);

        RunAtCssViewport(800, 580,
            [
                .. app.Sent.Take(before).Select(Deliver),
                InstallPageTimers(),
                .. app.Sent.Skip(before).Select(Deliver),
                Inspect(new { toasts = new[] { EngineSaved } }),
                AdvancePageTimers(1000),
                Inspect(new { show = new[] { "conversation", "Conversation memory cleared." }, toasts = new[] { "Conversation memory cleared." }, clear = true }),
                AdvancePageTimers(Lifetime - 1000),
                Inspect(new { toasts = new[] { "Conversation memory cleared." } }),
                AdvancePageTimers(1000),
                Inspect(new { toasts = Array.Empty<string>() }),
            ], ToastInspection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_second_confirmation_three_seconds_after_the_first_shows_alone_with_its_own_lifetime_and_keeps_the_focus(bool focusOnCross)
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] focus = focusOnCross ? [Inspect(new { act = "focus-close" })] : [];
        string[] second = ["Second confirmation."];

        RunAtCssViewport(800, 580,
            [
                .. app.Sent.Select(Deliver),
                InstallPageTimers(),
                Inspect(new { show = new[] { "first", "First confirmation." } }),
                .. focus,
                AdvancePageTimers(3000),
                Inspect(new { show = new[] { "second", second[0] }, toasts = second, clear = true, closeFocused = focusOnCross }),
                AdvancePageTimers(3500),
                Inspect(new { toasts = second, closeFocused = focusOnCross }),
                AdvancePageTimers(500),
                Inspect(new { toasts = focusOnCross ? second : [] }),
            ], ToastInspection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_save_confirms_beside_another_settings_standing_refusal_which_stays_until_that_setting_saves(bool dismissed)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "light", 1)["accepted"]!);
        }
        PageStep[] dismiss = dismissed ? [PointerClick("#save-feedback .message-close")] : [];
        PageStep[] refused = [.. app.Sent.Select(Deliver), InstallPageTimers(), Inspect(new { toasts = Array.Empty<string>(), refusal = true }), .. dismiss];
        var before = app.Sent.Count;
        app.PageChoosesEngine(EngineName.Local, 2);
        PageStep[] confirmed = [.. refused, .. app.Sent.Skip(before).Select(Deliver)];

        RunAtCssViewport(800, 580,
            [
                .. confirmed,
                Inspect(new { toasts = new[] { EngineSaved }, refusal = !dismissed, clear = true }),
                AdvancePageTimers(Lifetime),
                Inspect(new { toasts = Array.Empty<string>(), refusal = !dismissed }),
            ], ToastInspection);

        before = app.Sent.Count;
        Assert.True((bool)ThemePage.Choose(app, "light", 3)["accepted"]!);
        RunAtCssViewport(800, 580,
            [.. confirmed, .. app.Sent.Skip(before).Select(Deliver), Inspect(new { toasts = new[] { SaveFeedback.ChangeSaved }, refusal = false, clear = true })],
            ToastInspection);
    }

    [Fact]
    public void A_refused_Empty_stays_red_in_its_card_and_an_accepted_one_leaves_the_card_for_a_toast()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var view = app.View.DeepClone().AsObject();
        view["recentConversation"]!["count"] = 2;
        view["recentConversation"]!["canEmpty"] = true;
        PageStep[] click = [Deliver(view.ToJsonString()), InstallPageTimers(), Click("empty-conversation")];
        var id = (long)JsonNode.Parse(Assert.Single(Intents(Run(click))))!["id"]!;
        var reason = "Clearing conversation memory takes no arguments.";

        static string Answer(long id, bool accepted, string words) => new JsonObject
        {
            ["type"] = WindowMessages.AnswerType,
            ["id"] = id,
            ["accepted"] = accepted,
            ["reason"] = words,
        }.ToJsonString();

        var refused = RunAtCssViewport(800, 580,
            [.. click, Deliver(Answer(id, false, reason)), Inspect(new { toasts = Array.Empty<string>(), cardRefusal = reason })],
            ToastInspection);
        Assert.True(refused.IsShown("conversation-feedback"));

        var accepted = RunAtCssViewport(800, 580,
            [
                .. click, Deliver(Answer(id, false, reason)), Click("empty-conversation"),
                Deliver(Answer(id + 1, true, "Conversation memory cleared.")),
                Inspect(new { toasts = new[] { "Conversation memory cleared." } }),
            ], ToastInspection);
        Assert.True(accepted.IsHidden("conversation-feedback"));
    }

    [Fact]
    public void A_number_field_keeps_focus_and_its_text_while_its_save_confirms_in_a_toast()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] edit = [Show(app), Click(Outgoing), FocusId(Pause), InstallPageTimers(), TypeIn(Pause, "1.3"), CommitValue(Pause, enter: true)];
        var request = Assert.Single(Intents(RunAtCssViewport(800, 580, edit, ToastInspection)));
        var before = app.Sent.Count;
        app.PageSays(request);

        var confirmed = RunAtCssViewport(800, 580,
            [
                .. edit,
                .. app.Sent.Skip(before).Select(Deliver),
                Inspect(new { toasts = new[] { SaveFeedback.ChangeSaved }, focused = Pause, value = "1.3", live = true }),
                AdvancePageTimers(Lifetime),
                Inspect(new { toasts = Array.Empty<string>(), focused = Pause, value = "1.3" }),
            ], ToastInspection);
        Assert.Equal(Pause, confirmed.FocusedId);
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void The_toast_takes_its_green_from_the_theme(string theme)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var before = app.Sent.Count;
        Assert.True((bool)ThemePage.Choose(app, theme, 1)["accepted"]!);
        RunAtCssViewport(1280, 800,
            [.. app.Sent.Select(Deliver), Inspect(new { toasts = new[] { SaveFeedback.ChangeSaved }, theme })],
            ToastInspection);
        Assert.True(app.Sent.Count > before);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void A_toast_closes_at_once_on_its_cross_and_waits_while_pointed_at_or_focused(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var before = app.Sent.Count;
        app.PageChoosesEngine(EngineName.Local, 1);
        PageStep[] shown = [.. app.Sent.Take(before).Select(Deliver), Click("nav-outgoing"), InstallPageTimers(), .. app.Sent.Skip(before).Select(Deliver)];
        string[] one = [EngineSaved];

        RunAtCssViewport(width, height,
            [
                .. shown,
                Inspect(new { act = "enter" }), AdvancePageTimers(Lifetime * 3), Inspect(new { toasts = one, clear = true }),
                Inspect(new { act = "leave" }), AdvancePageTimers(Lifetime - 1), Inspect(new { toasts = one }),
                AdvancePageTimers(1), Inspect(new { toasts = Array.Empty<string>() }),
            ], ToastInspection);

        // Keyboard focus on the cross holds the toast too; closing it ends the toast at once and gives focus to the view.
        var closed = RunAtCssViewport(width, height,
            [
                .. shown,
                Inspect(new { act = "focus-close" }), AdvancePageTimers(Lifetime * 3), Inspect(new { toasts = one }),
                Inspect(new { act = "click-close" }), Inspect(new { toasts = Array.Empty<string>() }),
            ], ToastInspection);
        Assert.StartsWith("nav-", closed.FocusedId, StringComparison.Ordinal);
    }

    // Rectangles are clipped by every scrolling or clipping ancestor, so a control scrolled out of sight under the band
    // does not count as covered.
    private const string ToastInspection = """
        window.toastLayouts = window.toastLayouts || {};
        function toastShown(element) {
          return element.getClientRects().length > 0 && !element.closest('[hidden]') && getComputedStyle(element).visibility === 'visible';
        }
        function seenBox(element) {
          const box = element.getBoundingClientRect();
          let seen = { left: box.left, top: box.top, right: box.right, bottom: box.bottom };
          for (let parent = element.parentElement; parent && parent !== document.documentElement; parent = parent.parentElement) {
            const style = getComputedStyle(parent);
            if (style.overflowX !== 'visible' || style.overflowY !== 'visible') {
              const clip = parent.getBoundingClientRect();
              seen = { left: Math.max(seen.left, clip.left), top: Math.max(seen.top, clip.top), right: Math.min(seen.right, clip.right), bottom: Math.min(seen.bottom, clip.bottom) };
            }
          }
          return seen.right - seen.left > 0.5 && seen.bottom - seen.top > 0.5 ? seen : null;
        }
        function overlaps(one, other) {
          return Math.min(one.right, other.right) - Math.max(one.left, other.left) > 0.5
            && Math.min(one.bottom, other.bottom) - Math.max(one.top, other.top) > 0.5;
        }
        function describe(element) {
          return element.id || element.className || element.tagName;
        }
        function shownToasts() {
          return [...document.querySelectorAll('.toast')].filter(toastShown);
        }
        function layout() {
          const children = [...document.querySelectorAll('.view > *, .view-chrome > *, .status > *')].filter((element) => element.id !== 'toasts');
          return children.map((element) => {
            const box = element.getBoundingClientRect();
            return { name: describe(element), box: [box.left, box.top, box.width, box.height] };
          });
        }
        function checkClear() {
          const toasts = shownToasts();
          if (toasts.length === 0) throw new Error('No toast is showing');
          const covered = [...document.querySelectorAll('button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"]), #transcript, #live-transcript-dock, .transcript-pane')]
            .filter((element) => toastShown(element) && !element.closest('#toasts'));
          for (const toast of toasts) {
            const box = toast.getBoundingClientRect();
            for (const element of covered) {
              const seen = seenBox(element);
              if (seen && overlaps(box, seen)) {
                throw new Error('The toast "' + toast.textContent + '" covers ' + describe(element) + ' at ' + innerWidth + 'x' + innerHeight);
              }
            }
          }
          // Only a card takes the pointer: the band's empty width beside the cards leaves what is under it reachable.
          const band = document.getElementById('toasts').getBoundingClientRect();
          const first = toasts[0].getBoundingClientRect();
          const last = toasts[toasts.length - 1].getBoundingClientRect();
          for (const x of [band.left + 2, (band.left + first.left) / 2, (last.right + band.right) / 2, band.right - 2]) {
            const hit = document.elementFromPoint(x, (first.top + first.bottom) / 2);
            if (hit && hit.closest('#toasts')) throw new Error('The band takes pointer input at ' + x);
          }
        }
        function inspectPage({ record, same, show, toasts, clear, entry, refusal, cardRefusal, focused, value, live, theme, act, closeFocused }) {
          if (act) {
            const toast = shownToasts()[0];
            const close = toast.querySelector('.toast-close');
            if (act === 'enter') toast.dispatchEvent(new PointerEvent('pointerenter'));
            if (act === 'leave') toast.dispatchEvent(new PointerEvent('pointerleave'));
            if (act === 'focus-close') close.focus();
            if (act === 'click-close') close.click();
            return;
          }
          if (record) window.toastLayouts[record] = layout();
          if (same) {
            const [first, second] = same.map((name) => window.toastLayouts[name]);
            if (first.length !== second.length) throw new Error('The view and header children changed from ' + same.join(' to '));
            first.forEach((item, index) => {
              const other = second[index];
              if (item.name !== other.name || item.box.some((number, at) => Math.abs(number - other.box[at]) > 0.5)) {
                throw new Error(item.name + ' moved from ' + JSON.stringify(item.box) + ' to ' + JSON.stringify(other.box) + ' between ' + same.join(' and '));
              }
            });
          }
          if (show) window.tpToasts.show(show[0], show[1]);
          if (toasts) {
            const words = shownToasts().map((toast) => toast.textContent);
            if (JSON.stringify(words) !== JSON.stringify(toasts)) throw new Error('Expected toasts ' + JSON.stringify(toasts) + ', saw ' + JSON.stringify(words));
          }
          if (clear) checkClear();
          if (closeFocused && !document.activeElement?.matches('#toasts .toast-close')) {
            throw new Error('Focus is on ' + (document.activeElement ? describe(document.activeElement) : 'nothing') + ', not the toast\'s cross');
          }
          if (entry) {
            const line = document.getElementById(entry);
            const seen = line && seenBox(line);
            if (!seen) throw new Error('#' + entry + ' is not in sight');
            for (const toast of shownToasts()) {
              if (overlaps(toast.getBoundingClientRect(), seen)) throw new Error('The toast covers #' + entry);
            }
          }
          if (refusal !== undefined) {
            const banner = document.getElementById('save-feedback');
            const open = toastShown(banner);
            if (open !== refusal) throw new Error('Expected the refusal ' + (refusal ? 'shown' : 'hidden') + ', it is ' + (open ? 'shown' : 'hidden'));
            if (open && (!banner.classList.contains('is-error') || !banner.textContent.includes('could not be saved'))) {
              throw new Error('The standing refusal is not red with its words: ' + banner.className + ' ' + banner.textContent);
            }
          }
          if (cardRefusal) {
            const note = document.getElementById('conversation-feedback');
            if (!toastShown(note) || !note.classList.contains('is-error') || !note.textContent.includes(cardRefusal)) {
              throw new Error('The refused Empty is not red in its card: ' + note.className + ' ' + note.textContent);
            }
          }
          if (focused) {
            const active = document.activeElement;
            if (active?.id !== focused) throw new Error('Focus moved to ' + (active ? describe(active) : 'nothing'));
            if (value !== undefined && active.value !== value) throw new Error('#' + focused + ' holds ' + active.value);
          }
          if (live) {
            const host = document.getElementById('toasts');
            if (host.getAttribute('role') !== 'status' || host.getAttribute('aria-live') !== 'polite') throw new Error('The toasts are not a polite live region');
            if (host.querySelector('button:not(.toast-close), input, select, textarea, a[href], [tabindex]')) throw new Error('A toast holds something focusable beside its close button');
            if (host.contains(document.activeElement)) throw new Error('A toast took focus');
          }
          if (theme) {
            if (document.documentElement.dataset.theme !== theme) throw new Error('The page shows ' + document.documentElement.dataset.theme);
            const toast = shownToasts()[0];
            const probe = document.createElement('div');
            probe.style.backgroundColor = 'var(--surface)';
            probe.style.color = 'var(--green)';
            document.querySelector('.window').append(probe);
            const want = getComputedStyle(probe);
            const card = getComputedStyle(toast);
            const check = getComputedStyle(toast.querySelector('.i-check'));
            const seen = [want.backgroundColor, card.backgroundColor, want.color, check.backgroundColor, card.borderTopLeftRadius];
            probe.remove();
            if (seen[0] !== seen[1] || seen[2] !== seen[3] || seen[4] !== '6px') throw new Error('The toast is not a 6px surface card with a green check: ' + JSON.stringify(seen));
            const close = toast.querySelector('button.toast-close');
            if (!close || close.getAttribute('aria-label') !== 'Close confirmation' || !close.querySelector('.i-close')) throw new Error('The toast has no close ×');
          }
        }
        """;
}

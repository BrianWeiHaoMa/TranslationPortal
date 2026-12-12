using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session after a headphone test leaves an entry (G6, G18, G21, G29): any unready setup rows remain shown on Session
/// with their action buttons and counted on the rail while the entry stays readable and its Copy reachable; resolving
/// the remaining setup removes it without shifting entries under the pointer; once ready, Start translating stays
/// offered on Session for both pointer and Enter and keeps a single primary button; and while docked beside or below
/// another view, remaining setup and Start translating keep off the entries and inside the dock.
/// </summary>
public sealed class SessionAfterTestPageTests
{
    private const string Helpers = """
        window.tpAfterTest = {
          rect(selector) {
            const el = document.querySelector(selector);
            if (!el) return null;
            const r = el.getBoundingClientRect();
            return { left: r.left, top: r.top, right: r.right, bottom: r.bottom, width: r.width, height: r.height };
          },
          visible(selector) {
            const el = document.querySelector(selector);
            if (!el || el.closest('[hidden]')) return false;
            const r = el.getBoundingClientRect();
            return r.width > 0 && r.height > 0 && getComputedStyle(el).visibility !== 'hidden';
          },
          visiblePrimaries() {
            return [...document.querySelectorAll('#session-view button.btn-primary, .side button.btn-primary')]
              .filter(b => !b.closest('[hidden]') && b.getClientRects().length > 0 && getComputedStyle(b).visibility !== 'hidden')
              .map(b => b.id);
          },
          visibleSetupRows() {
            return [...document.querySelectorAll('#session-readiness li')]
              .filter(li => !li.closest('[hidden]') && li.getClientRects().length > 0 && getComputedStyle(li).display !== 'none')
              .map(li => li.dataset.setupLine);
          },
          overlap(a, b) {
            return a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5;
          },
          hitsSelf(selector) {
            const el = document.querySelector(selector);
            if (!el) return false;
            const r = el.getBoundingClientRect();
            const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            return Boolean(hit && (el === hit || el.contains(hit)));
          },
          fitsInside(childSel, containerSel) {
            const child = document.querySelector(childSel);
            const box = document.querySelector(containerSel);
            if (!child || !box) return false;
            const c = child.getBoundingClientRect();
            const b = box.getBoundingClientRect();
            return c.left >= b.left - 0.5 && c.right <= b.right + 0.5 && c.top >= b.top - 0.5 && c.bottom <= b.bottom + 0.5
              && child.scrollWidth <= child.clientWidth + 1;
          },
          dockClean() {
            const dock = document.getElementById('live-transcript-dock');
            if (!dock || dock.hidden) return 'dock hidden';
            const bar = document.getElementById('session-entries-bar');
            if (bar && !bar.hidden && bar.getClientRects().length > 0) return 'entries bar shown in dock';
            const bounds = dock.getBoundingClientRect();
            const entry = document.getElementById('entry-1');
            if (!entry || entry.getClientRects().length === 0) return 'entry-1 missing in dock';
            for (const part of [entry, ...entry.querySelectorAll('.entry-dir, .entry-meta, .entry-texts, .entry-copy')]) {
              const r = part.getBoundingClientRect();
              if (r.width === 0) continue;
              if (r.left < bounds.left - 0.5 || r.right > bounds.right + 0.5 || r.top < bounds.top - 0.5 || r.bottom > bounds.bottom + 0.5) {
                return (part.id || part.className) + ' left dock: ' + JSON.stringify(r) + ' vs ' + JSON.stringify(bounds);
              }
            }
            return 'ok';
          },
        };
        """;

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    public void After_a_headphone_test_without_cable_Session_keeps_the_remaining_setup_and_rail_count_and_entries_never_shift(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Helpers, page =>
        {
            // Start a headphone test with real pointer input, voice one sentence, then turn the test off.
            page.ClickId("start-headphone-test");
            var startIntent = Assert.Single(page.Intents(), i => (string?)JsonNode.Parse(i)!["name"] == "start-headphone-test");
            app.PageSays(startIntent);
            app.WaitForView(view => (bool?)view["headphoneTest"]!["awaitingHold"] == true);
            page.Deliver(app.View.ToJsonString());

            // While testing, the transcript leads and neither the setup bar nor the rail count shows.
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#nav-session-left')"));

            app.Hold();
            app.Steps.EndRecognize("こんにちは");
            app.Steps.EndTranslate("Hello");
            app.Steps.EndSynthesize();
            app.Settle();
            page.Deliver(app.Entry(1).ToJsonString());
            var ack = page.Evaluate<string[]>("window.standInPosted").Last(m => (string?)JsonNode.Parse(m)!["type"] == "acknowledged");
            app.PageSays(ack);
            app.Advance(TimeSpan.FromMilliseconds(500));
            page.Deliver(app.Entry(1).ToJsonString());

            // Still testing: bar and rail count remain hidden.
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#nav-session-left')"));

            // Turn the headphone test off via the transcript head's switch.
            page.ClickId("headphone-test-switch");
            var stopIntent = Assert.Single(page.Intents(), i => (string?)JsonNode.Parse(i)!["name"] == "stop-headphone-test");
            app.PageSays(stopIntent);
            app.Settle();
            page.Deliver(app.View.ToJsonString());

            // Session still shows ONLY the unready Virtual microphone row with its Get VB-CABLE primary button, and rail counts 1.
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.Equal(["virtual-microphone"], page.Evaluate<string[]>("tpAfterTest.visibleSetupRows()"));
            Assert.Equal("Get VB-CABLE", page.TextOf("setup-virtual-microphone"));
            Assert.Equal(["setup-virtual-microphone"], page.Evaluate<string[]>("tpAfterTest.visiblePrimaries()"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#nav-session-left')"));
            Assert.Equal("1", page.TextOf("nav-session-left-count"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.fitsInside('#setup-virtual-microphone', '#session-view')"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.rect('#setup-virtual-microphone').height >= 24"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.hitsSelf('#setup-virtual-microphone')"));

            // The test entry stays readable, does not overlap the setup bar, and its Copy is reachable.
            var barRect = page.Evaluate<Rect>("tpAfterTest.rect('#session-entries-bar')");
            var entryBefore = page.Evaluate<Rect>("tpAfterTest.rect('#entry-1')");
            var copyBefore = page.Evaluate<Rect>("tpAfterTest.rect('#entry-1-copy')");
            Assert.False(page.Evaluate<bool>("tpAfterTest.overlap(tpAfterTest.rect('#session-entries-bar'), tpAfterTest.rect('#entry-1'))"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.fitsInside('#entry-1', '#session-view')"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.hitsSelf('#entry-1-copy')"));
            Assert.True(barRect.Height > 0 && entryBefore.Height > 0 && copyBefore.Height >= 24);

            // Hover over Copy, then make VB-CABLE ready: remaining setup leaves and the entry does not move under the pointer.
            page.Move(copyBefore.Left + copyBefore.Width / 2, copyBefore.Top + copyBefore.Height / 2);
            app.Edge.AddVirtualCable();
            app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
            page.Deliver(app.View.ToJsonString());

            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-setup')"));
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#nav-session-left')"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            Assert.Equal(["start-call"], page.Evaluate<string[]>("tpAfterTest.visiblePrimaries()"));

            var entryAfter = page.Evaluate<Rect>("tpAfterTest.rect('#entry-1')");
            var copyAfter = page.Evaluate<Rect>("tpAfterTest.rect('#entry-1-copy')");
            Assert.True(Math.Abs(entryAfter.Top - entryBefore.Top) <= 0.5 && Math.Abs(entryAfter.Bottom - entryBefore.Bottom) <= 0.5,
                $"Entry shifted vertically from [{entryBefore.Top},{entryBefore.Bottom}] to [{entryAfter.Top},{entryAfter.Bottom}].");
            Assert.True(Math.Abs(copyAfter.Top - copyBefore.Top) <= 0.5 && Math.Abs(copyAfter.Left - copyBefore.Left) <= 0.5,
                $"Copy button shifted under pointer from ({copyBefore.Left},{copyBefore.Top}) to ({copyAfter.Left},{copyAfter.Top}).");
            Assert.True(page.Evaluate<bool>("tpAfterTest.hitsSelf('#entry-1-copy')"));

            // Entering Translating hides the bar completely and still moves nothing.
            page.ClickId("start-call");
            var translateIntent = page.Intents().Last(i => (string?)JsonNode.Parse(i)!["name"] == "outgoing-mode");
            app.PageSays(translateIntent);
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            var entryWhileLive = page.Evaluate<Rect>("tpAfterTest.rect('#entry-1')");
            Assert.True(Math.Abs(entryWhileLive.Top - entryBefore.Top) <= 0.5);
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void After_a_headphone_test_in_ready_state_Start_translating_works_by_pointer_and_Enter_and_respects_single_primary(
        int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Helpers, page =>
        {
            // Run a headphone test leaving 1 entry, then turn it off.
            page.ClickId("start-headphone-test");
            app.PageSays(page.Intents().Last());
            app.WaitForView(view => (bool?)view["headphoneTest"]!["awaitingHold"] == true);
            page.Deliver(app.View.ToJsonString());
            app.Hold();
            app.Steps.EndRecognize("テスト");
            app.Steps.EndTranslate("Test");
            app.Steps.EndSynthesize();
            app.Settle();
            page.Deliver(app.Entry(1).ToJsonString());
            app.PageSays(page.Evaluate<string[]>("window.standInPosted").Last(m => (string?)JsonNode.Parse(m)!["type"] == "acknowledged"));
            app.Advance(TimeSpan.FromMilliseconds(500));
            page.Deliver(app.Entry(1).ToJsonString());
            page.ClickId("headphone-test-switch");
            app.PageSays(page.Intents().Last());
            app.Settle();
            page.Deliver(app.View.ToJsonString());

            // Start translating is offered on Session as the single primary button and responds to pointer click.
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            Assert.Equal("Start translating", page.TextOf("start-call-label"));
            Assert.Equal(["start-call"], page.Evaluate<string[]>("tpAfterTest.visiblePrimaries()"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.rect('#start-call').height >= 24"));
            Assert.False(page.Evaluate<bool>("tpAfterTest.overlap(tpAfterTest.rect('#session-entries-bar'), tpAfterTest.rect('#entry-1'))"));

            page.ClickId("start-call");
            var clickIntent = page.Intents().Last();
            Assert.Equal("outgoing-mode", (string?)JsonNode.Parse(clickIntent)!["name"]);
            app.PageSays(clickIntent);
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            Assert.Equal("translating", app.Mode);
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));

            // Return to Off: Start translating returns and responds to Enter.
            Assert.True((bool)app.PageAsks("off", 901)["accepted"]!);
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            page.Evaluate<bool>("(document.getElementById('start-call').focus(), true)");
            page.KeyWithText("Enter", 13, "\r");
            var enterIntent = page.Intents().Last();
            Assert.Equal("outgoing-mode", (string?)JsonNode.Parse(enterIntent)!["name"]);
            app.PageSays(enterIntent);
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            Assert.Equal("translating", app.Mode);

            // Back to Off with headphones removed: Devices row is primary, Start translating stays secondary (not primary).
            Assert.True((bool)app.PageAsks("off", 902)["accepted"]!);
            headphones.Remove();
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            Assert.Equal(["setup-devices"], page.Evaluate<string[]>("tpAfterTest.visiblePrimaries()"));
            Assert.False(page.Evaluate<bool>("document.getElementById('start-call').classList.contains('btn-primary')"));
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void When_docked_beside_or_below_another_view_remaining_setup_and_start_keep_off_the_entries_and_inside_the_dock(
        int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        app.Edge.AddVirtualCable();
        app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
        var ready = app.View.ToJsonString();
        var entry = TranslationPortal.Window.WindowMessages.Entry(new TranscriptEntry(
            1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(500), IsTest: true));

        OperateAtCssViewport(width, height, [.. app.Sent.Take(1).Select(Deliver), Deliver(cableMissing), Deliver(entry)], Helpers, page =>
        {
            // Remaining setup on Session, hidden cleanly in the dock on Profiles and Audio.
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            page.ClickId("nav-profiles");
            Assert.Equal("ok", page.Evaluate<string>("tpAfterTest.dockClean()"));
            page.ClickId("nav-audio-devices");
            Assert.Equal("ok", page.Evaluate<string>("tpAfterTest.dockClean()"));
            page.ClickId("dock-open-session");
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.Equal(["virtual-microphone"], page.Evaluate<string[]>("tpAfterTest.visibleSetupRows()"));

            // Ready state with Start translating on Session, hidden cleanly in the dock on Profiles.
            page.Deliver(ready);
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            page.ClickId("nav-profiles");
            Assert.Equal("ok", page.Evaluate<string>("tpAfterTest.dockClean()"));
            page.ClickId("dock-open-session");
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Resolving_remaining_setup_over_a_scrolled_up_test_transcript_moves_no_hovered_Copy_under_the_pointer(
        int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        app.Edge.AddVirtualCable();
        app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
        var ready = app.View.ToJsonString();

        var entries = Enumerable.Range(1, 24).Select(number => Deliver(TranslationPortal.Window.WindowMessages.Entry(
            new TranscriptEntry(number, 4, Direction.Outgoing, $"テスト発話 {number}", $"Test utterance {number}",
                UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(500), IsTest: true)))).ToArray();

        OperateAtCssViewport(width, height, [.. app.Sent.Take(1).Select(Deliver), Deliver(cableMissing), .. entries], Helpers, page =>
        {
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-setup')"));
            // Wheel up into the history so the list is held, wait for wheel glide to settle, then pick a Copy button cleanly inside the viewport.
            var listRect = page.Evaluate<Rect>("tpAfterTest.rect('#transcript')");
            page.Wheel(listRect.Left + listRect.Width / 2, listRect.Top + listRect.Height / 2, -600);
            var settled = page.Evaluate<bool>("""
                new Promise(resolve => {
                  const list = document.getElementById('transcript');
                  const maxScroll = list.scrollHeight - list.clientHeight;
                  let last = -1;
                  let still = 0;
                  function tick() {
                    if (list.scrollTop < maxScroll - 100 && list.scrollTop === last) {
                      if (++still >= 3) { resolve(true); return; }
                    } else {
                      still = 0;
                      last = list.scrollTop;
                    }
                    requestAnimationFrame(tick);
                  }
                  requestAnimationFrame(tick);
                })
                """);
            Assert.True(settled);
            var targetId = page.Evaluate<string>("""
                (() => {
                  const list = document.getElementById('transcript').getBoundingClientRect();
                  const btn = [...document.querySelectorAll('#transcript .entry-copy')].find(el => {
                    const r = el.getBoundingClientRect();
                    return r.top >= list.top + 80 && r.bottom <= list.bottom - 40;
                  });
                  return btn?.id ?? '';
                })()
                """);
            Assert.NotEqual("", targetId);
            var copyBefore = page.Evaluate<Rect>($"tpAfterTest.rect('#{targetId}')");
            var px = copyBefore.Left + copyBefore.Width / 2;
            var py = copyBefore.Top + copyBefore.Height / 2;
            page.Move(px, py);

            // VB-CABLE becomes ready: the remaining setup bar shrinks, and the hovered Copy button stays under the pointer.
            page.Deliver(ready);
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-setup')"));
            var copyAfter = page.Evaluate<Rect>($"tpAfterTest.rect('#{targetId}')");
            Assert.True(Math.Abs(copyAfter.Top - copyBefore.Top) <= 1.0 && Math.Abs(copyAfter.Left - copyBefore.Left) <= 1.0,
                $"Held {targetId} shifted from ({copyBefore.Left},{copyBefore.Top}) to ({copyAfter.Left},{copyAfter.Top}).");
            var hitId = page.Evaluate<string>($"document.elementFromPoint({px.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {py.ToString(System.Globalization.CultureInfo.InvariantCulture)})?.closest('button')?.id ?? ''");
            Assert.Equal(targetId, hitId);
            return true;
        });
    }

    [Fact]
    public void Focus_on_a_setup_action_survives_the_first_test_entry_and_its_withdrawal_and_call_entries_hide_the_bar()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        var testEntry = TranslationPortal.Window.WindowMessages.Entry(new TranscriptEntry(
            1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(500), IsTest: true));
        var withdraw = """{"type":"entry-withdrawn","number":1}""";
        var callEntry = TranslationPortal.Window.WindowMessages.Entry(new TranscriptEntry(
            2, 4, Direction.Incoming, "Hi there", "こんにちは", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(500), IsTest: false));

        OperateAtCssViewport(1280, 800, [.. app.Sent.Take(1).Select(Deliver), Deliver(cableMissing)], Helpers, page =>
        {
            page.Evaluate<bool>("(document.getElementById('setup-virtual-microphone').focus(), true)");
            Assert.Equal("setup-virtual-microphone", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            page.Deliver(testEntry);
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.Equal("setup-virtual-microphone", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            page.Deliver(withdraw);
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.Equal("setup-virtual-microphone", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Once an ordinary call entry arrives, the bar and rail count step aside so the transcript keeps the full pane.
            page.Deliver(testEntry);
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#nav-session-left')"));
            page.Deliver(callEntry);
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#session-entries-bar')"));
            Assert.False(page.Evaluate<bool>("tpAfterTest.visible('#nav-session-left')"));
            return true;
        });
    }

    [Fact]
    public void On_a_clamped_narrow_viewport_the_combined_Start_button_fits_whole_above_a_test_entry()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var callApp = new CallAppChoice(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");
        app.Edge.AddProcess(100, 0, 300, callApp.Path, callApp.ProductName, callApp.CompanyName,
            format: new TranslationPortal.Audio.Edge.AudioFormat(TranslationPortal.Audio.CapturedBlock.SampleRate, 1));
        Assert.True(app.Settings.ChooseCallApp(callApp).IsSaved);
        app.PageLoaded();
        app.Settle();
        var testEntry = TranslationPortal.Window.WindowMessages.Entry(new TranscriptEntry(
            1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(500), IsTest: true));

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Deliver(testEntry)], Helpers, page =>
        {
            page.ResizeViewport(213, 333);
            Assert.True(page.Evaluate<bool>("tpAfterTest.visible('#start-call')"));
            Assert.Equal("Start call · Translating + Incoming", page.TextOf("start-call-label"));
            var barRect = page.Evaluate<Rect>("tpAfterTest.rect('#session-entries-bar')");
            var btnRect = page.Evaluate<Rect>("tpAfterTest.rect('#start-call')");
            var listRect = page.Evaluate<Rect>("tpAfterTest.rect('#transcript')");
            Assert.True(btnRect.Top >= barRect.Top - 0.5 && btnRect.Bottom <= barRect.Bottom + 0.5,
                $"Start button [{btnRect.Top},{btnRect.Bottom}] clipped inside bar [{barRect.Top},{barRect.Bottom}].");
            Assert.True(listRect.Height >= 16, $"Transcript collapsed to {listRect.Height} px.");
            return true;
        });
    }

    private sealed record Rect(double Left, double Top, double Right, double Bottom, double Width, double Height);
}

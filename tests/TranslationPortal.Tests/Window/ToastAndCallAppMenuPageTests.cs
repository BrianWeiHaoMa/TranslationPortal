using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OperatedPageSession;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated headless Edge checks for confirmation toast clearance across Session and docked views in both arrival
/// orders (G18, G21, G24) and Incoming's call-app chooser menu scroll anchoring and removal-press guard across live
/// view updates (G13, P2).
/// </summary>
public sealed class ToastAndCallAppMenuPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice WeChat = new(@"C:\Apps\WeChat\WeChat.exe", "WeChat", "Tencent");
    private static readonly CallAppChoice Xbox = new(@"C:\Apps\Xbox\Xbox.exe", "Xbox", "Microsoft");
    private static readonly CallAppChoice Zoom = new(@"C:\Apps\Zoom\Zoom.exe", "Zoom", "Zoom Inc.");

    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    public void Confirmation_toasts_stay_clear_of_transcript_text_pinned_rows_banners_and_menus_in_both_arrival_orders(
        int width, int height, bool docked)
    {
        using var app = new AppRig();
        SetupScrollingTranscriptWithBanners(app);
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), InstallPageTimers()], ToastProbeScript, page =>
        {
            if (docked)
            {
                page.ClickId("nav-outgoing");
                Assert.True(page.Evaluate<bool>("!document.getElementById('live-transcript-dock').hidden"));
            }

            Assert.True(page.Evaluate<bool>("!document.getElementById('setbacks').hidden && !document.getElementById('save-feedback').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript').scrollHeight > document.getElementById('transcript').clientHeight"));

            VerifySpeechFirstOrder(app, page, docked, ref intentCursor, ref sentCursor);
            VerifyToastFirstOrder(app, page, docked, ref intentCursor, ref sentCursor);
            return 0;
        });
    }

    [Fact]
    public void A_toast_yields_when_no_unobstructed_spot_exists_and_never_delays_acknowledgment()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();
        for (var n = 1; n <= 10; n++) VoiceUtterance(app, n, $"発言 {n}", $"Message {n} filling the clamped view.");

        Assert.False((bool)app.PageAsksIncoming("on", 901)["accepted"]!);
        app.Settle();
        var sentCursor = app.Sent.Count;

        // On a short narrow clamped viewport with a refusal banner at the top and a full transcript filling the bottom,
        // no unobstructed slot exists: the toast must yield rather than cover text or delay G18 acknowledgment.
        OperateAtCssViewport(384, 310, [.. app.Sent.Select(Deliver), InstallPageTimers()], ToastProbeScript, page =>
        {
            Assert.False(page.Evaluate<bool>("document.getElementById('setbacks').hidden"));
            page.Evaluate<bool>("(window.tpToasts.show('save', 'Change saved.'), true)");
            Assert.Equal("yielded", page.Evaluate<string>("document.getElementById('toasts').dataset.place || ''"));
            Assert.Equal(0, page.Evaluate<int>("tpToastProbe.shownToastCount()"));
            DeliverSpeechAndAssertVoiced(app, page, 11, "すぐ行きます", "On my way right now.", ref sentCursor,
                beforeAck: () => Assert.True(page.Evaluate<bool>("tpToastProbe.ackVisible(11)")));
            Assert.Equal(0, page.Evaluate<int>("tpToastProbe.shownToastCount()"));
            return 0;
        });
    }

    [Fact]
    public void Call_app_menu_anchors_pointed_program_across_F9_process_changes_and_saves_with_keyboard_navigation_intact()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var (pid, xboxProcess) = SeedCallAppProcesses(app);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        app.PageLoaded();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], CallAppProbeScript, page =>
        {
            var (weChatPoint, initialTop, initialScroll) = OpenAndWheelScrollToWeChat(page);
            VerifyF9AndProcessChangesKeepWeChatAnchored(app, page, weChatPoint, initialTop, initialScroll, ref pid, ref sentCursor);
            VerifyRemovalPressGuardAndCallAppSaves(app, page, weChatPoint, xboxProcess, ref intentCursor, ref sentCursor);
            VerifyMenuKeyboardNavigationAndEscape(page);
            return 0;
        });
    }

    private static void SetupScrollingTranscriptWithBanners(AppRig app)
    {
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.NotNull(app.Settings.CreateProfile("Ranked squad", Language.Japanese, Language.English, "").ProfileId);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();
        for (var n = 1; n <= 14; n++) VoiceUtterance(app, n, $"発言 {n} を確認してください。", $"Check utterance {n} in the live transcript.");
        using (app.DenyCreatingSettingsFiles()) Assert.False((bool)ThemePage.Choose(app, "light", 901)["accepted"]!);
        Assert.False((bool)app.PageAsksIncoming("on", 902)["accepted"]!);
        app.Settle();
    }

    private static void VerifySpeechFirstOrder(
        AppRig app, PointerSession page, bool docked, ref int intentCursor, ref int sentCursor)
    {
        ScrollToastTriggerIntoView(page, docked);
        page.Evaluate<bool>("tpToastProbe.recordLayout('before-first')");
        TriggerConfirmedToast(app, page, docked, ref intentCursor, ref sentCursor);
        Assert.Equal(1, page.Evaluate<int>("tpToastProbe.shownToastCount()"));
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.sameLayout('before-first')"));
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.checkClear('entry-14', false)"));
        CloseToastByPointer(page);
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.sameLayout('before-first')"));
    }

    private static void VerifyToastFirstOrder(
        AppRig app, PointerSession page, bool docked, ref int intentCursor, ref int sentCursor)
    {
        var listCenter = page.Evaluate<double[]>("tpToastProbe.centre('#transcript')");
        page.Move(listCenter[0], listCenter[1]);
        for (var turn = 0; turn < 6; turn++) page.Wheel(listCenter[0], listCenter[1], -240);
        Assert.True(page.WaitForScrollSettled("transcript", "list.scrollTop < list.scrollHeight - list.clientHeight - 40"));
        var heldScrollBefore = page.Evaluate<double>("document.getElementById('transcript').scrollTop");
        if (!docked) DeliverSpeechAndAssertVoiced(app, page, 15, "次の一言", "Next utterance before toast.", ref sentCursor);

        var nextNumber = docked ? 15 : 16;
        ScrollToastTriggerIntoView(page, docked);
        page.Evaluate<bool>("tpToastProbe.recordLayout('before-second')");
        TriggerConfirmedToast(app, page, docked, ref intentCursor, ref sentCursor);
        Assert.Equal(1, page.Evaluate<int>("tpToastProbe.shownToastCount()"));
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.sameLayout('before-second')"));
        Assert.Equal(heldScrollBefore, page.Evaluate<double>("document.getElementById('transcript').scrollTop"), 1.0);

        // Opening #profile-chip while the toast shows shifts it clear of the open menu without touching the transcript.
        page.ClickId("profile-chip");
        Assert.False(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"));
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.checkClear(null, false)"));
        page.Key("Escape", 27);
        Assert.True(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"));

        // Arriving utterance reveals in #transcript-pinned, stays unobscured at the exact acknowledgment boundary, and voices.
        DeliverSpeechAndAssertVoiced(app, page, nextNumber, "右に敵が二人いる", "Two enemies on the right, watch out.", ref sentCursor,
            beforeAck: () =>
            {
                Assert.True(page.Evaluate<bool>("!document.getElementById('transcript-pinned').hidden"));
                Assert.Equal("", page.Evaluate<string>($"tpToastProbe.ackClear({nextNumber})"));
                Assert.True(page.Evaluate<bool>($"tpToastProbe.ackVisible({nextNumber})"));
                Assert.Equal("", page.Evaluate<string>("tpToastProbe.checkClear('transcript-pinned', true)"));
                Assert.Equal(heldScrollBefore, page.Evaluate<double>("document.getElementById('transcript').scrollTop"), 1.0);
            });
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.checkClear('transcript-pinned', true)"));

        // Jump back to live bottom and check live-bottom arrival + #transcript-type clearance while toast still shows.
        page.ClickId("transcript-jump");
        Assert.True(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"));
        var finalNumber = nextNumber + 1;
        DeliverSpeechAndAssertVoiced(app, page, finalNumber, "了解しました", "Understood, moving in now.", ref sentCursor,
            beforeAck: () =>
            {
                Assert.Equal("", page.Evaluate<string>($"tpToastProbe.ackClear({finalNumber})"));
                Assert.True(page.Evaluate<bool>($"tpToastProbe.ackVisible({finalNumber})"));
                Assert.Equal("", page.Evaluate<string>($"tpToastProbe.checkClear('entry-{finalNumber}', false)"));
            });

        if (page.Evaluate<bool>("tpToastProbe.isShown(document.getElementById('transcript-type-open'))"))
        {
            page.ClickId("transcript-type-open");
            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-type-field').hidden"));
            Assert.Equal("", page.Evaluate<string>($"tpToastProbe.checkClear('entry-{finalNumber}', false)"));
        }

        CloseToastByPointer(page);
        Assert.Equal("", page.Evaluate<string>("tpToastProbe.sameLayout('before-second')"));
    }

    private static (int NextPid, StandInProcess XboxProcess) SeedCallAppProcesses(AppRig app)
    {
        var pid = 200;
        foreach (var name in new[]
        {
            "AlphaCall", "BetaTalk", "Chime", "Discord", "Element", "FaceApp", "Gather", "Huddle",
            "Intercom", "Jitsi", "KakaoTalk", "Line", "Meet", "Mumble", "NextTalk", "Orbit",
            "Pumble", "RingCentral", "Signal", "Slack", "Teams", "Viber", "WeChat", "Wire",
        })
        {
            var id = pid++;
            app.Edge.AddProcess(id, 0, id + 1000, $@"C:\Apps\{name}\{name}.exe", name, name + " Corp.", format: new AudioFormat(Rate, 1));
        }

        var xbox = app.Edge.AddProcess(pid++, 0, 2000, Xbox.Path, Xbox.ProductName, Xbox.CompanyName, format: new AudioFormat(Rate, 1));
        app.Edge.AddProcess(pid++, 0, 2001, Zoom.Path, Zoom.ProductName, Zoom.CompanyName, format: new AudioFormat(Rate, 1));
        return (pid, xbox);
    }

    private static (double[] Point, double Top, double ScrollTop) OpenAndWheelScrollToWeChat(PointerSession page)
    {
        page.ClickId("incoming-summary-call-app");
        Assert.False(page.Evaluate<bool>("document.getElementById('incoming-call-app-menu').hidden"));
        Assert.True(page.Evaluate<bool>("document.getElementById('incoming-call-app-menu').scrollHeight > document.getElementById('incoming-call-app-menu').clientHeight"));
        Assert.Equal("call-app-menu-0", page.Evaluate<string>("document.activeElement.id"));

        var menuCenter = page.Evaluate<double[]>("tpCallAppProbe.menuCentre()");
        page.Move(menuCenter[0], menuCenter[1]);
        var weChatJs = JsonSerializer.Serialize(WeChat.Path);
        for (var turn = 0; turn < 12 && !page.Evaluate<bool>($"tpCallAppProbe.inMenuView({weChatJs})"); turn++)
        {
            page.Wheel(menuCenter[0], menuCenter[1], 140);
            Assert.True(page.WaitForScrollSettled("incoming-call-app-menu"));
        }

        Assert.True(page.Evaluate<bool>($"tpCallAppProbe.inMenuView({weChatJs})"), "WeChat did not scroll into view");
        var point = page.Evaluate<double[]>($"tpCallAppProbe.itemCentre({weChatJs})");
        page.Move(point[0], point[1]);
        var top = page.Evaluate<double>($"tpCallAppProbe.itemTop({weChatJs})");
        var scrollTop = page.Evaluate<double>("document.getElementById('incoming-call-app-menu').scrollTop");
        Assert.True(scrollTop > 0);
        Assert.Equal(WeChat.Path, page.Evaluate<string>($"tpCallAppProbe.keyAt({point[0]}, {point[1]})"));
        return (point, top, scrollTop);
    }

    private static void VerifyF9AndProcessChangesKeepWeChatAnchored(
        AppRig app, PointerSession page, double[] weChatPoint, double initialTop, double initialScroll, ref int pid, ref int sentCursor)
    {
        var weChatJs = JsonSerializer.Serialize(WeChat.Path);
        void AssertWeChatAnchored()
        {
            Assert.Equal(initialTop, page.Evaluate<double>($"tpCallAppProbe.itemTop({weChatJs})"), 0.5);
            Assert.Equal(WeChat.Path, page.Evaluate<string>($"tpCallAppProbe.keyAt({weChatPoint[0]}, {weChatPoint[1]})"));
        }

        for (var press = 0; press < 3; press++)
        {
            app.Tap(KeyboardKey.F9);
            DeliverNew(app, page, ref sentCursor);
            Assert.False(page.Evaluate<bool>("document.getElementById('incoming-call-app-menu').hidden"));
            Assert.Equal(initialScroll, page.Evaluate<double>("document.getElementById('incoming-call-app-menu').scrollTop"), 0.5);
            AssertWeChatAnchored();
        }

        app.Edge.AddProcess(pid++, 0, 2002, @"C:\Apps\ZzzTalk\ZzzTalk.exe", "ZzzTalk", "Zzz Corp.", format: new AudioFormat(Rate, 1));
        app.Settle();
        DeliverNew(app, page, ref sentCursor);
        AssertWeChatAnchored();

        var addedAbove = app.Edge.AddProcess(pid++, 0, 2003, @"C:\Apps\AAFirst\AAFirst.exe", "AAFirst", "AA Corp.", format: new AudioFormat(Rate, 1));
        app.Settle();
        DeliverNew(app, page, ref sentCursor);
        Assert.True(page.Evaluate<double>("document.getElementById('incoming-call-app-menu').scrollTop") > initialScroll);
        AssertWeChatAnchored();

        app.Edge.RemoveProcess(addedAbove);
        app.Settle();
        DeliverNew(app, page, ref sentCursor);
        AssertWeChatAnchored();
    }

    private static void VerifyRemovalPressGuardAndCallAppSaves(
        AppRig app, PointerSession page, double[] weChatPoint, StandInProcess xboxProcess, ref int intentCursor, ref int sentCursor)
    {
        var weChatJs = JsonSerializer.Serialize(WeChat.Path);
        var xboxJs = JsonSerializer.Serialize(Xbox.Path);
        var zoomJs = JsonSerializer.Serialize(Zoom.Path);

        // Press spanning removal of Xbox must not choose the replacement row (Zoom) that slides under the pointer.
        Assert.True(page.Evaluate<bool>($"tpCallAppProbe.inMenuView({xboxJs})"));
        var xboxPoint = page.Evaluate<double[]>($"tpCallAppProbe.itemCentre({xboxJs})");
        var intentsBeforeRemovalPress = page.Intents().Length;
        page.Move(xboxPoint[0], xboxPoint[1]);
        page.Press(xboxPoint[0], xboxPoint[1]);
        app.Edge.RemoveProcess(xboxProcess);
        app.Settle();
        DeliverNew(app, page, ref sentCursor);
        Assert.False(page.Evaluate<bool>($"tpCallAppProbe.inMenuView({xboxJs})"));
        Assert.Equal(Zoom.Path, page.Evaluate<string>($"tpCallAppProbe.keyAt({xboxPoint[0]}, {xboxPoint[1]})"));
        page.Release(xboxPoint[0], xboxPoint[1]);
        Assert.Equal(intentsBeforeRemovalPress, page.Intents().Length);

        // Accepted choice at stationary WeChat coordinates keeps menu open, ticked, scrolled, and focus in view.
        ClickPoint(page, weChatPoint[0], weChatPoint[1]);
        var chooseIntent = JsonNode.Parse(page.Intents().Last())!;
        Assert.Equal("choose-call-app", (string?)chooseIntent["name"]);
        Assert.Equal(WeChat.Path, (string?)chooseIntent["arguments"]!["path"]);
        AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
        Assert.False(page.Evaluate<bool>("document.getElementById('incoming-call-app-menu').hidden"));
        Assert.Equal("WeChat", page.TextOf("incoming-summary-call-app-name"));
        Assert.True(page.Evaluate<bool>($"tpCallAppProbe.isSelected({weChatJs})"));
        Assert.True(page.Evaluate<double>("document.getElementById('incoming-call-app-menu').scrollTop") > 0);
        Assert.True(page.Evaluate<bool>("tpCallAppProbe.activeInView()"));

        // Refused save leaves WeChat ticked, shows #save-feedback, and preserves scroll position.
        Assert.True(page.Evaluate<bool>($"tpCallAppProbe.inMenuView({zoomJs})"));
        var zoomPoint = page.Evaluate<double[]>($"tpCallAppProbe.itemCentre({zoomJs})");
        ClickPoint(page, zoomPoint[0], zoomPoint[1]);
        using (app.DenyCreatingSettingsFiles()) AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);

        Assert.False(page.Evaluate<bool>("document.getElementById('incoming-call-app-menu').hidden"));
        Assert.False(page.Evaluate<bool>("document.getElementById('save-feedback').hidden"));
        Assert.True(page.Evaluate<bool>($"tpCallAppProbe.isSelected({weChatJs})"));
        Assert.False(page.Evaluate<bool>($"tpCallAppProbe.isSelected({zoomJs})"));
        Assert.True(page.Evaluate<double>("document.getElementById('incoming-call-app-menu').scrollTop") > 0);
    }

    private static void VerifyMenuKeyboardNavigationAndEscape(PointerSession page)
    {
        page.Key("End", 35);
        Assert.Equal("call-app-menu-settings", page.Evaluate<string>("document.activeElement.id"));
        Assert.True(page.Evaluate<bool>("tpCallAppProbe.activeInView()"));
        page.Key("ArrowUp", 38);
        Assert.NotEqual("call-app-menu-settings", page.Evaluate<string>("document.activeElement.id"));
        Assert.True(page.Evaluate<bool>("tpCallAppProbe.activeInView()"));
        page.Key("ArrowDown", 40);
        Assert.Equal("call-app-menu-settings", page.Evaluate<string>("document.activeElement.id"));
        page.Key("Home", 36);
        Assert.Equal("call-app-menu-0", page.Evaluate<string>("document.activeElement.id"));
        Assert.True(page.Evaluate<bool>("tpCallAppProbe.activeInView()"));
        page.Key("Escape", 27);
        Assert.True(page.Evaluate<bool>("document.getElementById('incoming-call-app-menu').hidden"));
        Assert.Equal("incoming-summary-call-app", page.Evaluate<string>("document.activeElement.id"));
    }

    private static void ProduceUtterance(AppRig app, string recognized, string translated)
    {
        app.Hold();
        app.Steps.EndRecognize(recognized);
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize();
    }

    private static void VoiceUtterance(AppRig app, int number, string recognized, string translated)
    {
        ProduceUtterance(app, recognized, translated);
        app.Acknowledge(number);
        app.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("voiced", (string?)app.Entry(number)["outcome"]);
    }

    private static void DeliverSpeechAndAssertVoiced(
        AppRig app, PointerSession page, int number, string recognized, string translated, ref int sentCursor, Action? beforeAck = null)
    {
        ProduceUtterance(app, recognized, translated);
        app.Settle();
        DeliverNew(app, page, ref sentCursor);
        beforeAck?.Invoke();
        AcknowledgeEntry(app, page, number, ref sentCursor);
        Assert.Equal("voiced", (string?)app.Entry(number)["outcome"]);
    }

    private static void ScrollToastTriggerIntoView(PointerSession page, bool docked)
    {
        if (!docked) page.Evaluate<bool>("(document.getElementById('empty-conversation').scrollIntoView({ block: 'nearest' }), new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(true)))))");
    }

    private static void TriggerConfirmedToast(AppRig app, PointerSession page, bool docked, ref int intentCursor, ref int sentCursor)
    {
        var openMic = docked && page.Evaluate<string>("document.getElementById('outgoing-capture-open-mic').getAttribute('aria-checked')") == "true";
        page.ClickId(!docked ? "empty-conversation" : openMic ? "outgoing-capture-push-to-talk" : "outgoing-capture-open-mic");
        AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
    }

    private static void CloseToastByPointer(PointerSession page)
    {
        var at = page.Evaluate<double[]>("tpToastProbe.centre('#toasts .toast-close')");
        ClickPoint(page, at[0], at[1]);
        Assert.Equal(0, page.Evaluate<int>("tpToastProbe.shownToastCount()"));
    }

    private static void ClickPoint(PointerSession page, double x, double y) { page.Move(x, y); page.Press(x, y); page.Release(x, y); }

    private const string ToastProbeScript = """
        window.tpToastProbe = (() => {
          const layouts = {}, ackClear = {};
          const isShown = el => !!el && el.getClientRects().length > 0 && !el.closest('[hidden]') && getComputedStyle(el).visibility === 'visible';
          const overlaps = (a, b) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > 0.5 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 0.5;
          function seenBox(el) {
            const b = el.getBoundingClientRect();
            let [l, t, r, bt] = [Math.max(b.left, 0), Math.max(b.top, 0), Math.min(b.right, innerWidth), Math.min(b.bottom, innerHeight)];
            for (let p = el.parentElement; p && p !== document.documentElement; p = p.parentElement) {
              const st = getComputedStyle(p);
              if (st.overflowX === 'visible' && st.overflowY === 'visible') continue;
              const c = p.getBoundingClientRect();
              [l, t, r, bt] = [Math.max(l, c.left), Math.max(t, c.top), Math.min(r, c.right), Math.min(bt, c.bottom)];
            }
            return r - l > 0.5 && bt - t > 0.5 ? { left: l, top: t, right: r, bottom: bt } : null;
          }
          const shownToasts = () => [...document.querySelectorAll('#toasts .toast')].filter(isShown);
          const snap = () => [...document.querySelectorAll('.view > *, .view-chrome > *, .status > *')].filter(el => el.id !== 'toasts')
            .map(el => { const b = el.getBoundingClientRect(); return { name: el.id || el.className || el.tagName, box: [b.left, b.top, b.width, b.height] }; });
          function glyphsClear(container, toastBox) {
            const clip = container && isShown(container) ? seenBox(container) : null;
            if (!clip) return 'target missing: ' + (container?.id || 'null');
            const walker = document.createTreeWalker(container, NodeFilter.SHOW_TEXT), range = document.createRange();
            let node, checked = 0;
            while ((node = walker.nextNode())) {
              const text = node.nodeValue || '';
              for (let i = 0; i < text.length; i++) {
                if (/\s/.test(text[i])) continue;
                range.setStart(node, i); range.setEnd(node, i + 1);
                for (const rect of range.getClientRects()) {
                  if (rect.width <= 0.5 || rect.height <= 0.5 || !overlaps(clip, rect)) continue;
                  checked++;
                  if (toastBox && overlaps(toastBox, rect)) return 'toast covers glyph "' + text[i] + '" in #' + container.id;
                  const cx = (Math.max(rect.left, clip.left) + Math.min(rect.right, clip.right)) / 2;
                  const cy = (Math.max(rect.top, clip.top) + Math.min(rect.bottom, clip.bottom)) / 2;
                  if (document.elementFromPoint(cx, cy)?.closest('#toasts')) return 'toast intercepts hit-point on "' + text[i] + '" in #' + container.id;
                }
              }
            }
            return checked > 0 ? '' : 'checked zero visible glyphs in #' + container.id;
          }
          function checkClear(textTargetId, requirePinned) {
            const toasts = shownToasts();
            if (toasts.length !== 1) return 'expected 1 toast, saw ' + toasts.length;
            const toast = toasts[0], card = toast.getBoundingClientRect();
            const hit = document.elementFromPoint(card.left + card.width / 2, card.top + card.height / 2);
            if (!toast.contains(hit)) return 'toast covered by ' + (hit?.id || hit?.className || 'nothing');
            const sel = 'button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"]), #transcript, #transcript-pinned, #live-transcript-dock, .transcript-pane, #transcript-type, #setbacks > :not([hidden]), #note:not([hidden]), #save-feedback:not([hidden]), .chip-menu:not([hidden])';
            for (const el of document.querySelectorAll(sel)) {
              if (!isShown(el) || el.closest('#toasts')) continue;
              const seen = seenBox(el);
              if (seen && overlaps(card, seen)) return 'toast covers ' + (el.id || el.className || el.tagName);
            }
            if (textTargetId) { const err = glyphsClear(document.getElementById(textTargetId), card); if (err) return err; }
            if (requirePinned && !isShown(document.getElementById('transcript-pinned'))) return '#transcript-pinned is not shown';
            return '';
          }
          const webview = window.chrome.webview, origPost = webview.postMessage.bind(webview);
          webview.postMessage = message => {
            if (message?.type === 'acknowledged' && shownToasts().length > 0) {
              const pinned = document.getElementById('transcript-pinned');
              ackClear[message.number] = checkClear(isShown(pinned) ? 'transcript-pinned' : 'entry-' + message.number, false);
            }
            origPost(message);
          };
          return {
            isShown,
            shownToastCount: () => shownToasts().length,
            centre: sel => { const b = document.querySelector(sel).getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2]; },
            recordLayout: name => (layouts[name] = snap(), true),
            sameLayout: name => {
              const before = layouts[name], now = snap();
              if (!before || before.length !== now.length) return 'child count changed from ' + before?.length + ' to ' + now.length;
              for (let i = 0; i < before.length; i++)
                if (before[i].name !== now[i].name || before[i].box.some((v, idx) => Math.abs(v - now[i].box[idx]) > 0.5))
                  return before[i].name + ' moved from ' + JSON.stringify(before[i].box) + ' to ' + JSON.stringify(now[i].box);
              return '';
            },
            checkClear,
            ackClear: number => ackClear[number] ?? 'missing ack snapshot for ' + number,
            ackVisible: number => {
              const idx = window.standInPosted.findLastIndex(m => { const o = JSON.parse(m); return o.type === 'acknowledged' && o.number === number; });
              return idx >= 0 && window.standInShown[idx]?.TranslationVisible === true;
            },
          };
        })();
        """;

    private const string CallAppProbeScript = """
        window.tpCallAppProbe = (() => {
          const menu = () => document.getElementById('incoming-call-app-menu');
          const findItem = path => [...menu().querySelectorAll('[role="menuitem"]')].find(el => el.dataset.focusKey === path) || null;
          return {
            menuCentre: () => { const b = menu().getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2]; },
            inMenuView: path => { const i = findItem(path); if (!i) return false; const m = menu().getBoundingClientRect(), b = i.getBoundingClientRect(); return b.top >= m.top + 8 && b.bottom <= m.bottom - 8; },
            itemCentre: path => { const b = findItem(path).getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2]; },
            itemTop: path => findItem(path).getBoundingClientRect().top,
            keyAt: (x, y) => document.elementFromPoint(x, y)?.closest?.('[role="menuitem"]')?.dataset.focusKey || '',
            isSelected: path => { const i = findItem(path); return !!i && i.classList.contains('is-selected') && i.disabled; },
            activeInView: () => { const a = document.activeElement; if (!menu().contains(a)) return false; const m = menu().getBoundingClientRect(), b = a.getBoundingClientRect(); return b.top >= m.top - 0.5 && b.bottom <= m.bottom + 0.5; },
          };
        })();
        """;
}

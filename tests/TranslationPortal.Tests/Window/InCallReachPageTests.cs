using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Mid-call reach at the smallest admitted window (G16, G19, G21, G24): the engine-failure banner's remedies stay in
/// sight and take a click under a device banner stacked above it; two profiles show both directions' language pairs on
/// the header's chip below 1080 px; a confirmation toast shown while a menu, a banner and the dock are open stays seen
/// and leaves Type to speak and Send uncovered; and conversation memory's Clear stays in sight and operable with a banner
/// shown, a hidden key reminder handing its focus on. Operated by real pointer and keys on the shipped page, relayed to
/// the composition.
/// </summary>
public sealed class InCallReachPageTests
{
    private static readonly string KeyStored = EngineMessages.CloudKey(EngineName.Gemini, GeminiKeyStatus.Saved("synthetic-reach-key-R4C8", true), false, null);

    // `reach.seen(id)`: the element is inside the viewport and is what the pointer meets at its centre, unscrolled.
    private const string Probes = """
        window.reach = {
          seen(id) {
            const element = document.getElementById(id);
            if (!element || !element.getClientRects().length) return id + ' is not shown';
            const box = element.getBoundingClientRect();
            const x = box.left + box.width / 2, y = box.top + box.height / 2;
            if (box.top < 0 || box.left < 0 || box.bottom > innerHeight + 0.5 || box.right > innerWidth + 0.5) return id + ' is off screen at ' + JSON.stringify(box);
            const hit = document.elementFromPoint(x, y);
            return element.contains(hit) ? '' : id + ' is covered by ' + (hit?.id || hit?.className || hit?.tagName);
          },
          centre(id) {
            const box = document.getElementById(id).getBoundingClientRect();
            return [box.left + box.width / 2, box.top + box.height / 2];
          },
          besideNote(id) {
            const note = document.getElementById('engine-fallback-note').getBoundingClientRect();
            const button = document.getElementById(id).getBoundingClientRect();
            return button.left > note.right - 0.5 && button.top < note.bottom && button.bottom > note.bottom - 10;
          },
          scrolls() { return [...document.querySelectorAll('.view-chrome, #setbacks, .side')].map(element => element.scrollTop).join(','); },
        };
        """;

    public static TheoryData<int, int, ThemeChoice> Sizes()
    {
        TheoryData<int, int, ThemeChoice> sizes = new();
        foreach (var (width, height) in new[] { (800, 580), (1280, 800), (533, 387) })
        {
            sizes.Add(width, height, ThemeChoice.Light);
            sizes.Add(width, height, ThemeChoice.Dark);
        }

        return sizes;
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Under_a_device_banner_the_engine_failure_remedies_are_in_sight_and_each_click_acts(int width, int height, ThemeChoice theme)
    {
        using var app = MicrophoneLostWhileTranslating(theme);
        // At 150 % text the two banners together are taller than the view: the device banner, which stopped the
        // direction, keeps the top, and the engine banner's remedies are reached by the keyboard (see Tab below).
        var stacked = height > 400;
        var view = stacked ? app.View.ToJsonString() : WithoutSetback(app.View);
        PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(KeyStored), Deliver(view), .. LocalFailing(2)];

        OperateAtCssViewport(width, height, steps, Probes, page =>
        {
            Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"), "The engine banner is not shown");
            Assert.Equal(stacked, !page.Evaluate<bool>("document.getElementById('refusal').hidden"));
            Assert.Equal("Open Engines", page.TextOf("engine-fallback-fix"));
            Assert.Equal("Switch to Gemini", page.TextOf("engine-fallback-switch"));
            AssertSeen(page, "engine-fallback-fix");
            AssertSeen(page, "engine-fallback-switch");
            if (stacked)
            {
                AssertSeen(page, "refusal");
            }

            Assert.Equal("0,0,0", page.Evaluate<string>("reach.scrolls()"));
            if (width >= 800)
            {
                // Beside the note, on its last line, not on a row of their own below it.
                Assert.True(page.Evaluate<bool>("reach.besideNote('engine-fallback-fix')"), "Open Engines is not beside the banner's note");
            }

            // Open Engines by pointer, where it stands: Engines opens.
            var fix = page.Evaluate<double[]>("reach.centre('engine-fallback-fix')");
            Click(page, fix);
            Assert.Equal("page", page.Evaluate<string>("document.getElementById('nav-engines').getAttribute('aria-current')"));
            return 0;
        });

        // A later failure offers the switch again; a click on it selects Gemini in the composition.
        app.Gemini.SetReady(true);
        app.Settle();
        OperateAtCssViewport(width, height, steps, Probes, page =>
        {
            AssertSeen(page, "engine-fallback-switch");
            Click(page, page.Evaluate<double[]>("reach.centre('engine-fallback-switch')"));
            var intent = JsonNode.Parse(Assert.Single(page.Intents()))!;
            Assert.Equal("choose-engine", (string?)intent["name"]);
            Assert.Equal("gemini", (string?)intent["arguments"]!["engine"]);
            page.Relay(app, 0);
            Assert.Equal(EngineName.Gemini, app.Settings.Current.Engine);
            Assert.True(page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"), "The banner stays after the switch");
            return 0;
        });
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void At_150_percent_text_both_banners_stay_reachable_by_keys_and_the_reached_remedy_takes_a_click(ThemeChoice theme)
    {
        using var app = MicrophoneLostWhileTranslating(theme);
        OperateAtCssViewport(533, 387, [.. app.Sent.Select(Deliver), Deliver(KeyStored), .. LocalFailing(2)], Probes, page =>
        {
            AssertSeen(page, "refusal");
            page.Evaluate<bool>("(document.querySelector('#refusal .message-close').focus(), true)");
            page.Key("Tab", 9);
            Assert.Equal("engine-fallback-fix", page.Evaluate<string>("document.activeElement.id"));
            page.Key("Tab", 9);
            Assert.Equal("engine-fallback-switch", page.Evaluate<string>("document.activeElement.id"));
            AssertSeen(page, "engine-fallback-switch");
            AssertSeen(page, "engine-fallback-fix");
            Click(page, page.Evaluate<double[]>("reach.centre('engine-fallback-fix')"));
            Assert.Equal("page", page.Evaluate<string>("document.getElementById('nav-engines').getAttribute('aria-current')"));
            return 0;
        });
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void A_rejected_key_under_a_device_banner_offers_Replace_key_in_sight_and_its_click_opens_the_key_field(int width, int height, ThemeChoice theme)
    {
        using var app = MicrophoneLostWhileTranslating(theme);
        app.Gemini.SetReady(true);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var view = height > 400 ? app.View.ToJsonString() : WithoutSetback(app.View);
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(KeyStored), Deliver(view),
            Deliver(Failed(1, EngineName.Gemini, FailureCause.KeyRejected))], Probes, page =>
        {
            Assert.Equal("Replace key", page.TextOf("engine-fallback-fix"));
            AssertSeen(page, "engine-fallback-fix");
            AssertSeen(page, "engine-fallback-switch");
            Click(page, page.Evaluate<double[]>("reach.centre('engine-fallback-fix')"));
            Assert.Equal("gemini-key", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            return 0;
        });
    }

    public static TheoryData<int, int, string, Language, Language, string, string> ChipCases()
    {
        TheoryData<int, int, string, Language, Language, string, string> cases = new();
        foreach (var (width, height) in new[] { (800, 580), (533, 387), (1079, 700) })
        {
            cases.Add(width, height, "Outgoing support desk for Tokyo customers", Language.MandarinChinese, Language.English, "JA → EN", "EN → ZH");
            cases.Add(width, height, "Apex", Language.Japanese, Language.Japanese, "JA → EN", "JA · voice only");
        }

        cases.Add(1280, 800, "Outgoing support desk for Tokyo customers", Language.MandarinChinese, Language.English, "", "");
        return cases;
    }

    [Theory]
    [MemberData(nameof(ChipCases))]
    public void Two_profiles_show_both_language_pairs_whole_below_1080_px_and_names_above(
        int width, int height, string outgoingName, Language incomingUser, Language incomingCall, string outgoingPair, string incomingPair)
    {
        using var app = new AppRig();
        var outgoing = app.Settings.CreateProfile(outgoingName, Language.Japanese, Language.English, "").ProfileId!;
        app.Settings.CreateProfile("Incoming escalations from Shanghai partner", incomingUser, incomingCall, "");
        Assert.True(app.Settings.SelectProfile(outgoing).IsSaved);
        app.PageLoaded();
        const string HeaderBoxes = """
            [...document.querySelectorAll('.status, .status-group, #engine-chip')].map(element => {
              const box = element.getBoundingClientRect(); return [box.x, box.y, box.width, box.height].join(',');
            }).join(' | ') + ' | ' + (() => { const box = document.getElementById('profile-chip').getBoundingClientRect(); return [box.x, box.y, box.height].join(','); })()
            """;
        const string ChipReads = """
            JSON.stringify((() => {
              const chip = document.getElementById('profile-chip').getBoundingClientRect();
              return [...document.querySelectorAll('#active-profile .profile-direction')].map(part => {
                const pair = part.querySelector('.direction-pair'), name = part.querySelector('.direction-name');
                const shown = pair.getClientRects().length ? pair : name;
                const box = shown.getBoundingClientRect();
                const icon = part.querySelector('.icon').getBoundingClientRect();
                return {
                  text: shown.textContent, pair: shown === pair, whole: shown.scrollWidth <= shown.clientWidth + 0.5,
                  inside: box.left >= chip.left - 0.5 && box.right <= chip.right + 0.5 && box.top >= chip.top - 0.5 && box.bottom <= chip.bottom + 0.5,
                  iconSeen: icon.width > 0 && icon.left >= chip.left && icon.right <= box.left + 0.5,
                };
              });
            })())
            """;

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            var before = page.Evaluate<string>(HeaderBoxes);
            // Choose the Incoming profile from the chip's own menu, by pointer.
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-separate");
            var relayed = page.Relay(app, 0);
            page.ClickId("profile-menu-incoming-1");
            page.Relay(app, relayed);
            Assert.NotNull(app.Settings.Current.IncomingProfileId);
            page.Key("Escape", 27);
            Assert.Equal(before, page.Evaluate<string>(HeaderBoxes));

            var parts = JsonNode.Parse(page.Evaluate<string>(ChipReads))!.AsArray();
            Assert.Equal(2, parts.Count);
            var compact = width < 1080;
            Assert.Equal(compact ? outgoingPair : outgoingName, (string?)parts[0]!["text"]);
            Assert.Equal(compact ? incomingPair : "Incoming escalations from Shanghai partner", (string?)parts[1]!["text"]);
            foreach (var part in parts)
            {
                Assert.Equal(compact, (bool)part!["pair"]!);
                Assert.True((bool)part["inside"]!, "Outside the chip: " + part.ToJsonString());
                Assert.True((bool)part["iconSeen"]!, "Direction icon not seen: " + part.ToJsonString());
                if (compact)
                {
                    Assert.True((bool)part["whole"]!, "Pair cut short: " + part.ToJsonString());
                }
            }

            // The names, and each direction's languages, stay in the tooltip and the accessible name.
            var label = page.Evaluate<string>("document.getElementById('profile-chip').getAttribute('aria-label')");
            Assert.Equal(label, "Profiles. " + page.Evaluate<string>("document.getElementById('profile-chip').title"));
            Assert.Contains("Outgoing: " + outgoingName + ", Japanese to English", label, StringComparison.Ordinal);
            Assert.Contains("Incoming: Incoming escalations from Shanghai partner, ", label, StringComparison.Ordinal);
            return 0;
        });
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void A_toast_shown_with_a_menu_a_banner_and_the_dock_open_is_seen_and_leaves_Type_to_speak_uncovered(int width, int height, ThemeChoice theme)
    {
        using var app = Translating(theme);
        app.Settings.CreateProfile("Ranked squad", Language.Japanese, Language.English, "");
        app.Settle();
        PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(KeyStored), .. LocalFailing(1)];
        OperateAtCssViewport(width, height, steps, Probes, page =>
        {
            // At 1280 px the transcript is docked beside another view, its bar inside; at 800 px Session holds it.
            if (width >= 1100)
            {
                page.ClickId("nav-profiles");
                Assert.True(page.Evaluate<bool>("!document.getElementById('live-transcript-dock').hidden && !!document.querySelector('#live-transcript-dock #transcript-type')"));
            }

            Assert.False(page.Evaluate<bool>("document.getElementById('setbacks').hidden"), "No banner");
            AssertSeen(page, "transcript-type-open");

            // A profile picked from the chip's menu: the menu stays open and the selection is confirmed in a toast.
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-item-1");
            page.Relay(app, 0);
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"), "The menu closed");
            Assert.Equal(1, page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length"));
            AssertToastSeen(page);
            AssertSeen(page, "transcript-type-open");
            // The toast lies clear of the banners and the open menu, not over or under them.
            Assert.Equal("", page.Evaluate<string>("""
                (() => { const toast = document.querySelector('#toasts .toast').getBoundingClientRect();
                  return [...document.querySelectorAll('#setbacks > :not([hidden]), #profile-menu:not([hidden])')].filter(each => {
                    const box = each.getBoundingClientRect();
                    return box.width > 0 && toast.left < box.right && box.left < toast.right && toast.top < box.bottom && box.top < toast.bottom;
                  }).map(each => each.id || each.className).join(', '); })()
                """));
            // Low, the toast leaves the open menu's choices uncovered and, where the menu does not lie over it, the banner's remedy.
            if (width >= 1100)
            {
                AssertSeen(page, "engine-fallback-fix");
            }

            AssertSeen(page, "profile-menu-item-0");
            AssertSeen(page, "profile-menu-item-1");

            // Opened, the field and Send stay uncovered too.
            Click(page, page.Evaluate<double[]>("reach.centre('transcript-type-open')"));
            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-type-field').hidden"), "The field did not open");
            page.TypeText("Watch the left");
            page.Evaluate<bool>("new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))))");
            AssertToastSeen(page);
            AssertSeen(page, "transcript-type-input");
            AssertSeen(page, "transcript-type-send");
            Click(page, page.Evaluate<double[]>("reach.centre('transcript-type-send')"));
            Assert.Contains(page.Intents(), intent => intent.Contains("\"say-text\"", StringComparison.Ordinal));
            return 0;
        });
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void With_a_banner_shown_Clear_stays_in_sight_and_acts_by_pointer_and_by_keys(ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        var states = SessionFitStates.Ordinary(app);
        PageStep[] steps = [.. states.Shown(), states.Show(view => view["outgoing"]!["setback"] = SessionFitStates.Refusal())];
        OperateAtCssViewport(800, 580, steps, Probes, page =>
        {
            Assert.False(page.Evaluate<bool>("document.getElementById('refusal').hidden"), "No banner");
            AssertSeen(page, "empty-conversation");
            Assert.Equal("0,0,0", page.Evaluate<string>("reach.scrolls()"));
            Assert.Equal(0, page.Evaluate<int>("[...document.querySelectorAll('.side .key-unset')].filter(pill => pill.checkVisibility()).length"));
            Click(page, page.Evaluate<double[]>("reach.centre('empty-conversation')"));
            Assert.Single(page.Intents(), intent => intent.Contains("\"empty-conversation\"", StringComparison.Ordinal));

            // By keys: Tab from the control before it, then Enter.
            page.Evaluate<bool>("(document.getElementById('session-conversation-length').focus(), true)");
            page.Key("Tab", 9);
            Assert.Equal("empty-conversation", page.Evaluate<string>("document.activeElement.id"));
            page.KeyWithText("Enter", 13, "\r");
            Assert.Equal(2, page.Intents().Count(intent => intent.Contains("\"empty-conversation\"", StringComparison.Ordinal)));
            return 0;
        });
    }

    [Theory]
    [InlineData("session-outgoing-keys")]
    [InlineData("session-incoming-keys")]
    public void A_banner_arriving_while_a_key_reminder_holds_focus_hands_it_to_a_shown_control(string keys)
    {
        using var app = new AppRig();
        var states = SessionFitStates.Ordinary(app);
        OperateAtCssViewport(800, 580, states.Shown(), Probes, page =>
        {
            page.Evaluate<bool>($"(document.querySelector('#{keys} .key-unset').focus(), true)");
            Assert.True(page.Evaluate<bool>("document.activeElement.classList.contains('key-unset')"));
            var refused = states.View();
            refused["outgoing"]!["setback"] = SessionFitStates.Refusal();
            page.Deliver(refused.ToJsonString());
            Assert.False(page.Evaluate<bool>("document.getElementById('refusal').hidden"), "No banner");
            Assert.False(page.Evaluate<bool>($"document.querySelector('#{keys} .key-unset').checkVisibility()"), "The reminder still shows");
            var focused = page.Evaluate<string>("document.activeElement === document.body ? 'body' : (document.activeElement.id || document.activeElement.className)");
            Assert.True(page.Evaluate<bool>("document.activeElement !== document.body && document.activeElement.checkVisibility() && !!document.activeElement.closest('.side-card')"),
                "Focus went to " + focused);
            return 0;
        });
    }

    private static void AssertSeen(PointerSession page, string id)
    {
        var problem = page.Evaluate<string>("reach.seen('" + id + "')");
        Assert.True(problem == "", problem);
    }

    private static void AssertToastSeen(PointerSession page)
    {
        var toast = page.Evaluate<string>("""
            (() => {
              const card = document.querySelector('#toasts .toast');
              if (!card) return 'no toast';
              const box = card.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (box.top < 0 || box.bottom > innerHeight) return 'off screen';
              return card.contains(hit) ? '' : 'covered by ' + (hit?.id || hit?.className);
            })()
            """);
        Assert.True(toast == "", toast);
    }

    private static void Click(PointerSession page, double[] at)
    {
        page.Move(at[0], at[1]);
        page.Press(at[0], at[1]);
        page.Release(at[0], at[1]);
    }

    private static PageStep[] LocalFailing(int count) =>
        [.. Enumerable.Range(1, count).Select(number => Deliver(Failed(number, EngineName.Local, FailureCause.EngineError)))];

    private static string Failed(int number, EngineName engine, FailureCause cause) =>
        WindowMessages.Entry(new TranscriptEntry(number, 3, Direction.Outgoing, "こんにちは", null, UtteranceOutcome.Failed,
            new StepFailure(cause, "The engine stopped with an error."), Engine: engine));

    // At 150 % text one banner is what the view can show whole: the engine banner alone, the device banner withheld.
    private static string WithoutSetback(JsonObject view)
    {
        var copy = view.DeepClone().AsObject();
        copy["outgoing"]!["setback"] = null;
        return copy.ToJsonString();
    }

    /// <summary>Translating with everything present, then the microphone unplugged: Outgoing off, its banner raised (G21).</summary>
    private static AppRig MicrophoneLostWhileTranslating(ThemeChoice theme)
    {
        var app = new AppRig();
        try
        {
            Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
            var microphone = app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            app.PageLoaded();
            Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
            app.Settle();
            microphone.Remove();
            app.Settle();
            Assert.NotNull(app.View["outgoing"]!["setback"]);
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static AppRig Translating(ThemeChoice theme)
    {
        var app = new AppRig();
        try
        {
            Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            app.PageLoaded();
            Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
            app.Settle();
            Assert.True((bool)app.View["outgoing"]!["canSayText"]!);
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }
}

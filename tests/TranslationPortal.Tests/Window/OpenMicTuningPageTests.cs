using System.Text.Json;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Open mic sensitivity on Settings → Outgoing (G9, G23, State: Settings), operated with the browser's own pointer and
/// key input: three stops in one Tab stop inside Open mic timing, settable while Push-to-talk dims the group and dimmed
/// with it, the saved stop the only one marked, quick choices saved in the order made, a refused save leaving the saved
/// stop marked, and the group whole inside its card at the usual and smallest windows, at 150 %, docked or not, in both
/// themes.
/// </summary>
public sealed class OpenMicTuningPageTests
{
    private static readonly string[] Stops = ["low", "normal", "high"];

    public static TheoryData<int, int, bool, ThemeChoice> Viewports()
    {
        TheoryData<int, int, bool, ThemeChoice> cases = new();
        // 1280 × 800 docked and not; 800 × 580; the smallest window at 150 % (533 × 387 CSS pixels).
        foreach (var (width, height, docked) in new[] { (1280, 800, false), (1280, 800, true), (800, 580, false), (533, 387, true) })
        {
            cases.Add(width, height, docked, ThemeChoice.Light);
            cases.Add(width, height, docked, ThemeChoice.Dark);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public void Every_stop_is_chosen_by_pointer_and_by_keys_under_either_capture_style_and_the_group_fits_its_card(int width, int height, bool docked, ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        }

        app.Settle();
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-outgoing");
            Assert.Equal("Open mic sensitivity", page.TextOf("open-mic-sensitivity-label"));
            Assert.Equal("LowNormalHigh", page.TextOf("open-mic-sensitivity"));
            Assert.StartsWith("Default: Normal.", page.TextOf("open-mic-sensitivity-hint"), StringComparison.Ordinal);
            AssertChosen(page, "normal");

            // Push-to-talk is chosen: the group and its label are dimmed, and every stop is still settable.
            AssertDimmed(page, dimmed: true);
            AssertFits(page, docked);
            foreach (var stop in new[] { "high", "low" })
            {
                page.ClickId(Button(stop));
                relayed = page.Relay(app, relayed);
                AssertChosen(page, stop);
                Assert.Equal(stop, app.Settings.Current.OpenMicSensitivity.StoredName());
            }

            page.Key("End", 0x23);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "high");
            Assert.Equal(Button("high"), page.Evaluate<string>("document.activeElement.id"));

            // Open mic chosen: no longer dimmed, and the keys go on from the saved stop.
            page.ClickId("outgoing-capture-open-mic");
            relayed = page.Relay(app, relayed);
            Assert.Equal(OutgoingCaptureStyle.OpenMic, app.Settings.Current.OutgoingCaptureStyle);
            AssertDimmed(page, dimmed: false);
            page.ClickId(Button("normal"));
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "normal");
            page.Key("ArrowLeft", 0x25);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "low");
            Assert.Equal(Button("low"), page.Evaluate<string>("document.activeElement.id"));
            page.Key("ArrowRight", 0x27);
            page.Key("ArrowRight", 0x27);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "high");
            page.Key("Home", 0x24);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "low");
            Assert.Equal(OpenMicSensitivity.Low, app.Settings.Current.OpenMicSensitivity);
            Assert.Equal(Button("low"), page.Evaluate<string>("document.activeElement.id"));
            AssertFits(page, docked);
            return 0;
        });
    }

    [Fact]
    public void Quick_choices_are_saved_in_the_order_made_and_the_last_one_made_stays()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            page.ClickId(Button("high"));
            page.ClickId(Button("low"));
            page.ClickId(Button("high"));
            // Nothing is marked before the host says it is saved.
            AssertChosen(page, "normal", tabStop: "high");
            Assert.Equal(["high", "low", "high"], page.Intents().Select(intent => JsonDocument.Parse(intent).RootElement.GetProperty("arguments").GetProperty("value").GetString()));

            page.Relay(app, 0);
            AssertChosen(page, "high");
            Assert.Equal(OpenMicSensitivity.High, app.Settings.Current.OpenMicSensitivity);
            return 0;
        });
    }

    [Fact]
    public void A_refused_save_keeps_the_saved_stop_marked_and_the_next_choice_still_saves()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            page.ClickId(Button("low"));
            using (app.DenyCreatingSettingsFiles())
            {
                page.Relay(app, 0);
            }

            AssertChosen(page, "normal");
            Assert.Equal(OpenMicSensitivity.Normal, app.Settings.Current.OpenMicSensitivity);
            Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);

            page.ClickId(Button("low"));
            page.Relay(app, 1);
            AssertChosen(page, "low");
            Assert.Equal(OpenMicSensitivity.Low, app.Settings.Current.OpenMicSensitivity);

            // By keys: after a refused save the arrows go on from the stop focus stands on, not from the saved one.
            page.Key("ArrowRight", 0x27);
            using (app.DenyCreatingSettingsFiles())
            {
                page.Relay(app, 2);
            }

            AssertChosen(page, "low");
            Assert.Equal(Button("normal"), page.Evaluate<string>("document.activeElement.id"));
            page.Key("ArrowRight", 0x27);
            page.Relay(app, 3);
            AssertChosen(page, "high");
            Assert.Equal(OpenMicSensitivity.High, app.Settings.Current.OpenMicSensitivity);
            return 0;
        });
    }

    private static string Button(string stop) => $"open-mic-sensitivity-{stop}";

    private static void AssertChosen(PointerSession page, string chosen, string? tabStop = null)
    {
        foreach (var stop in Stops)
        {
            var id = Button(stop);
            Assert.Equal(stop == chosen ? "true" : "false", page.Evaluate<string>($"document.getElementById('{id}').getAttribute('aria-checked')"));
            Assert.Equal(stop == (tabStop ?? chosen) ? 0 : -1, page.Evaluate<int>($"document.getElementById('{id}').tabIndex"));
            Assert.False(page.Evaluate<bool>($"document.getElementById('{id}').disabled"), $"{id} is disabled.");
        }
    }

    // Dimmed as the rest of Open mic timing is: its label in the dim colour, nothing faded or disabled.
    private static void AssertDimmed(PointerSession page, bool dimmed)
    {
        var problem = page.Evaluate<string>($$"""
            (() => {
              const group = document.getElementById('open-mic-timing');
              const probe = document.createElement('span');
              probe.style.color = 'var(--text-3)';
              group.append(probe);
              const dim = getComputedStyle(probe).color;
              probe.remove();
              const label = document.getElementById('open-mic-sensitivity-label');
              if ((getComputedStyle(label).color === dim) !== {{(dimmed ? "true" : "false")}}) return 'the label is ' + getComputedStyle(label).color;
              for (const node of [label, ...document.querySelectorAll('#open-mic-sensitivity, #open-mic-sensitivity .seg')]) {
                if (getComputedStyle(node).opacity !== '1') return node.id + ' is faded';
              }
              return '';
            })()
            """);
        Assert.Equal("", problem);
    }

    // The group, its hint and each stop lie inside the card, unclipped and at least 44 × 30 CSS pixels, nothing spills
    // sideways, and while translating the transcript is docked beside or below the view.
    private static void AssertFits(PointerSession page, bool docked)
    {
        var problem = page.Evaluate<string>($$"""
            (() => {
              const group = document.getElementById('open-mic-sensitivity');
              const hint = document.getElementById('open-mic-sensitivity-hint');
              hint.scrollIntoView({ block: 'nearest' });
              const card = group.closest('.card').getBoundingClientRect();
              // The view's own page, since the stand-in host's log of posted messages widens the document itself.
              const view = group.closest('.page');
              if (view.scrollWidth > view.clientWidth + 1 || view.getBoundingClientRect().right > innerWidth + 0.5) return 'the view spills sideways';
              const hintBox = hint.getBoundingClientRect();
              if (hintBox.left < card.left - 0.5 || hintBox.right > card.right + 0.5) return 'the hint leaves its card';
              if (hint.scrollWidth > hint.clientWidth + 1) return 'the hint clips its words';
              for (const button of group.querySelectorAll('.seg')) {
                const box = button.getBoundingClientRect();
                if (box.width < 44 || box.height < 30) return button.id + ' is ' + box.width + ' x ' + box.height;
                if (box.left < card.left - 0.5 || box.right > card.right + 0.5) return button.id + ' leaves its card';
                if (box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5 || box.top < 0) return button.id + ' is out of sight';
                if (button.scrollWidth > button.clientWidth + 1) return button.id + ' clips its words';
                const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                if (!button.contains(hit)) return button.id + ' is covered by ' + (hit?.id || hit?.className);
              }
              const dock = document.getElementById('live-transcript-dock');
              const dockShown = !!dock && getComputedStyle(dock).display !== 'none' && dock.getBoundingClientRect().height > 0
                && document.getElementById('session-view').parentElement === dock;
              if ({{(docked ? "true" : "false")}} !== dockShown) return 'docked transcript shown: ' + dockShown;
              return '';
            })()
            """);
        Assert.Equal("", problem);
    }
}

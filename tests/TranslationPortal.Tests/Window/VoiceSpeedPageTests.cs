using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Each direction's voice speed on the page (G7, G13, State: Settings), operated with the browser's own pointer and key
/// input: five stops in one Tab stop on Outgoing's "Your voice while translating" and Incoming's "What you hear", the
/// saved stop the only one marked, quick choices saved in the order made, a refused save leaving the saved stop marked,
/// and both groups whole inside their cards at the usual and smallest windows, at 150 %, docked or not, in both themes.
/// </summary>
public sealed class VoiceSpeedPageTests
{
    private static readonly string[] Stops = ["0.8", "0.9", "1", "1.15", "1.3"];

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
    public void Every_stop_is_chosen_by_pointer_and_by_keys_on_both_views_and_each_group_fits_its_card(int width, int height, bool docked, ThemeChoice theme)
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
            foreach (var (direction, view, read) in new (string, string, Func<VoiceSpeed>)[]
            {
                ("outgoing", "nav-outgoing", () => app.Settings.Current.OutgoingVoiceSpeed),
                ("incoming", "nav-incoming", () => app.Settings.Current.IncomingVoiceSpeed),
            })
            {
                page.ClickId(view);
                Assert.Equal("Voice speed", page.TextOf($"{direction}-voice-speed-label"));
                Assert.Equal("0.8×0.9×1×1.15×1.3×", page.TextOf($"{direction}-voice-speed"));
                AssertChosen(page, direction, "1");
                AssertFits(page, direction, docked);

                // Each stop by pointer, the host's saved value marking it.
                foreach (var stop in Stops.Reverse())
                {
                    page.ClickId(Button(direction, stop));
                    relayed = page.Relay(app, relayed);
                    AssertChosen(page, direction, stop);
                    Assert.Equal(stop, read().StoredName());
                }

                // Then by keys from the saved stop, focus moving with the choice.
                page.Key("ArrowRight", 0x27);
                relayed = page.Relay(app, relayed);
                AssertChosen(page, direction, "0.9");
                Assert.Equal(Button(direction, "0.9"), page.Evaluate<string>("document.activeElement.id"));
                page.Key("End", 0x23);
                relayed = page.Relay(app, relayed);
                AssertChosen(page, direction, "1.3");
                page.Key("ArrowLeft", 0x25);
                relayed = page.Relay(app, relayed);
                AssertChosen(page, direction, "1.15");
                page.Key("Home", 0x24);
                relayed = page.Relay(app, relayed);
                AssertChosen(page, direction, "0.8");
                page.Key("ArrowRight", 0x27);
                page.Key("ArrowRight", 0x27);
                relayed = page.Relay(app, relayed);
                AssertChosen(page, direction, "1");
                Assert.Equal(VoiceSpeed.Normal, read());
                Assert.Equal(Button(direction, "1"), page.Evaluate<string>("document.activeElement.id"));
                AssertFits(page, direction, docked);
            }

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
            page.ClickId("nav-incoming");
            page.ClickId(Button("incoming", "0.8"));
            page.ClickId(Button("incoming", "1.3"));
            page.ClickId(Button("incoming", "0.9"));
            // Nothing is marked before the host says it is saved.
            AssertChosen(page, "incoming", "1", tabStop: "0.9");
            Assert.Equal(["0.8", "1.3", "0.9"], page.Intents().Select(intent => JsonDocument.Parse(intent).RootElement.GetProperty("arguments").GetProperty("value").GetString()));

            page.Relay(app, 0);
            AssertChosen(page, "incoming", "0.9");
            Assert.Equal(VoiceSpeed.Slower, app.Settings.Current.IncomingVoiceSpeed);
            Assert.Equal(VoiceSpeed.Normal, app.Settings.Current.OutgoingVoiceSpeed);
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
            page.ClickId(Button("outgoing", "1.15"));
            using (app.DenyCreatingSettingsFiles())
            {
                page.Relay(app, 0);
            }

            AssertChosen(page, "outgoing", "1");
            Assert.Equal(VoiceSpeed.Normal, app.Settings.Current.OutgoingVoiceSpeed);
            Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);

            page.ClickId(Button("outgoing", "1.15"));
            page.Relay(app, 1);
            AssertChosen(page, "outgoing", "1.15");
            Assert.Equal(VoiceSpeed.Faster, app.Settings.Current.OutgoingVoiceSpeed);

            // By keys: after a refused save the arrows go on from the stop focus stands on, not from the saved one.
            page.Key("ArrowRight", 0x27);
            using (app.DenyCreatingSettingsFiles())
            {
                page.Relay(app, 2);
            }

            AssertChosen(page, "outgoing", "1.15");
            Assert.Equal(Button("outgoing", "1.3"), page.Evaluate<string>("document.activeElement.id"));
            page.Key("ArrowLeft", 0x25);
            Assert.Equal(3, page.Intents().Length);
            Assert.Equal(Button("outgoing", "1.15"), page.Evaluate<string>("document.activeElement.id"));
            page.Key("ArrowLeft", 0x25);
            page.Relay(app, 3);
            AssertChosen(page, "outgoing", "1");
            Assert.Equal(VoiceSpeed.Normal, app.Settings.Current.OutgoingVoiceSpeed);
            return 0;
        });
    }

    private static string Button(string direction, string stop) => $"{direction}-voice-speed-{stop.Replace('.', '-')}";

    private static void AssertChosen(PointerSession page, string direction, string chosen, string? tabStop = null)
    {
        foreach (var stop in Stops)
        {
            var id = Button(direction, stop);
            Assert.Equal(stop == chosen ? "true" : "false", page.Evaluate<string>($"document.getElementById('{id}').getAttribute('aria-checked')"));
            Assert.Equal(stop == (tabStop ?? chosen) ? 0 : -1, page.Evaluate<int>($"document.getElementById('{id}').tabIndex"));
            Assert.False(page.Evaluate<bool>($"document.getElementById('{id}').disabled"), $"{id} is disabled.");
        }
    }

    // The group and each stop lie inside the card, unclipped and at least 44 × 30 CSS pixels, nothing spills sideways, and
    // while translating the transcript is docked beside or below the view.
    private static void AssertFits(PointerSession page, string direction, bool docked)
    {
        var problem = page.Evaluate<string>($$"""
            (() => {
              const group = document.getElementById('{{direction}}-voice-speed');
              group.scrollIntoView({ block: 'nearest' });
              const card = group.closest('.card').getBoundingClientRect();
              // The view's own page, since the stand-in host's log of posted messages widens the document itself.
              const view = group.closest('.page');
              if (view.scrollWidth > view.clientWidth + 1 || view.getBoundingClientRect().right > innerWidth + 0.5) return 'the view spills sideways';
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

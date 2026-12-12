using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's own-voice and monitor sliders preview their fill, readout and accessible value text live while dragged
/// with a real pointer, keep the own-voice sign and amber fill on the host-confirmed value alone (G26, G28), save once
/// on release, revert on pointercancel or blur, ignore host views mid-drag, step in order on arrow keys while saves
/// wait, and hold their rectangles and readable captions at 800 × 580 for fractional percentages saved from Settings.
/// </summary>
public sealed class SessionSliderPreviewPageTests
{
    private sealed record SliderSnapshot(
        double Value,
        string Fill,
        string Readout,
        string Title,
        string AriaValueText,
        bool IsAmber,
        bool IsOwnVoice,
        string OutgoingNow,
        bool OutgoingNowOwnVoice,
        string SpareLine,
        bool SpareLineOwnVoice);

    private static SliderSnapshot ReadSlider(PointerSession page, string id) => page.Evaluate<SliderSnapshot>($$"""
        (() => {
          const slider = document.getElementById({{JsonSerializer.Serialize(id)}});
          const value = document.getElementById({{JsonSerializer.Serialize(id + "-value")}});
          const now = document.getElementById('outgoing-now');
          const spare = document.getElementById('session-outgoing-push-to-talk');
          return {
            value: slider.valueAsNumber,
            fill: slider.style.getPropertyValue('--v').trim(),
            readout: value.textContent,
            title: value.title,
            ariaValueText: slider.getAttribute('aria-valuetext') || '',
            isAmber: slider.classList.contains('is-amber'),
            isOwnVoice: value.classList.contains('is-own-voice'),
            outgoingNow: now.textContent,
            outgoingNowOwnVoice: now.classList.contains('is-own-voice'),
            spareLine: spare.hidden ? '' : spare.textContent,
            spareLineOwnVoice: !spare.hidden && spare.classList.contains('is-own-voice'),
          };
        })()
        """);

    private static double[] Box(PointerSession page, string id) => page.Evaluate<double[]>(
        "(() => { const el = document.getElementById(" + JsonSerializer.Serialize(id) + "); el.scrollIntoView({ block: 'nearest' });"
        + " const r = el.getBoundingClientRect(); return [r.left, r.top, r.width, r.height]; })()");

    private static void DeliverNew(AppRig app, PointerSession page, int fromIndex)
    {
        foreach (var message in app.Sent.Skip(fromIndex))
        {
            page.Deliver(message);
        }
    }

    [Theory]
    [InlineData("session-original-volume", "set-outgoing-original-volume", false, false)]
    [InlineData("session-original-volume", "set-outgoing-original-volume", false, true)]
    [InlineData("session-original-volume", "set-outgoing-original-volume", true, false)]
    [InlineData("session-original-volume", "set-outgoing-original-volume", true, true)]
    [InlineData("session-monitor-volume", "set-monitor-volume", false, false)]
    [InlineData("session-monitor-volume", "set-monitor-volume", false, true)]
    [InlineData("session-monitor-volume", "set-monitor-volume", true, false)]
    [InlineData("session-monitor-volume", "set-monitor-volume", true, true)]
    public void Dragging_and_holding_previews_live_keeps_amber_on_confirmed_value_ignores_mid_drag_views_and_saves_once(
        string sliderId, string intentName, bool translating, bool startHalf)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        var startVolume = startHalf ? 0.5 : 0.0;
        Assert.True(app.Settings.SetOutgoingOriginalVolume(sliderId == "session-original-volume" ? startVolume : 0.0).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(sliderId == "session-monitor-volume" ? startVolume : 0.0).IsSaved);
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);
        }

        var isOwnVoice = sliderId == "session-original-volume";
        var initialSteps = app.Sent.Select(Deliver).ToList();
        if (translating)
        {
            // An outgoing entry puts the own-voice disclosure on the status box's spare line when active (G26).
            initialSteps.Add(Deliver(WindowMessages.Entry(new(
                1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
                TimeSpan.FromMilliseconds(500), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English))));
        }

        OperateAtCssViewport(1280, 800, [.. initialSteps], "", page =>
        {
            var before = ReadSlider(page, sliderId);
            Assert.Equal(startHalf ? 50 : 0, before.Value);
            Assert.Equal(startHalf ? "50%" : "Off", before.Readout);
            Assert.Equal(isOwnVoice && startHalf, before.IsAmber);
            Assert.Equal(isOwnVoice && startHalf, before.IsOwnVoice);

            var rect = Box(page, sliderId);
            var y = rect[1] + rect[3] / 2;
            var startX = rect[0] + (startHalf ? rect[2] * 0.5 : 4);
            var targetX = rect[0] + (startHalf ? 4 : rect[2] * 0.6);

            page.Move(startX, y);
            page.Press(startX, y);
            page.DragTo(targetX, y);

            // Held mid-drag: readout, fill and aria-valuetext follow the thumb; no save sent; amber and own-voice sign stay confirmed.
            var mid = ReadSlider(page, sliderId);
            var expectedPercent = (int)Math.Round(mid.Value);
            if (startHalf)
            {
                Assert.True(expectedPercent <= 10, $"Expected drag toward silent, saw {expectedPercent}%");
            }
            else
            {
                Assert.True(expectedPercent >= 40, $"Expected drag toward half, saw {expectedPercent}%");
            }

            var expectedWords = expectedPercent == 0 ? "Off" : expectedPercent + "%";
            Assert.Equal(expectedPercent + "%", mid.Fill);
            Assert.Equal(expectedWords, mid.Readout);
            Assert.Equal(expectedWords, mid.AriaValueText);
            Assert.Empty(page.Intents());
            Assert.Equal(before.IsAmber, mid.IsAmber);
            Assert.Equal(before.IsOwnVoice, mid.IsOwnVoice);
            Assert.Equal(before.OutgoingNowOwnVoice, mid.OutgoingNowOwnVoice);
            Assert.Equal(before.SpareLineOwnVoice, mid.SpareLineOwnVoice);

            // A host view arriving mid-drag must not yank the thumb away from the pointer.
            page.Deliver(app.View.ToJsonString());
            var afterMidView = ReadSlider(page, sliderId);
            Assert.Equal(mid.Value, afterMidView.Value);
            Assert.Equal(mid.Fill, afterMidView.Fill);
            Assert.Equal(mid.Readout, afterMidView.Readout);

            // Release saves once; own-voice sign and amber still wait until the host confirms.
            page.Release(targetX, y);
            var posted = page.Intents();
            var request = Assert.Single(posted);
            var parsed = JsonNode.Parse(request)!;
            Assert.Equal(intentName, (string?)parsed["name"]);
            var waiting = ReadSlider(page, sliderId);
            Assert.Equal(before.IsAmber, waiting.IsAmber);
            Assert.Equal(before.IsOwnVoice, waiting.IsOwnVoice);
            Assert.Equal(before.OutgoingNowOwnVoice, waiting.OutgoingNowOwnVoice);

            // Host confirms: now readout, fill, aria-valuetext, amber and own-voice sign reflect the saved value.
            var sentBefore = app.Sent.Count;
            app.PageSays(request);
            app.Settle();
            DeliverNew(app, page, sentBefore);

            var settled = ReadSlider(page, sliderId);
            Assert.Equal(expectedPercent, Math.Round(settled.Value));
            Assert.Equal(expectedPercent + "%", settled.Fill);
            Assert.Equal(expectedWords, settled.Readout);
            Assert.Equal(expectedWords, settled.AriaValueText);
            Assert.Equal(isOwnVoice && expectedPercent > 0, settled.IsAmber);
            Assert.Equal(isOwnVoice && expectedPercent > 0, settled.IsOwnVoice);
            if (isOwnVoice && translating)
            {
                Assert.Equal(expectedPercent > 0, settled.OutgoingNowOwnVoice);
                Assert.Equal(expectedPercent > 0, settled.SpareLineOwnVoice);
            }

            return true;
        });
    }

    [Theory]
    [InlineData("session-original-volume", true)]
    [InlineData("session-original-volume", false)]
    [InlineData("session-monitor-volume", true)]
    [InlineData("session-monitor-volume", false)]
    public void Leaving_a_drag_by_pointercancel_or_blur_restores_the_saved_value_without_saving(string sliderId, bool byPointerCancel)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.25).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.25).IsSaved);
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var rect = Box(page, sliderId);
            var y = rect[1] + rect[3] / 2;
            var startX = rect[0] + rect[2] * 0.25;
            var targetX = rect[0] + rect[2] * 0.8;

            page.Move(startX, y);
            page.Press(startX, y);
            page.DragTo(targetX, y);
            var mid = ReadSlider(page, sliderId);
            Assert.True(mid.Value >= 60, $"Expected preview near 80%, saw {mid.Value}");

            if (byPointerCancel)
            {
                page.Evaluate<bool>($"(document.getElementById('{sliderId}').dispatchEvent(new PointerEvent('pointercancel', {{ bubbles: true }})), true)");
            }
            else
            {
                page.Evaluate<bool>($"(document.getElementById('{sliderId}').blur(), true)");
            }

            var restored = ReadSlider(page, sliderId);
            Assert.Equal(25, restored.Value);
            Assert.Equal("25%", restored.Fill);
            Assert.Equal("25%", restored.Readout);
            Assert.Equal("25%", restored.AriaValueText);
            Assert.Empty(page.Intents());

            // A later physical mouse release after cancellation or focus loss still saves nothing.
            page.Release(targetX, y);
            Assert.Empty(page.Intents());
            return true;
        });
    }

    [Theory]
    [InlineData("session-original-volume", "set-outgoing-original-volume")]
    [InlineData("session-monitor-volume", "set-monitor-volume")]
    public void Arrow_keys_step_and_save_in_order_while_a_save_waits(string sliderId, string intentName)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.5).IsSaved);
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.Evaluate<bool>($"(document.getElementById('{sliderId}').focus(), true)");
            page.Key("ArrowRight", 39);
            page.Key("ArrowRight", 39);
            page.Key("ArrowRight", 39);

            var intents = page.Intents();
            Assert.Equal(3, intents.Length);
            var values = intents.Select(text =>
            {
                var node = JsonNode.Parse(text)!;
                Assert.Equal(intentName, (string?)node["name"]);
                return (string)node["arguments"]!["value"]!;
            }).ToArray();
            Assert.Equal(["0.51", "0.52", "0.53"], values);

            foreach (var intent in intents)
            {
                app.PageSays(intent);
            }

            var expected = sliderId == "session-original-volume"
                ? app.Settings.Current.OutgoingOriginalVolume
                : app.Settings.Current.MonitorVolume;
            Assert.Equal(0.53, expected, precision: 6);
            return true;
        });
    }

    [Fact]
    public void Fractional_edits_in_Settings_preserve_Session_slider_rectangles_and_captions_at_800_by_580()
    {
        using var app = new AppRig();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.12).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.22).IsSaved);
        app.PageLoaded();

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            string MeasureRects() => page.Evaluate<string>("""
                JSON.stringify(['session-original-volume', 'session-monitor-volume'].flatMap(id => [id, id + '-value'].map(part => {
                  const r = document.getElementById(part).getBoundingClientRect();
                  return [r.x, r.y, r.width, r.height];
                })))
                """);

            var beforeRects = MeasureRects();

            // Edit both volumes in Settings → Outgoing with real keys to fractional percentages.
            page.ClickId("nav-outgoing");
            foreach (var (fieldId, typed) in new[] { ("outgoing-original-volume", "12.3456"), ("monitor-volume", "22.3456") })
            {
                page.ClickId(fieldId);
                page.Key("a", 65, control: true);
                page.TypeText(typed);
                page.KeyWithText("Enter", 13, "\r");
            }

            var intents = page.Intents();
            Assert.Equal(2, intents.Length);
            var sentBefore = app.Sent.Count;
            foreach (var intent in intents)
            {
                app.PageSays(intent);
            }

            app.Settle();
            DeliverNew(app, page, sentBefore);
            page.ClickId("nav-session");

            Assert.Equal(beforeRects, MeasureRects());
            var own = ReadSlider(page, "session-original-volume");
            var mon = ReadSlider(page, "session-monitor-volume");
            Assert.Equal("12.3%", own.Readout);
            Assert.Equal("12.3456%", own.Title);
            Assert.Equal("12.3456%", own.AriaValueText);
            Assert.Equal("22.3%", mon.Readout);
            Assert.Equal("22.3456%", mon.Title);
            Assert.Equal("22.3456%", mon.AriaValueText);
            Assert.True(page.Evaluate<bool>("""
                ['session-original-volume', 'session-monitor-volume'].every(id => {
                  const slider = document.getElementById(id);
                  const caption = slider.closest('.ctl').querySelector('.name');
                  const value = document.getElementById(id + '-value');
                  return window.standInTextVisible(caption) && window.standInTextVisible(value) && value.scrollWidth <= value.clientWidth;
                })
                """));
            return true;
        });
    }
}

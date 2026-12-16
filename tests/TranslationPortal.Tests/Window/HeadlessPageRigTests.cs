using System.Globalization;
using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Headless Edge page-rig geometry across consecutive windows of each shared browser process: exact CSS viewports
/// for <see cref="RunAtCssViewport(int, int, PageStep[])"/> and <see cref="OperateAtCssViewport{T}"/> (with real
/// browser-dispatched pointer and key input), and consistent outer-chrome-reduced viewports for
/// <see cref="RunAtSize"/> across window 1 and later windows (R8).
/// </summary>
public sealed class HeadlessPageRigTests
{
    [Fact]
    public void Consecutive_css_viewport_windows_on_the_shared_scale_one_browser_observe_exact_dimensions()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();
        PageStep[] show = [.. rig.Sent.Select(Deliver)];

        foreach (var (width, height) in new[] { (800, 580), (1280, 800), (853, 533), (800, 580) })
        {
            var run = RunAtCssViewport(
                width,
                height,
                [
                    .. show,
                    Inspect(new { width, height }),
                    NoHorizontalOverflow(),
                    ControlsFit(".status", ".seg, .chip"),
                ],
                """
                function inspectPage(expected) {
                  if (innerWidth !== expected.width || innerHeight !== expected.height)
                    throw Error('Expected ' + expected.width + 'x' + expected.height + ', saw ' + innerWidth + 'x' + innerHeight);
                  if (devicePixelRatio !== 1)
                    throw Error('Expected devicePixelRatio 1, saw ' + devicePixelRatio);
                }
                """);

            Assert.Equal(width, run.ViewportWidth);
            Assert.Equal(height, run.ViewportHeight);
        }

        // Below Edge's minimum native outer window width, viewport pinning still delivers the exact CSS width.
        var narrow = RunAtCssViewport(360, 580, show);
        Assert.Equal(360, narrow.ViewportWidth);
        Assert.Equal(580, narrow.ViewportHeight);
    }

    [Fact]
    public void Consecutive_operated_css_viewport_windows_keep_exact_dimensions_and_accurate_pointer_and_key_input()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();
        PageStep[] show = [.. rig.Sent.Select(Deliver)];

        foreach (var (width, height) in new[] { (800, 580), (1280, 800), (853, 533) })
        {
            OperateAtCssViewport(width, height, show, "", page =>
            {
                Assert.Equal(width, page.Evaluate<int>("window.innerWidth"));
                Assert.Equal(height, page.Evaluate<int>("window.innerHeight"));
                Assert.Equal(1, page.Evaluate<double>("window.devicePixelRatio"));

                // Real pointer click on a lower rail control switches the visible view.
                page.ClickId("nav-general");
                Assert.Equal("page", page.Evaluate<string>("document.getElementById('nav-general').getAttribute('aria-current')"));
                Assert.False(page.Evaluate<bool>("document.getElementById('general-view').hidden"));

                // Real keyboard activation on a focused rail button returns to Session.
                page.Evaluate<bool>("(document.getElementById('nav-session').focus(), true)");
                page.KeyWithText("Enter", 13, "\r");
                Assert.Equal("page", page.Evaluate<string>("document.getElementById('nav-session').getAttribute('aria-current')"));
                Assert.False(page.Evaluate<bool>("document.getElementById('session-view').hidden"));

                // Real pointer click on a header mode button posts its switch intent.
                page.ClickId("outgoing-pass-through");
                var intents = page.Intents();
                var posted = Assert.Single(intents);
                var message = JsonNode.Parse(posted)!;
                Assert.Equal("outgoing-mode", (string?)message["name"]);
                Assert.Equal("pass-through", (string?)message["arguments"]!["mode"]);

                // Resizing an already-emulated operated viewport keeps pointer hit-testing accurate.
                page.ResizeViewport(960, 620);
                Assert.Equal(960, page.Evaluate<int>("window.innerWidth"));
                Assert.Equal(620, page.Evaluate<int>("window.innerHeight"));
                page.ClickId("nav-outgoing");
                Assert.Equal("page", page.Evaluate<string>("document.getElementById('nav-outgoing').getAttribute('aria-current')"));
                Assert.False(page.Evaluate<bool>("document.getElementById('outgoing-view').hidden"));
                return true;
            });
        }
    }

    [Fact]
    public void Consecutive_outer_sized_windows_on_the_shared_default_browser_keep_consistent_chrome_reduced_viewports()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();
        PageStep[] show = [.. rig.Sent.Select(Deliver)];

        PageRun Open(int width, int height) => RunAtSize(
            width,
            height,
            [
                .. show,
                NoHorizontalOverflow(),
                ControlsFit(".rail", ".nav-item"),
                ControlsFit(".status", ".seg, .chip"),
                ReadStyle("#engine-chip", "height"),
            ]);

        var first = Open(800, 560);
        var large = Open(1280, 800);
        var second = Open(800, 560);

        // Outer-sized runs must be reduced by outer window chrome, never pinned to the full 800x560 outer bounds.
        Assert.InRange(first.ViewportWidth, 1, 799);
        Assert.InRange(first.ViewportHeight, 1, 559);
        Assert.Equal(first.ViewportWidth, second.ViewportWidth);
        Assert.Equal(first.ViewportHeight, second.ViewportHeight);

        var deltaWidth = 800 - first.ViewportWidth;
        var deltaHeight = 560 - first.ViewportHeight;
        Assert.Equal(1280 - deltaWidth, large.ViewportWidth);
        Assert.Equal(800 - deltaHeight, large.ViewportHeight);

        // Even below Edge's minimum native outer width, outer-sized viewport pinning keeps the same chrome delta.
        var narrowOuter = RunAtSize(400, 560, show);
        Assert.Equal(400 - deltaWidth, narrowOuter.ViewportWidth);
        Assert.Equal(560 - deltaHeight, narrowOuter.ViewportHeight);

        Assert.Equal(30, ParsePixels(first.Styles["#engine-chip height"]), precision: 1);
        Assert.Equal(30, ParsePixels(second.Styles["#engine-chip height"]), precision: 1);
        Assert.Equal(36, ParsePixels(large.Styles["#engine-chip height"]), precision: 1);
    }

    [Theory]
    [InlineData(0, 580)]
    [InlineData(800, 0)]
    [InlineData(-1, 580)]
    public void Non_positive_dimensions_are_rejected_before_opening_a_window(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HeadlessEdge.DumpDomAtCssViewport("about:blank", ["--force-device-scale-factor=1"], (width, height), "timeout"));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeadlessEdge.DumpDom("about:blank", [], (width, height), "timeout"));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeadlessEdge.Screenshot("about:blank", ["--force-device-scale-factor=1"], (width, height), "timeout"));
        Assert.Throws<ArgumentOutOfRangeException>(() => HeadlessEdge.OperateAtCssViewport("about:blank", ["--force-device-scale-factor=1"], (width, height), "timeout", _ => true));
    }

    private static double ParsePixels(string cssValue)
    {
        Assert.EndsWith("px", cssValue, StringComparison.Ordinal);
        return double.Parse(cssValue[..^2], CultureInfo.InvariantCulture);
    }
}

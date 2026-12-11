using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Every control can be hit: on every view of the live and first-run setups, at the largest and the smallest window,
/// each visible control is at least 24 px each way to the pointer, a hit test at its centre returns it, and no two
/// controls' pointer boxes overlap, so a click meant for one never lands on its neighbour. A slider takes the pointer
/// across 24 px and still draws its 4 px track. Through the page's files in headless Edge, the composed app supplying
/// the view.
/// </summary>
public sealed class ControlTargetsPageTests
{
    public static TheoryData<string, int, int> Windows() => new()
    {
        { "live", 1280, 800 }, { "live", 800, 580 }, { "first-run", 1280, 800 }, { "first-run", 800, 580 },
    };

    [Theory]
    [MemberData(nameof(Windows))]
    public void Every_visible_control_is_24_px_each_way_hits_itself_and_overlaps_no_other(string setup, int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, ControlCensus.Setup(setup, "dark"), ControlCensus.Inspection, page =>
        {
            var found = new List<string>();
            foreach (var view in ControlCensus.Views)
            {
                page.Evaluate<bool>(ControlCensus.Open(view));
                var controls = page.Evaluate<List<Control>>("tpCensus.controls()");
                Assert.NotEmpty(controls);
                var where = $"{setup} {width}x{height} {view[^1]}";
                foreach (var control in controls)
                {
                    if (control.Width < 23.5 || control.Height < 23.5)
                    {
                        found.Add($"{where}: {control.Key} is {control.Width:0.#} x {control.Height:0.#}");
                    }

                    if (control.Hit != control.Key)
                    {
                        found.Add($"{where}: a hit at {control.Key}'s centre returns {control.Hit}");
                    }
                }

                for (var i = 0; i < controls.Count; i++)
                {
                    for (var j = i + 1; j < controls.Count; j++)
                    {
                        var (a, b) = (controls[i], controls[j]);
                        var across = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
                        var down = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                        if (across > 0.5 && down > 0.5)
                        {
                            found.Add($"{where}: {a.Key} and {b.Key} overlap by {across:0.#} x {down:0.#}");
                        }
                    }
                }
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void A_slider_takes_the_pointer_across_24_px_and_draws_a_4_px_track_where_it_stood(int width, int height)
    {
        var sliders = OperateAtCssViewport(width, height, ControlCensus.Setup("live", "dark"), ControlCensus.Inspection, page => page.Evaluate<List<Slider>>("""
            [...document.querySelectorAll('input[type="range"]')].filter(slider => slider.getClientRects().length > 0).map(slider => {
              const box = slider.getBoundingClientRect();
              const style = getComputedStyle(slider);
              const row = slider.parentElement.getBoundingClientRect();
              // The track is drawn as the slider's background: full width, 4 px tall, centred in its box.
              return { id: slider.id, height: box.height, offset: box.top + box.height / 2 - (row.top + row.height / 2),
                track: style.backgroundSize.split(', ')[0], place: style.backgroundPositionY.split(', ')[0] };
            })
            """));

        Assert.Equal(4, sliders.Count);
        Assert.All(sliders, slider =>
        {
            Assert.True(slider.Height >= 23.5, $"{slider.Id} is {slider.Height} px tall");
            Assert.Equal("100% 4px", slider.Track);
            Assert.Equal("50%", slider.Place);
            Assert.True(Math.Abs(slider.Offset) < 1, $"{slider.Id} stands {slider.Offset} px off its row's centre");
        });
    }

    private sealed record Control(string Key, string Family, double Width, double Height, double Left, double Top, double Right, double Bottom, string Hit);

    private sealed record Slider(string Id, double Height, double Offset, string Track, string Place);
}

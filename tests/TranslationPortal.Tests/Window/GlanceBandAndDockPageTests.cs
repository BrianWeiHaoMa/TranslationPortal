using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Mid-call glanceability: a band in the outgoing mode's colour along the window's top edge, thicker while speech is
/// captured for translating, absent in off, dashed during a headphone test, moving nothing and taking no click (G6, G29,
/// G33); and the docked transcript's voiced line leading its recognized text (G18).
/// </summary>
public sealed class GlanceBandAndDockPageTests
{
    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void The_top_band_follows_the_outgoing_mode_and_moves_nothing(int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        List<PageStep> steps = [.. rig.Sent.Select(Deliver)];
        void Observe(string? colour, int thickness = 5, bool dashed = false)
        {
            rig.Settle();
            steps.Add(Deliver(rig.View.ToJsonString()));
            steps.Add(Inspect(new { colour, thickness, dashed }));
        }

        Observe(null);
        rig.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test","arguments":{}}""");
        rig.WaitForView(view => (bool)view["headphoneTest"]!["active"]!);
        // "the band shows, in a look unlike off, pass-through and translating": a test's band is dashed.
        Observe("--teal-fill", dashed: true);
        Assert.True((bool)rig.PageAsks("pass-through", 1)["accepted"]!);
        Observe("--amber-fill");
        Assert.True((bool)rig.PageAsks("translating", 2)["accepted"]!);
        Observe("--teal-fill");
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True((bool)rig.View["microphoneMeter"]!["capturing"]!);
        Observe("--teal-fill", 9);
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False((bool)rig.View["microphoneMeter"]!["capturing"]!);
        Observe("--teal-fill");
        Assert.True((bool)rig.PageAsks("off", 3)["accepted"]!);
        Observe(null);

        RunAtCssViewport(width, height, [.. steps], """
            let geometry;
            function inspectPage({ colour, thickness, dashed }) {
              const fail = (message) => { throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight); };
              const band = document.getElementById('mode-band');
              const placed = [document.querySelector('header.status'), ...document.querySelectorAll('.status .seg, .status .chip, .view')]
                .map((element) => { const r = element.getBoundingClientRect(); return [r.x, r.y, r.width, r.height].join(','); }).join(';');
              if (geometry && geometry !== placed) fail('The shell moved');
              geometry = placed;
              const style = getComputedStyle(band);
              if (style.position !== 'fixed' || style.pointerEvents !== 'none') fail('The band takes space or clicks');
              if (colour === null) {
                if (band.getClientRects().length) fail('The band shows in off');
                return;
              }
              const rect = band.getBoundingClientRect();
              if (rect.top !== 0 || rect.left !== 0 || Math.abs(rect.width - innerWidth) > 0.5 || rect.height !== thickness) {
                fail('The band is ' + JSON.stringify(rect));
              }
              const probe = document.createElement('div');
              probe.style.backgroundColor = 'var(' + colour + ')';
              document.body.append(probe);
              const expected = getComputedStyle(probe).backgroundColor;
              probe.remove();
              if (dashed) {
                if (!style.backgroundImage.startsWith('repeating-linear-gradient(90deg, ' + expected) || !style.backgroundImage.includes('rgba(0, 0, 0, 0)')) {
                  fail('The band is not dashed in ' + colour + ': ' + style.backgroundImage);
                }
              } else if (style.backgroundColor !== expected || style.backgroundImage !== 'none') {
                fail('The band is ' + style.backgroundColor + ' ' + style.backgroundImage + ', not ' + colour);
              }
              const segment = document.getElementById('outgoing-off');
              if (document.elementFromPoint(innerWidth / 2, 2) === band) fail('The band takes clicks');
              if (!segment.contains(document.elementFromPoint(segment.getBoundingClientRect().left + 4, segment.getBoundingClientRect().top + 4))) {
                fail('The band covers the Off segment');
              }
            }
            """);
    }

    private static string Voiced(int number, Direction direction, string recognized, string translated) =>
        WindowMessages.Entry(new(number, 2, direction, recognized, translated, UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
            RecognizedLanguage: direction == Direction.Outgoing ? Language.Japanese : Language.English,
            TranslatedLanguage: direction == Direction.Outgoing ? Language.English : Language.Japanese));

    // From 1100 px a profile dialog leaves the dock its full column, so the voiced line keeps leading there too.
    [Theory]
    [InlineData(800, 580, ThemeChoice.Light, false)]
    [InlineData(800, 580, ThemeChoice.Dark, false)]
    [InlineData(1280, 800, ThemeChoice.Light, false)]
    [InlineData(1280, 800, ThemeChoice.Dark, true)]
    public void The_docked_voiced_line_leads_and_two_entries_fit(int width, int height, ThemeChoice theme, bool dialog)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 1)["accepted"]!);
        rig.Settle();
        RunAtCssViewport(width, height,
            [
                .. rig.Sent.Select(Deliver),
                Deliver(Voiced(1, Direction.Incoming, "Nice, let's push now", "いいね、今行こう")),
                Deliver(Voiced(2, Direction.Outgoing, "左の建物に入った", "She went into the building on the left")),
                Click("nav-profiles"),
                .. dialog ? [Click("new-profile")] : Array.Empty<PageStep>(),
                NoHorizontalOverflow(),
                Inspect(new { }),
            ], """
            function inspectPage() {
              const fail = (message) => { throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight); };
              const dock = document.getElementById('live-transcript-dock');
              if (!dock.getClientRects().length) fail('The dock is not shown');
              const probe = document.createElement('div');
              probe.style.color = 'var(--text-3)';
              dock.append(probe);
              const third = getComputedStyle(probe).color;
              probe.remove();
              for (const number of [1, 2]) {
                const voiced = getComputedStyle(dock.querySelector('#entry-' + number + '-translated'));
                const recognized = getComputedStyle(dock.querySelector('#entry-' + number + '-recognized'));
                if (voiced.fontSize !== '14px' || voiced.fontWeight !== '600') fail('The voiced line is ' + voiced.fontSize + ' ' + voiced.fontWeight);
                if (recognized.fontSize !== '13px' || recognized.color !== third) fail('The recognized line is ' + recognized.fontSize + ' ' + recognized.color);
              }
              const list = dock.querySelector('#transcript');
              const rows = [...list.children].map((row) => row.getBoundingClientRect().height);
              if (rows.length !== 2 || rows[0] + rows[1] > list.clientHeight + 0.5) fail('Two entries take ' + rows + ' of ' + list.clientHeight + 'px');
              for (const line of dock.querySelectorAll('.line')) {
                if (line.scrollWidth > line.clientWidth + 0.5) fail('#' + line.id + ' overflows');
              }
            }
            """);
    }
}

using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// "The chip sizes to its name, 208 to 400 px; below 1080 px the chips drop their caption lines and join the switches
/// on one row", and "one left edge for every view when the window is wide": through the composed app and the shipped
/// page, with Listening and Listening paused shown beside one and two profiles.
/// </summary>
public sealed class HeaderRowAndLeftEdgePageTests
{
    private const string Separate = "Work calls – Mandarin";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    [Theory]
    [InlineData(800, 580, false, false)]
    [InlineData(800, 580, false, true)]
    [InlineData(800, 580, true, false)]
    [InlineData(800, 580, true, true)]
    [InlineData(1080, 580, false, true)]
    [InlineData(1080, 580, true, false)]
    [InlineData(1080, 580, true, true)]
    public void Below_and_at_1080_the_header_is_one_row_of_separate_targets_inside_the_window(int width, int height, bool separate, bool paused)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        if (separate)
        {
            var other = app.Settings.CreateProfile(Separate, Language.MandarinChinese, Language.English, "").ProfileId!;
            Assert.True(app.Settings.SelectIncomingProfile(other).IsSaved);
        }

        Assert.True(app.Settings.SetListening(true).IsSaved);
        if (!paused)
        {
            Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
            app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        }

        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 1)["accepted"]!);
        app.Settle();
        Assert.Equal(!paused, (bool)app.View["incoming"]!["listeningActive"]!);

        // Listening paused shows once the listening warning is dismissed.
        PageStep[] dismiss = paused ? [Inspect(new { dismiss = "listening-missing" })] : [];
        RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver), .. dismiss, Inspect(new { row = true, listening = paused ? "listening-blocked-summary" : "listening-indicator", separate })], Inspection);
    }

    [Theory]
    [InlineData(1100, 720, false)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(1920, 1009, false)]
    [InlineData(1920, 1009, true)]
    public void From_1100_the_Profile_chip_grows_to_show_its_names_whole_up_to_400(int width, int height, bool separate)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        if (separate)
        {
            var other = app.Settings.CreateProfile(Separate, Language.MandarinChinese, Language.English, "").ProfileId!;
            Assert.True(app.Settings.SelectIncomingProfile(other).IsSaved);
        }

        app.PageLoaded();
        var longName = app.Settings.CreateProfile("International customer support with simultaneous interpretation in Mandarin", Language.Japanese, Language.English, "").ProfileId!;
        app.Settle();
        var named = app.Sent.Count;
        Assert.True(app.Settings.SelectProfile(longName).IsSaved);
        app.Settle();

        RunAtCssViewport(width, height,
            [
                .. app.Sent.Take(named).Select(Deliver),
                Inspect(new { whole = true, separate }),
                .. app.Sent.Skip(named).Select(Deliver),
                Inspect(new { capped = true }),
            ], Inspection);
    }

    [Fact]
    public void A_wide_window_gives_headings_tabs_and_cards_one_left_edge()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        RunAtCssViewport(1920, 1009, [.. app.Sent.Select(Deliver), Inspect(new { edges = true })], Inspection);
    }

    private const string Inspection = """
        function inspectPage({ dismiss, row, listening, separate, whole, capped, edges }) {
          const fail = (message) => { throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight); };
          const box = (element) => element.getBoundingClientRect();
          const shown = (element) => Boolean(element && element.getClientRects().length && !element.closest('[hidden]'));
          if (dismiss) {
            document.querySelector('#' + dismiss + ' .message-close').click();
            return;
          }
          const header = document.querySelector('header.status');
          if (row) {
            const indicator = document.getElementById(listening);
            if (!shown(indicator) || !window.standInTextVisible(indicator)) fail('#' + listening + ' is not shown whole');
            const main = ['.mode', '.incoming-mode', '#engine-chip', '#profile-chip'].map((selector) => box(header.querySelector(selector)));
            for (let i = 1; i < main.length; i++) {
              if (Math.min(main[i - 1].bottom, main[i].bottom) <= Math.max(main[i - 1].top, main[i].top) || main[i - 1].right > main[i].left) {
                fail('The switches and chips are not one row in order: ' + JSON.stringify(main.map((each) => [each.left, each.top, each.width])));
              }
            }
            if (innerWidth < 1080 && box(header).height > 72) fail('The header is ' + box(header).height + 'px tall');
            const targets = [...header.querySelectorAll('button')].filter(shown);
            for (const target of targets) {
              const rect = box(target);
              if (rect.left < 0 || rect.right > innerWidth || rect.top < 0) fail((target.id || target.textContent) + ' is outside the window');
              const hit = document.elementFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2);
              if (!target.contains(hit)) fail((target.id || target.textContent) + ' is covered by ' + (hit?.id || hit?.className));
              for (const other of targets) {
                if (other === target) continue;
                const second = box(other);
                if (Math.min(rect.right, second.right) > Math.max(rect.left, second.left) && Math.min(rect.bottom, second.bottom) > Math.max(rect.top, second.top)) {
                  fail((target.id || target.textContent) + ' overlaps ' + (other.id || other.textContent));
                }
              }
            }
            if (separate && document.querySelectorAll('#active-profile .profile-direction').length !== 2) fail('The chip does not show both profiles');
          }
          const chip = document.getElementById('profile-chip');
          if (whole) {
            const width = box(chip).width;
            if (width < 208 || width > 400) fail('The Profile chip is ' + width + 'px wide');
            const names = separate ? [...chip.querySelectorAll('.direction-name')] : [document.getElementById('active-profile')];
            if (names.length !== (separate ? 2 : 1)) fail('Expected ' + (separate ? 2 : 1) + ' names');
            for (const name of names) {
              if (name.scrollWidth > name.clientWidth || !window.standInTextVisible(name)) fail('"' + name.textContent + '" is clipped');
            }
          }
          if (capped) {
            const width = box(chip).width;
            if (Math.abs(width - Math.min(400, box(chip.parentElement).width)) > 0.5) fail('A long name leaves the chip ' + width + 'px wide');
            if (box(chip).right > box(header).right) fail('The Profile chip leaves the header');
          }
          if (edges) {
            const lefts = {};
            for (const nav of ['nav-profiles', 'nav-engines', 'nav-audio-devices', 'nav-settings']) {
              document.getElementById(nav).click();
              const panel = [...document.querySelectorAll('[data-panel]')].find(shown);
              const page = panel.matches('.page') ? panel : panel.querySelector('.page');
              const parts = nav === 'nav-settings'
                ? [document.querySelector('#settings-tabs .tab'), ...[...page.children].filter(shown).slice(0, 2)]
                : [...page.children].filter(shown).slice(0, 3);
              lefts[nav] = parts.map((part) => Math.round(box(part).left * 10) / 10);
              if (parts.some((part) => box(part).width > 1120.5)) fail(nav + ' content is wider than 1120px');
            }
            const all = Object.values(lefts).flat();
            if (all.some((left) => left !== all[0])) fail('The views do not share one left edge: ' + JSON.stringify(lefts));
          }
        }
        """;
}

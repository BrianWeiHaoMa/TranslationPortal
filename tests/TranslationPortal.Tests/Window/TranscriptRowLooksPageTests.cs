using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A transcript row shows at a glance whether the call heard it (G18): the text of a failed or not voiced row is drawn
/// apart from a voiced row's, readable, in the list, the dock and the pinned strip, while a row still waiting and a cut
/// short one keep the voiced look; the test mark, Not voiced and Cut short are three looks, not one (G32); a failed row
/// carries one alert; the delay is seen to be a control at rest, takes the pointer across 24 px and opens its steps;
/// and no row's end overflows at the smallest sizes. Through the composed app's view and the page's files in headless
/// Edge, in both themes.
/// </summary>
public sealed class TranscriptRowLooksPageTests
{
    private const string Inspection = """
        function inspectPage({ place, scrollUp }) {
          const list = document.getElementById('transcript');
          if (scrollUp) {
            list.scrollTop = 0;
            list.dispatchEvent(new Event('scroll'));
            return;
          }
          const prefix = place === 'pinned' ? 'pinned-' : '';
          const docked = Boolean(list.closest('.live-transcript-dock'));
          if (docked !== (place === 'dock')) throw new Error('The transcript is ' + (docked ? '' : 'not ') + 'docked');
          function rgba(text) { const v = text.match(/[\d.]+/g).map(Number); return [v[0], v[1], v[2], v.length > 3 ? v[3] : 1]; }
          function over(top, under) { const a = top[3]; return [0, 1, 2].map((i) => top[i] * a + under[i] * (1 - a)).concat(1); }
          function background(element) {
            const chain = [];
            for (let at = element; at; at = at.parentElement) chain.unshift(at);
            let colour = [255, 255, 255, 1];
            for (const at of chain) colour = over(rgba(getComputedStyle(at).backgroundColor), colour);
            return colour;
          }
          function channel(v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }
          function luminance(c) { return 0.2126 * channel(c[0]) + 0.7152 * channel(c[1]) + 0.0722 * channel(c[2]); }
          function contrast(element) {
            const back = background(element);
            const fore = over(rgba(getComputedStyle(element).color), back);
            const [high, low] = [luminance(fore), luminance(back)].sort((a, b) => b - a);
            return (high + 0.05) / (low + 0.05);
          }
          function line(number) {
            const element = document.getElementById(prefix + 'entry-' + number + '-translated');
            if (!element) return null;
            const style = getComputedStyle(element);
            return { element, look: [style.fontWeight, style.color, style.fontSize].join(' ') };
          }
          const voiced = line(21);
          if (place === 'pinned') {
            // The strip holds the latest row: the not voiced one.
            const pinned = line(27);
            if (!pinned) throw new Error('The pinned strip does not hold the latest row');
            const listed = document.getElementById('entry-27-translated');
            if (getComputedStyle(pinned.element).color !== getComputedStyle(listed).color || getComputedStyle(pinned.element).fontWeight !== getComputedStyle(listed).fontWeight) {
              throw new Error('The pinned strip draws the unvoiced line unlike the list');
            }
            if (contrast(pinned.element) < 4.5) throw new Error('The pinned unvoiced line is below 4.5:1');
            return;
          }
          for (const number of [22, 27]) {
            const unvoiced = line(number);
            const [weight, colour] = [getComputedStyle(unvoiced.element).fontWeight, getComputedStyle(unvoiced.element).color];
            const [voicedWeight, voicedColour] = [getComputedStyle(voiced.element).fontWeight, getComputedStyle(voiced.element).color];
            if (weight === voicedWeight && colour === voicedColour) throw new Error('Entry ' + number + "'s unvoiced line is drawn as a voiced one: " + unvoiced.look);
            const ratio = contrast(unvoiced.element);
            if (ratio < 4.5) throw new Error('Entry ' + number + "'s unvoiced line is " + ratio.toFixed(2) + ':1');
          }
          for (const number of [24, 25]) {
            if (line(number).look !== voiced.look) throw new Error('Entry ' + number + ' reads ' + line(number).look + ', not as voiced ' + voiced.look);
          }

          // Three marks, each apart from the other two by more than its words and hue.
          function mark(element) {
            const style = getComputedStyle(element);
            return {
              filled: rgba(style.backgroundColor)[3] > 0,
              edge: style.borderTopStyle !== 'none' ? style.borderTopStyle : style.boxShadow !== 'none' ? 'solid' : 'none',
              round: parseFloat(style.borderTopLeftRadius) >= 11,
              capitals: style.textTransform,
              icon: Boolean(element.querySelector('.icon')),
            };
          }
          const marks = {
            test: mark(document.getElementById('entry-26-test')),
            'not voiced': mark(document.querySelector('#entry-27 .outcome')),
            'cut short': mark(document.querySelector('#entry-25 .outcome')),
          };
          const names = Object.keys(marks);
          for (const one of names) {
            for (const other of names) {
              if (one < other && JSON.stringify(marks[one]) === JSON.stringify(marks[other])) {
                throw new Error('The ' + one + ' and ' + other + ' marks differ only in words or hue: ' + JSON.stringify(marks[one]));
              }
            }
          }
          const alerts = document.querySelectorAll('#entry-22 .i-alert').length;
          if (alerts !== 1) throw new Error('The failed row shows ' + alerts + ' alert icons');

          // The delay at rest: underlined as a control, its text whole on the row's end line.
          const delay = document.getElementById('entry-21-delay-button');
          if (!getComputedStyle(delay).textDecorationLine.includes('underline')) throw new Error('The delay looks like text at rest');
          for (const row of list.querySelectorAll('.entry')) {
            const meta = row.querySelector('.entry-meta');
            const end = row.getBoundingClientRect().right;
            for (const part of meta.querySelectorAll('.outcome, .delay, .entry-copy')) {
              const box = part.getBoundingClientRect();
              if (box.width > 0 && box.right > end + 0.5) throw new Error(row.id + "'s end overflows at " + part.className);
              if (part.scrollWidth > part.clientWidth + 1) throw new Error(row.id + "'s " + part.className + ' is cut');
            }
            const status = row.querySelector('.entry-status').getBoundingClientRect();
            const texts = row.querySelector('.entry-texts').getBoundingClientRect();
            const overlap = status.left < texts.right && texts.left < status.right && status.top < texts.bottom - 0.5 && texts.top < status.bottom - 0.5;
            if (overlap && texts.height > 0) throw new Error(row.id + "'s end overlaps its texts");
          }
        }
        """;

    [Theory]
    [InlineData(ThemeChoice.Light, 1280, 800, TextSize.Standard)]
    [InlineData(ThemeChoice.Dark, 1280, 800, TextSize.Standard)]
    [InlineData(ThemeChoice.Light, 776, 468, TextSize.Standard)]
    [InlineData(ThemeChoice.Dark, 819, 512, TextSize.Larger)]
    public void Unvoiced_text_and_the_three_marks_stand_apart_and_every_row_end_fits_on_session_and_in_the_dock(
        ThemeChoice theme, int width, int height, TextSize size)
    {
        var shown = Shown(theme, size);
        // The reader scrolled up before the latest row arrived: the strip under the list holds it.
        RunAtCssViewport(width, height, [
            .. shown[..^1],
            Inspect(new { place = "list", scrollUp = true }),
            shown[^1],
            Inspect(new { place = "pinned", scrollUp = false }),
            Inspect(new { place = "list", scrollUp = false }),
            Click("nav-profiles"),
            Inspect(new { place = "dock", scrollUp = false }),
        ], Inspection);
    }

    [Fact]
    public void The_delay_takes_the_pointer_across_24_pixels_and_opens_its_steps()
    {
        var shown = Shown(ThemeChoice.Light, TextSize.Standard);
        var opened = OperateAtCssViewport(1280, 800, [.. shown, Click("nav-profiles")], Inspection, page =>
        {
            var box = page.Evaluate<double[]>("(() => { const b = document.getElementById('entry-21-delay-button').getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2, b.height]; })()");
            Assert.True(box[2] < 24, "The delay's own box grew to " + box[2] + " px");
            // 11.5 px above the text's middle: inside a 24 px target, outside the text's own box.
            page.Press(box[0], box[1] - 11.5);
            page.Release(box[0], box[1] - 11.5);
            return page.Evaluate<string>("document.getElementById('entry-21-delay-button').getAttribute('aria-expanded')");
        });
        Assert.Equal("true", opened);
    }

    /// <summary>
    /// Translating, after rows enough to scroll: a voiced row (21), one failed after its translation (22), one waiting to
    /// be voiced (24), a cut short one (25), a test (26), and, latest, a cancelled one (27).
    /// </summary>
    private static PageStep[] Shown(ThemeChoice theme, TextSize size)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        app.Settle();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        var view = app.View.ToJsonString();
        var failure = new StepFailure(FailureCause.EngineError, "The voice model could not voice this line.");
        var delay = TimeSpan.FromMilliseconds(2200);
        TranscriptEntry[] entries =
        [
            .. Enumerable.Range(1, 12).Select(number => Entry(number, "前の発話", "An earlier line", UtteranceOutcome.Voiced, delay)),
            Entry(21, "右に敵が二人", "Two enemies on the right", UtteranceOutcome.Voiced, delay),
            Entry(22, "もうすぐ着きます", "I'll be there soon", UtteranceOutcome.Failed, null) with { Failure = failure },
            Entry(24, "待って", "Wait for me", null, null),
            Entry(25, "左の建物", "The building on the left", UtteranceOutcome.CutShort, delay),
            Entry(26, "テスト", "A test", UtteranceOutcome.Voiced, delay) with { IsTest = true },
            Entry(27, "やっぱりやめた", "Never mind", UtteranceOutcome.NotVoiced, null) with { WhyNotVoiced = NotVoicedReason.Cancelled },
        ];
        return [Deliver(view), .. entries.Select(entry => Deliver(WindowMessages.Entry(entry)))];
    }

    private static TranscriptEntry Entry(int number, string recognized, string translated, UtteranceOutcome? outcome, TimeSpan? delay) =>
        new(number, 3, Direction.Outgoing, recognized, translated, outcome, null, delay,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English,
            Steps: delay is null ? null : new StepTimes(Ms(600), Ms(900), Ms(500), Ms(200), null));

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}

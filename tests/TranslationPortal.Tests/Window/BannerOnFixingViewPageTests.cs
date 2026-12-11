using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A banner names what is missing and leads to what fixes it (G21): away from the fixing view its button opens that view
/// at the fixing control; on the fixing view it never offers to open the view in sight, and leads to the control instead.
/// The words follow the view as the user moves under a standing banner. Through the composed app and headless Edge.
/// </summary>
public sealed class BannerOnFixingViewPageTests
{
    // A refusal for a missing microphone, raised by the pass-through hotkey while the page is on Profiles.
    private static List<PageStep> MicrophoneRefused(AppRig app)
    {
        app.PageLoaded();
        app.Settle();
        var steps = app.Sent.Select(Deliver).ToList();
        steps.Add(Click("nav-profiles"));
        var before = app.Sent.Count;
        app.Tap(KeyboardKey.F9);
        app.Settle();
        steps.AddRange(app.Sent.Skip(before).Select(Deliver));
        return steps;
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_button_follows_the_view_and_on_the_fixing_view_leads_to_the_control(int width, int height)
    {
        using var app = new AppRig();
        var run = RunInFrame(width, height, [
            .. MicrophoneRefused(app),
            Inspect(new { op = "button", words = "Open Audio" }),
            Click("nav-audio-devices"),
            Inspect(new { op = "button", words = "Go to fix" }),
            Inspect(new { op = "press", view = "audio-devices-view", focus = "microphone-choice" }),
            Click("nav-engines"),
            Inspect(new { op = "button", words = "Open Audio" }),
            Inspect(new { op = "press", view = "audio-devices-view", focus = "microphone-choice" }),
            Inspect(new { op = "button", words = "Go to fix" }),
        ], Script);
        Assert.Empty(Intents(run));
    }

    [Fact]
    public void A_banner_arriving_on_its_fixing_view_leaves_focus_and_scroll_where_they_were()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.Settle();
        var steps = app.Sent.Select(Deliver).ToList();
        var before = app.Sent.Count;
        app.Tap(KeyboardKey.F9);
        app.Settle();
        RunInFrame(800, 580, [
            .. steps,
            Click("nav-audio-devices"),
            Inspect(new { op = "hold", focus = "headphones-choice" }),
            .. app.Sent.Skip(before).Select(Deliver),
            Inspect(new { op = "held", focus = "headphones-choice" }),
            Inspect(new { op = "button", words = "Go to fix" }),
        ], Script);
    }

    [Fact]
    public void The_VB_CABLE_link_keeps_focus_through_the_next_view_message()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var steps = app.Sent.Select(Deliver).ToList();
        var before = app.Sent.Count;
        app.Tap(KeyboardKey.F9);
        app.Settle();
        RunInFrame(800, 580, [
            .. steps,
            Click("nav-engines"),
            .. app.Sent.Skip(before).Select(Deliver),
            Inspect(new { op = "press", lack = "virtual-microphone", view = "audio-devices-view", focus = "" }),
            Deliver(app.View.ToJsonString()),
            Inspect(new { op = "link" }),
        ], Script);
    }

    [Theory]
    [InlineData("microphone", "microphone-choice")]
    [InlineData("headphones", "headphones-choice")]
    [InlineData("virtual-microphone", "virtual-microphone-heading")]
    [InlineData("call-app-not-chosen", "call-app-choice|call-app-title")]
    [InlineData("call-app-not-running", "call-app-choice|call-app-title")]
    [InlineData("call-app-started-translation-portal", "call-app-choice|call-app-title")]
    [InlineData("call-app-capture-failed", "listening")]
    [InlineData("profile", "active-profile-outgoing")]
    [InlineData("engine-language", "edit-profile-0")]
    public void Every_lack_a_banner_names_has_a_control_on_its_view_in_sight(string lack, string focus)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        RunInFrame(800, 580, [.. app.Sent.Select(Deliver), Inspect(new { op = "fix", lack, focus })], Script);
    }

    private static readonly string Script = """
        let held = null;
        function shownView() {
          return document.querySelector('.rail [data-view][aria-current="page"]')?.dataset.view;
        }
        function visible(element) {
          return Boolean(element) && !element.closest('[hidden]') && element.getClientRects().length > 0;
        }
        function fixButton(lack = 'microphone') {
          const buttons = [...document.querySelectorAll('#setbacks button[data-fix-lack="' + lack + '"]')].filter(visible);
          if (buttons.length !== 1) throw Error('Expected one fix button, found ' + buttons.length);
          return buttons[0];
        }
        function scroller() {
          return document.querySelector('[data-panel="audio-devices-view"]');
        }
        function inspectPage(expected) {
          if (expected.op === 'button') {
            const button = fixButton();
            if (button.textContent !== expected.words) throw Error('Button reads ' + button.textContent + ' on ' + shownView());
            const says = button.closest('li').querySelector('.says').textContent;
            if (!says) throw Error('The lack is not named');
            if (!button.getAttribute('aria-label').startsWith(expected.words)) throw Error('Label ' + button.getAttribute('aria-label'));
          } else if (expected.op === 'press') {
            fixButton(expected.lack).click();
            if (shownView() !== expected.view) throw Error('On ' + shownView());
            const focused = document.activeElement;
            if (focused?.id !== expected.focus) throw Error('Focus on ' + focused?.outerHTML.slice(0, 120));
            if (expected.lack === 'virtual-microphone' && !focused.matches('#audio-virtual-mic-remedy a[href]')) throw Error('Focus not on the link');
            const box = focused.getBoundingClientRect();
            if (box.top < 0 || box.bottom > innerHeight || box.left < 0 || box.right > innerWidth) throw Error('Control outside the viewport');
          } else if (expected.op === 'fix') {
            openFix(expected.lack);
            // The view the banner's words compare with is the one in sight, Settings' own tabs included.
            if (shownViewName() !== fixingView(expected.lack)[0]) throw Error('The view in sight reads ' + shownViewName());
            const focused = document.activeElement;
            if (!expected.focus.split('|').includes(focused?.id)) throw Error('Focus on ' + focused?.outerHTML.slice(0, 120));
            const box = focused.getBoundingClientRect();
            if (box.top < 0 || box.bottom > innerHeight || box.left < 0 || box.right > innerWidth) throw Error('Control outside the viewport');
          } else if (expected.op === 'link') {
            if (!document.activeElement?.matches('#audio-virtual-mic-remedy a[href]')) {
              throw Error('Focus left the link for ' + document.activeElement?.outerHTML.slice(0, 120));
            }
          } else if (expected.op === 'hold') {
            const control = document.getElementById(expected.focus);
            control.focus();
            held = scroller()?.scrollTop ?? 0;
          } else if (expected.op === 'held') {
            if (document.activeElement?.id !== expected.focus) throw Error('Focus moved to ' + document.activeElement?.outerHTML.slice(0, 120));
            if ((scroller()?.scrollTop ?? 0) !== held) throw Error('Scroll moved from ' + held);
          }
        }
        """;
}

using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Banners standing together above Session: an Outgoing refusal, Incoming turned off and the engine failure banner leave
/// every Session control whole in the window or reached by scrolling its own column, and each banner's act takes a
/// real click, after the wheel turned over the banners where they scroll (G19, G21).
/// </summary>
public sealed class SetbacksStackPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    private static readonly string[] Banners = ["refusal", "incoming-refusal", "engine-fallback"];

    private static PageStep[] ThreeBannersOnSession()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        var callApp = app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsksIncoming("on", 1)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        microphone.Remove();
        app.Settle();
        Assert.False((bool)app.PageAsks("translating", 2)["accepted"]!);
        app.Edge.RemoveProcess(callApp);
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["on"]!);
        var failed = WindowMessages.Entry(new TranscriptEntry(1, 3, Direction.Outgoing, "こんにちは", null, UtteranceOutcome.Failed,
            new StepFailure(FailureCause.ProviderUnreachable, "The step failed."), Engine: EngineName.Local));
        return [.. app.Sent.Select(Deliver), Deliver(failed)];
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(776, 468)]
    public void Every_Session_control_stays_reachable_and_each_banner_act_takes_a_real_click(int width, int height)
    {
        var steps = ThreeBannersOnSession();

        var unreachable = OperateAtCssViewport(width, height, steps, "", page =>
        {
            Assert.Equal(["refusal", "incoming-refusal", "engine-fallback"], page.Evaluate<string[]>(
                "[...document.querySelectorAll('#setbacks > *')].filter((each) => each.getClientRects().length).map((each) => each.id)"));
            return page.Evaluate<string[]>(UnreachableSessionControls);
        });
        Assert.Empty(unreachable);

        foreach (var banner in Banners)
        {
            var (before, after) = OperateAtCssViewport(width, height, steps, "", page =>
            {
                // The banner's first act, or its close button when the setup list below names its fix.
                var act = page.Evaluate<string>("(() => { const buttons = [...document.querySelectorAll('#" + banner + " button')]"
                    + ".filter((each) => each.getClientRects().length); const act = buttons.find((each) => each.classList.contains('message-action'))"
                    + " ?? buttons.find((each) => each.classList.contains('message-close')); act.id ||= 'act-under-test'; return act.id; })()");
                var actId = JsonSerializer.Serialize(act);
                var region = page.Evaluate<double[]>(
                    "(() => { const box = document.getElementById('setbacks').getBoundingClientRect(); return [box.left + box.width / 2, box.top + 8]; })()");
                // The wheel over the banners, until the act shows whole and on top where it stands.
                for (var turn = 0; turn < 20 && !page.Evaluate<bool>(OnTop(actId)); turn++)
                {
                    page.Wheel(region[0], region[1], 60);
                    page.Evaluate<bool>(ScrollSettled);
                }

                Assert.True(page.Evaluate<bool>(OnTop(actId)), "#" + banner + "'s act " + act + " is never reached by the wheel");
                const string State = "[document.querySelector('.rail [aria-current=page]')?.dataset.view, document.getElementById('" + "BANNER" + "').hidden, window.standInPosted.length].join()";
                var before = page.Evaluate<string>(State.Replace("BANNER", banner, StringComparison.Ordinal));
                var middle = page.Evaluate<double[]>(
                    "(() => { const box = document.getElementById(" + actId + ").getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
                page.Move(middle[0], middle[1]);
                page.Press(middle[0], middle[1]);
                page.Release(middle[0], middle[1]);
                return (before + " " + act, page.Evaluate<string>(State.Replace("BANNER", banner, StringComparison.Ordinal)) + " " + act);
            });
            Assert.NotEqual(banner + " " + before, banner + " " + after);
        }
    }

    // A wheel's scroll can glide over several frames: wait until no scroll position moves for three frames.
    private const string ScrollSettled = """
        new Promise((resolve) => {
          const positions = () => [...document.querySelectorAll('*')].filter((each) => each.scrollTop).map((each) => each.scrollTop).join();
          let last = positions(), still = 0;
          const frame = () => { const now = positions(); still = now === last ? still + 1 : 0; last = now; still >= 3 ? resolve(true) : requestAnimationFrame(frame); };
          requestAnimationFrame(frame);
        })
        """;

    private static string OnTop(string actId) => "(() => { const act = document.getElementById(" + actId + ");"
        + " if (!act || !act.getClientRects().length) return false; const box = act.getBoundingClientRect();"
        + " if (box.top < 0 || box.bottom > innerHeight || box.left < 0 || box.right > innerWidth) return false;"
        + " const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2); return Boolean(hit && act.contains(hit)); })()";

    // Session's visible controls that, scrolled into view within their own columns, are still cut by the window or by a
    // column, or covered at their middle.
    private const string UnreachableSessionControls = """
        (() => {
          const view = document.getElementById('session-view');
          const controls = [...view.querySelectorAll('button, input, select, [role="switch"]')]
            .filter((each) => each.getClientRects().length && getComputedStyle(each).visibility === 'visible');
          const failed = [];
          for (const control of controls) {
            control.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            const box = control.getBoundingClientRect();
            let clip = { top: 0, left: 0, bottom: innerHeight, right: innerWidth };
            for (let parent = control.parentElement; parent; parent = parent.parentElement) {
              const style = getComputedStyle(parent);
              if (/(auto|scroll|hidden|clip)/.test(style.overflowY + style.overflowX)) {
                const edge = parent.getBoundingClientRect();
                clip = { top: Math.max(clip.top, edge.top), left: Math.max(clip.left, edge.left),
                  bottom: Math.min(clip.bottom, edge.bottom), right: Math.min(clip.right, edge.right) };
              }
            }
            const name = '#' + (control.id || control.className) + ' ' + control.textContent.trim().slice(0, 20);
            if (box.top < clip.top - 0.5 || box.bottom > clip.bottom + 0.5 || box.left < clip.left - 0.5 || box.right > clip.right + 0.5) {
              failed.push(name + ' cut: ' + JSON.stringify([box.top, box.bottom, clip.top, clip.bottom]));
              continue;
            }
            const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            if (!hit || !(control.contains(hit) || hit.contains(control) && hit === control.closest('label'))) {
              failed.push(name + ' covered by ' + (hit ? hit.tagName + '#' + hit.id + '.' + hit.className : 'nothing'));
            }
          }
          return failed;
        })()
        """;
}

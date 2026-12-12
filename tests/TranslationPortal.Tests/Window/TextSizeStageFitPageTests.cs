using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The assembled shell at every CSS viewport a text size can leave the page (F2, F3): the smallest and the usual window
/// at the standard size, and the smallest window and a narrow monitor-clamped one zoomed to 150 %. Session, Profiles,
/// Audio and General keep their controls inside the window's width, the header's switches and warnings whole, and the
/// rail's and the setup strip's words in sight, in both themes, with Listening, the own-voice warning, the virtual
/// microphone's recorder and the docked transcript all showing.
/// </summary>
public sealed class TextSizeStageFitPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    public static TheoryData<int, int, bool, ThemeChoice> Viewports()
    {
        TheoryData<int, int, bool, ThemeChoice> cases = new();
        // (800 × 580 and 1280 × 800 at 100 %; 800 × 580 and 320 × 500 device-independent frames clamped at 150 %.)
        foreach (var (width, height, framed) in new[] { (800, 580, false), (1280, 800, false), (533, 387, true), (213, 333, true) })
        {
            cases.Add(width, height, framed, ThemeChoice.Light);
            cases.Add(width, height, framed, ThemeChoice.Dark);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public void Session_Profiles_Audio_and_General_stay_usable_while_everything_shows(int width, int height, bool framed, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.ChooseTextSize(TextSize.Largest).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        app.Settle();
        Assert.True((bool)app.View["incoming"]!["listeningActive"]!);
        Assert.True((bool)app.View["outgoing"]!["carriesOwnVoice"]!);
        var view = app.View.DeepClone().AsObject();
        view["virtualMicrophone"]!["recordingPrograms"] = new JsonArray("Example Call");

        PageStep[] steps = [
            .. app.Sent.Select(Deliver),
            Deliver(view.ToJsonString()),
            Deliver(WindowMessages.Entry(new TranscriptEntry(1, 1, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right, watch out", null, null))),
            Deliver(WindowMessages.Entry(new TranscriptEntry(2, 1, Direction.Incoming, "Nice, let's push now", null, null, null))),
            NoHorizontalOverflow(), Inspect(new { view = "session-view", recorder = true }),
            Click("nav-profiles"), NoHorizontalOverflow(), Inspect(new { view = "profiles-view", recorder = true }),
            Click("nav-audio-devices"), NoHorizontalOverflow(), Inspect(new { view = "audio-devices-view", recorder = true }),
            Click("nav-general"), NoHorizontalOverflow(), Inspect(new { view = "general-view", recorder = true }),
        ];
        Run(width, height, framed, steps);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public void The_way_back_through_setup_stays_in_sight(int width, int height, bool framed, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Local.SetReady(false);
        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        app.PageLoaded();
        app.Settle();
        var engineMissing = app.View.ToJsonString();
        app.Local.SetReady(true);
        app.Settle();
        var profileMissing = app.View.ToJsonString();

        Run(width, height, framed, [
            .. app.Sent.Select(Deliver),
            Deliver(engineMissing),
            NoHorizontalOverflow(), Inspect(new { view = "session-view" }),
            Click("setup-engine"),
            Deliver(profileMissing),
            // Engines is not one of the four views: only its strip is checked here, not its own sideways fit.
            NoHorizontalOverflow(), Inspect(new { view = "engines-view", strip = true, sideways = false }),
            Click("setup-return-next"),
            NoHorizontalOverflow(), Inspect(new { view = "profiles-view" }),
        ]);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public void The_longest_setup_strip_and_Engine_row_refusal_fit_and_shift_no_other_row_button(int width, int height, bool framed, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Local.SetReady(false);
        app.Edge.CableRecording!.Remove();
        app.PageLoaded();
        app.WaitForView(view => !(bool)view["virtualMicrophone"]!["present"]!);
        var devicesAndCableMissing = app.View.ToJsonString();
        app.MakeHeadphonesPresent();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        var notDownloaded = WindowMessages.LocalModels(new LocalModelsState(false, false, 5_000_000_000L, null, null), removing: false, keptBytes: 0);
        var refusal = app.PageAsks(901, "download-local-models");
        Assert.False((bool)refusal["accepted"]!);
        var reason = (string)refusal["reason"]!;

        Run(width, height, framed, [
            .. app.Sent.Select(Deliver),
            Deliver(devicesAndCableMissing),
            Deliver(notDownloaded),
            Inspect(new { view = "session-view", refusalCheck = "before" }),
            Click("setup-engine"),
            Deliver(WindowMessages.Answer(1, new IntentAnswer(false, reason))),
            NoHorizontalOverflow(), Inspect(new { view = "session-view", refusalCheck = "after", reason }),
            // Longest strip labels: "Microphone & headphones ready" + "Next: Virtual microphone" + "Back to Session".
            Click("nav-audio-devices"),
            Deliver(cableMissing),
            NoHorizontalOverflow(), Inspect(new { view = "audio-devices-view", strip = true }),
        ]);
    }

    private static void Run(int width, int height, bool framed, PageStep[] steps)
    {
        if (framed)
        {
            RunInFrame(width, height, steps, Inspection);
        }
        else
        {
            RunAtCssViewport(width, height, steps, Inspection);
        }
    }

    private const string Inspection = """
        function inspectPage({ view, recorder, strip, sideways, refusalCheck, reason }) {
          const where = () => ' on ' + view + ' at ' + innerWidth + 'x' + innerHeight;
          const fail = (message) => { throw new Error(message + where()); };
          const box = (element) => element.getBoundingClientRect();
          const shown = (element) => {
            if (!element || element.closest('[hidden]')) return false;
            const rect = box(element);
            return rect.width > 0 && rect.height > 0 && getComputedStyle(element).visibility !== 'hidden';
          };
          const label = (element) => '#' + (element.id || element.className || element.tagName);
          // Inside the window's width and not cut by any ancestor that clips its overflow.
          const across = (element) => {
            const rect = box(element);
            if (rect.left < -0.5 || rect.right > innerWidth + 0.5) return false;
            for (let parent = element.parentElement; parent; parent = parent.parentElement) {
              const style = getComputedStyle(parent);
              if (style.overflowX === 'visible' || style.display === 'contents') continue;
              const clip = box(parent);
              if (rect.left < clip.left - 0.5 || rect.right > clip.right + 0.5) return false;
            }
            return true;
          };
          const panel = document.getElementById(view);
          if (!shown(panel)) fail('The view is not shown');
          // Nothing in the view scrolls sideways: what overflows its pane is cut off in the window.
          for (const element of sideways === false ? [] : [panel, ...panel.querySelectorAll('*')]) {
            const style = getComputedStyle(element);
            if (shown(element) && ['auto', 'scroll'].includes(style.overflowX) && element.scrollWidth > element.clientWidth + 1) {
              fail(label(element) + ' scrolls sideways: ' + element.scrollWidth + ' in ' + element.clientWidth);
            }
          }
          const controls = [...document.querySelectorAll('header.status button, header.status select, header.status input, .rail button, #' + view + ' button, #' + view + ' select, #' + view + ' input, #' + view + ' a[href]')]
            .filter((control) => shown(control) && !control.closest('.sr-only, [aria-hidden="true"]') && control.type !== 'hidden');
          if (controls.length < 4) fail('Only ' + controls.length + ' controls are shown');
          for (const control of controls) {
            if (!across(control)) fail(label(control) + ' is cut off: ' + JSON.stringify(box(control)));
          }
          // The header's switches answer at their faces.
          for (const segment of document.querySelectorAll('header.status .segmented .seg')) {
            const rect = box(segment);
            if (rect.bottom > innerHeight || rect.top < 0) fail(label(segment) + ' is outside the window');
            const hit = document.elementFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2);
            if (!segment.contains(hit)) fail(label(segment) + ' is covered by ' + (hit?.id || hit?.className));
          }
          for (const id of ['listening-indicator', 'outgoing-now']) {
            const element = document.getElementById(id);
            if (id === 'listening-indicator' && !recorder) continue;
            if (!shown(element) || !across(element) || !window.standInTextVisible(element)) fail('#' + id + ' is not whole: ' + JSON.stringify(box(element)));
          }
          if (recorder) {
            if (!document.getElementById('outgoing-now').classList.contains('is-own-voice')) fail('The own-voice warning is not shown');
            const rail = document.getElementById('virtual-microphone-rail');
            if (!shown(rail) || !across(rail)) fail('The virtual microphone on the rail is not in sight');
            if (view !== 'session-view') {
              const dock = document.getElementById('live-transcript-dock');
              if (!shown(dock) || !across(dock)) fail('The docked transcript is not in sight');
            }
          }
          if (strip) {
            const back = document.getElementById('setup-return');
            if (!shown(back)) fail('The setup strip is not shown');
            for (const id of ['setup-return-done', 'setup-return-next', 'setup-return-session']) {
              const element = document.getElementById(id);
              if (!shown(element) || !across(element)) fail('#' + id + ' is cut off: ' + JSON.stringify(box(element)));
            }
          }
          if (refusalCheck === 'before') {
            window.__rowEdges = ['setup-devices', 'setup-profile', 'setup-virtual-microphone']
              .map(id => { const r = box(document.getElementById(id)); return [id, r.left, r.right]; });
          } else if (refusalCheck === 'after') {
            const note = document.getElementById('setup-engine-refusal');
            if (!shown(note) || note.textContent !== reason || !across(note)) fail('Engine row refusal missing or cut off');
            for (const [id, left, right] of window.__rowEdges) {
              const r = box(document.getElementById(id));
              if (Math.abs(r.left - left) > 0.5 || Math.abs(r.right - right) > 0.5) {
                fail('#' + id + ' moved horizontally from [' + left + ',' + right + '] to [' + r.left + ',' + r.right + ']');
              }
            }
          }
        }
        """;
}

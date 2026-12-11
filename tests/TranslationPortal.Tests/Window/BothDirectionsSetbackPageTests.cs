using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// "When both directions were turned off and both are ready again, one banner ... with one 'Resume both'; likewise one
/// red banner listing both lacks while they are missing" (G21): a headset that is both the microphone and the headphones
/// turns both directions off for causes that differ by name. Through the composed app and the shipped page.
/// </summary>
public sealed class BothDirectionsSetbackPageTests
{
    private const string Both = "both-directions-setback";
    private const string Outgoing = "refusal";
    private const string Incoming = "incoming-refusal";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    [Fact]
    public void A_headset_unplugged_mid_call_shows_one_banner_while_missing_and_one_Resume_both_once_back()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        List<PageStep> steps = [.. app.Sent.Select(Deliver)];

        microphone.Remove();
        headphones.Remove();
        app.Settle();
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        steps.Add(Deliver(app.View.ToJsonString()));
        RunPage([.. steps, Expect(Both, alarm: true, says: ["microphone", "headphones"], missing: ["microphone", "headphones"], action: null),
            Expect(Outgoing, shown: false), Expect(Incoming, shown: false)]);

        // The microphone alone back: one red banner still, saying what is back and what is still missing, and offering
        // only the direction that can resume.
        microphone.Return();
        app.Settle();
        steps.Add(Deliver(app.View.ToJsonString()));
        RunPage([.. steps, Expect(Both, alarm: true, says: ["microphone", "headphones"], missing: ["headphones"], action: "Switch to Translating")]);

        // Dismissed, it stays closed while nothing new happens, and returns when something goes missing again.
        steps.Add(Inspect(new { banner = Both, close = true }));
        steps.Add(Deliver(app.View.ToJsonString()));
        RunPage([.. steps, Expect(Both, shown: false), Expect(Outgoing, shown: false), Expect(Incoming, shown: false)]);
        microphone.Remove();
        app.Settle();
        steps.Add(Deliver(app.View.ToJsonString()));
        RunPage([.. steps, Expect(Both, alarm: true, says: ["microphone", "headphones"], missing: ["microphone", "headphones"], action: null)]);

        microphone.Return();
        headphones.Return();
        app.Settle();
        steps.Add(Deliver(app.View.ToJsonString()));
        RunPage([.. steps, Expect(Both, alarm: false, says: ["microphone", "headphones"], missing: [], action: "Resume both"),
            Expect(Outgoing, shown: false), Expect(Incoming, shown: false)]);

        // Resume both asks for the interrupted mode and for Incoming, and once both run, no banner is left.
        steps.Add(Inspect(new { banner = Both, click = "Resume both" }));
        var asked = Intents(RunPage([.. steps])).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        Assert.Equal(["outgoing-mode:translating", "incoming-mode:on"],
            asked.Select(intent => (string?)intent["name"] + ":" + (string?)intent["arguments"]!["mode"]));
        var before = app.Sent.Count;
        foreach (var intent in asked)
        {
            app.PageSays(intent.ToJsonString());
        }
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        app.Settle();
        Assert.Equal("translating", app.Mode);
        steps.AddRange(app.Sent.Skip(before).Select(Deliver));
        RunPage([.. steps, Expect(Both, shown: false), Expect(Outgoing, shown: false), Expect(Incoming, shown: false)]);
    }

    [Fact]
    public void Headphones_alone_turn_off_Incoming_alone_and_keep_its_own_banner()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);

        headphones.Remove();
        app.Settle();
        Assert.Equal("translating", app.Mode);
        RunPage([.. app.Sent.Select(Deliver), Expect(Both, shown: false), Expect(Outgoing, shown: false),
            Expect(Incoming, shown: true, says: ["headphones"])]);
    }

    [Fact]
    public void Deleting_the_shared_profile_lists_what_each_direction_lacks_in_its_own_words()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);

        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        app.Settle();
        Assert.Equal("off", app.Mode);
        RunPage([.. app.Sent.Select(Deliver), Expect(Both, alarm: true, missing: ["profile", "profile"], action: null)]);
    }

    [Fact]
    public void An_unconfirmed_capture_of_the_call_app_keeps_Resume_both_away()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        microphone.Remove();
        headphones.Remove();
        app.Settle();
        microphone.Return();
        headphones.Return();
        app.Settle();

        // The incoming setback as the host words a failed capture not yet seen to succeed: still missing.
        var view = app.View.DeepClone().AsObject();
        var items = view["incoming"]!["setback"]!["items"]!.AsArray();
        items.Add(new JsonObject
        {
            ["lack"] = "call-app-capture-failed",
            ["missing"] = true,
            ["says"] = "Capture of Example Call failed.",
            ["remedy"] = "Once nothing else is missing, turn Incoming on again.",
        });
        RunPage([.. app.Sent.Select(Deliver), Deliver(view.ToJsonString()),
            Expect(Both, alarm: true, says: ["capture"], missing: ["call-app-capture-failed"], action: "Switch to Translating")]);
    }

    [Theory]
    [InlineData(false, false, "Translating and Incoming turned off · the call hears nothing", null)]
    [InlineData(true, false, "Translating and Incoming turned off · Translating can resume, Incoming cannot yet", "Switch to Translating")]
    [InlineData(false, true, "Translating and Incoming turned off · Incoming can resume, Translating cannot yet", "Turn Incoming on")]
    [InlineData(true, true, "Translating and Incoming are ready", "Resume both")]
    public void The_heading_names_the_direction_that_can_resume_and_the_one_act_resumes_it(bool microphoneBack, bool headphonesBack, string heading, string? action)
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        microphone.Remove();
        headphones.Remove();
        app.Settle();
        if (microphoneBack) microphone.Return();
        if (headphonesBack) headphones.Return();
        app.Settle();

        var page = RunPage([.. app.Sent.Select(Deliver), Expect(Both, alarm: action != "Resume both", heading: heading, action: action)]);
        // The header still says what the call hears: both directions are off until the act is taken.
        Assert.Equal("· call hears nothing", page.TextOf("outgoing-now"));
        if (action is null)
        {
            return;
        }

        var asked = Intents(RunPage([.. app.Sent.Select(Deliver), Inspect(new { banner = Both, click = action })]))
            .Select(text => JsonNode.Parse(text)!.AsObject()).Select(intent => (string?)intent["name"] + ":" + (string?)intent["arguments"]!["mode"]);
        Assert.Equal(
            [.. microphoneBack ? ["outgoing-mode:translating"] : Array.Empty<string>(), .. headphonesBack ? ["incoming-mode:on"] : Array.Empty<string>()],
            asked);
    }

    private static PageStep Expect(string banner, bool shown = true, bool? alarm = null, string[]? says = null, string[]? missing = null, string? action = "", string? heading = null)
        => Inspect(new { banner, shown, alarm, says, missing, action, checkAction = action != "", heading });

    private static PageRun RunPage(PageStep[] steps) => RunAtCssViewport(1280, 800, steps, Inspection);

    private const string Inspection = """
        function inspectPage({ banner, shown, alarm, says, missing, action, checkAction, close, click, heading }) {
          const panel = document.getElementById(banner);
          const visible = (node) => Boolean(node?.getClientRects().length && getComputedStyle(node).visibility === 'visible');
          const require = (ok, message) => { if (!ok) throw new Error('#' + banner + ': ' + message); };
          const buttons = () => [...panel.querySelectorAll('button')].filter(visible);
          if (close) {
            const button = buttons().find((each) => /^(close|dismiss)\b/i.test(each.getAttribute('aria-label') || ''));
            require(button, 'no close button');
            button.click();
            return;
          }
          if (click) {
            const button = buttons().find((each) => each.textContent.trim() === click);
            require(button, 'no button ' + click);
            button.click();
            return;
          }
          require(visible(panel) === shown, 'expected ' + (shown ? 'shown' : 'hidden'));
          if (!shown) return;
          if (alarm !== null) {
            require(panel.classList.contains('danger') === alarm && (panel.getAttribute('role') === 'alert') === alarm,
              'expected ' + (alarm ? 'an alarm' : 'a calm banner') + ': ' + panel.className + ' ' + panel.getAttribute('role'));
          }
          if (heading && panel.querySelector('.refusal-title').textContent !== heading) require(false, 'heading ' + panel.querySelector('.refusal-title').textContent);
          const text = panel.innerText.toLowerCase();
          for (const word of says ?? []) require(text.includes(word), 'does not mention ' + word + ': ' + panel.innerText);
          if (missing) {
            const shownMissing = [...panel.querySelectorAll('li.lack')].filter((row) => row.querySelector('.remedy')).map((row) => row.dataset.lack);
            require(JSON.stringify(shownMissing) === JSON.stringify(missing), 'missing items ' + JSON.stringify(shownMissing));
          }
          if (checkAction) {
            const actions = buttons().filter((each) => each.classList.contains('message-retry')).map((each) => each.textContent.trim());
            require(JSON.stringify(actions) === JSON.stringify(action ? [action] : []), 'actions ' + JSON.stringify(actions));
          }
          if (banner === 'both-directions-setback') {
            const banners = [...document.querySelectorAll('#setbacks > *')].filter(visible);
            require(banners.length === 1, 'expected one banner, saw ' + banners.map((each) => each.id).join(', '));
          }
        }
        """;
}

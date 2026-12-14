using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Whether an app listens on the virtual microphone, as Windows' recording sessions on it hint, where the user looks
/// mid-call (INTENT A-93): with the list known and empty while translating or in pass-through, the header, Session's
/// Outgoing box, Audio and the rail's foot (its icon's dot below 1080 px) warn in amber that no app listens; a listening
/// program is named; unknown, a virtual microphone not working, and Off raise nothing. Modes are switched by real
/// pointer and key input on the shipped page, relayed to the composition.
/// </summary>
public sealed class CableListeningPageTests
{
    private const string Warning = "no app listening on CABLE Output";
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);

    // The four places as drawn now, with the theme's amber resolved to the same computed form as the colours read.
    private const string Places = """
        JSON.stringify((() => {
          const probe = document.createElement('i');
          probe.style.color = 'var(--amber)';
          document.body.append(probe);
          const amber = getComputedStyle(probe).color;
          probe.remove();
          const byId = (id) => document.getElementById(id);
          const colour = (id) => getComputedStyle(byId(id)).color;
          const spare = byId('session-outgoing-push-to-talk');
          const sub = byId('capture-style-status');
          const speak = byId('session-outgoing-speak').getBoundingClientRect();
          const subBox = sub.getBoundingClientRect();
          return {
            amber,
            nowWhole: byId('outgoing-now').scrollWidth <= byId('outgoing-now').clientWidth,
            now: byId('outgoing-now').textContent, nowTitle: byId('outgoing-now').title, nowAmber: colour('outgoing-now') === amber,
            sub: sub.textContent, subTitle: sub.title, subAmber: colour('capture-style-status') === amber,
            subInside: subBox.left >= speak.left - 0.5 && subBox.right <= speak.right + 0.5,
            spareInside: spare.hidden || spare.getBoundingClientRect().bottom <= speak.bottom + 0.5,
            spare: spare.hidden ? '' : spare.textContent, spareAmber: !spare.hidden && colour('session-outgoing-push-to-talk') === amber,
            audio: byId('audio-virtual-mic-use').textContent, audioAmber: colour('audio-virtual-mic-use') === amber,
            rail: byId('rail-microphone-use').hidden ? '' : byId('rail-microphone-use').textContent,
            railAmber: colour('rail-microphone-use') === amber,
            railUnused: byId('virtual-microphone-rail').hasAttribute('data-unused'),
            dotAmber: getComputedStyle(document.querySelector('.rail-microphone-icon'), '::after').backgroundColor === amber,
            mainFits: document.querySelector('main').scrollWidth <= document.querySelector('main').clientWidth,
          };
        })())
        """;

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Nobody_listening_warns_in_all_four_places_while_translating_or_in_pass_through_and_never_in_off(int width, int height, ThemeChoice theme)
    {
        using var app = ListenedTo(theme, []);

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            // Off with nobody listening: nothing to alarm an idle user.
            AssertQuiet(Read(page), "· call hears nothing");

            var relayed = 0;
            page.ClickId("outgoing-translating");
            relayed = page.Relay(app, relayed);
            Assert.Equal("translating", (string?)app.View["outgoing"]!["mode"]);
            var translating = AssertWarns(Read(page), width, "· " + Warning, "No app listening on CABLE Output");
            Assert.True((bool)translating["nowWhole"]!, "The header cuts the warning short");

            // Pass-through by keyboard: the user's own voice reaches no call either.
            page.Evaluate<bool>("(document.getElementById('outgoing-pass-through').focus(), true)");
            page.KeyWithText("Enter", 13, "\r");
            relayed = page.Relay(app, relayed);
            Assert.Equal("pass-through", (string?)app.View["outgoing"]!["mode"]);
            AssertWarns(Read(page), width, "· " + Warning, "No app listening on CABLE Output");

            // With the original volume above silent the own voice is live on the virtual microphone, and still said (G26).
            Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
            page.ClickId("outgoing-translating");
            relayed = page.Relay(app, relayed);
            Assert.True((bool)app.View["outgoing"]!["carriesOwnVoice"]!);
            var ownVoice = AssertWarns(Read(page), width, "· own voice live · " + Warning, "Own voice live · no app listening on CABLE Output");
            Assert.Equal("Own voice live · no app listening on CABLE Output", (string?)ownVoice["nowTitle"]);

            // While the capture style changes over, the box's spare line keeps the warning.
            Assert.True(app.Settings.SetOutgoingOriginalVolume(0).IsSaved);
            app.Settle();
            var switching = (JsonObject)app.View.DeepClone();
            var settings = switching["outgoingSettings"]!;
            settings["captureStyle"] = (string?)settings["effectiveCaptureStyle"] == "open-mic" ? "push-to-talk" : "open-mic";
            page.Deliver(switching.ToJsonString());
            var changingOver = Read(page);
            Assert.EndsWith(" is next", (string?)changingOver["sub"]);
            Assert.Equal("No app listening on CABLE Output", (string?)changingOver["spare"]);
            Assert.True((bool)changingOver["spareAmber"]!);
            Assert.True((bool)changingOver["spareInside"]!, "The warning spills below Session's box");
            Assert.True((bool)changingOver["nowAmber"]!);

            // Off by pointer: no warning anywhere.
            page.Deliver(app.View.ToJsonString());
            page.ClickId("outgoing-off");
            page.Relay(app, relayed);
            AssertQuiet(Read(page), "· call hears nothing");
            return true;
        });
    }

    [Fact]
    public void Unknown_sessions_or_a_virtual_microphone_not_working_raise_no_alarm()
    {
        using var app = ListenedTo(ThemeChoice.Light, null);
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();
        var unknown = Read(app, 800, 580);
        AssertQuiet(unknown, "· call hears the translation");
        Assert.Equal("Call hears the translation", (string?)unknown["sub"]);

        app.Edge.CableRecording!.Sessions = [];
        app.Advance(Poll);
        Assert.True((bool)Read(app, 800, 580)["dotAmber"]!);
        app.Cable!.FailStream();
        app.Advance(Poll);
        Assert.False((bool)app.View["virtualMicrophone"]!["present"]!);
        var notWorking = Read(app, 800, 580);
        // Its own state's amber diamond, not the warning.
        Assert.False((bool)notWorking["railUnused"]!);
        Assert.DoesNotContain("listening", (string?)notWorking["now"]);
        Assert.DoesNotContain("listening", (string?)notWorking["audio"]);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void Listening_programs_are_named_on_one_line_inside_their_boxes(int width, int height, ThemeChoice theme)
    {
        using var app = ListenedTo(theme, [new(50, true, false, null)]);
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();
        var discord = Read(app, width, height);
        Assert.Equal("· call hears the translation", (string?)discord["now"]);
        Assert.Equal("Discord listening · call hears the translation", (string?)discord["nowTitle"]);
        Assert.Equal("Discord listening · call hears the translation", (string?)discord["sub"]);
        Assert.Equal("In use by Discord", (string?)discord["audio"]);
        Assert.False((bool)discord["subAmber"]!);
        Assert.False((bool)discord["dotAmber"]!);

        const string LongName = "Conference Recorder Professional Edition for Simultaneous Interpretation";
        app.Edge.AddProcess(60, 10, 100, @"C:\Apps\Recorder\recorder.exe", LongName);
        app.Edge.CableRecording!.Sessions = [new(50, true, false, null), new(60, true, false, null)];
        app.Advance(Poll);
        Assert.True((bool)app.PageAsks("pass-through", 901)["accepted"]!);
        app.Settle();
        var several = Read(app, width, height);
        var named = $"{LongName}, Discord listening · call hears your own voice";
        Assert.Equal(named, (string?)several["sub"]);
        Assert.Equal(named, (string?)several["subTitle"]);
        Assert.True((bool)several["subInside"]!, "Session's line leaves its box");
        Assert.True((bool)several["mainFits"]!, "The page scrolls sideways");
        Assert.Equal($"In use by {LongName}, Discord", (string?)several["audio"]);
    }

    [Fact]
    public void A_renamed_virtual_microphone_is_warned_of_by_its_own_name()
    {
        using var app = ListenedTo(ThemeChoice.Light, []);
        app.Edge.CableRecording!.Rename("Call Mic (VB-Audio Virtual Cable)");
        app.Settle();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Advance(Poll);
        var renamed = Read(app, 1280, 800);
        Assert.Equal("· no app listening on Call Mic", (string?)renamed["now"]);
        Assert.Equal("No app listening on Call Mic", (string?)renamed["audio"]);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void The_audible_check_switches_Off_then_Pass_through_by_pointer_and_key_and_keeps_focus_on_the_card(int width, int height, ThemeChoice theme)
    {
        using var app = ListenedTo(theme, []);
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click("nav-audio-devices")], "", page =>
        {
            Assert.Contains("Keep your headphones as the output device.", page.TextOf("call-app-step-choose"), StringComparison.Ordinal);
            Assert.Equal("Check it: say 'test' in Off, then in Pass-through. Use your call app's mic test or ask a listener: silence first, then your voice.",
                page.TextOf("call-app-step-check"));

            // Off by pointer: the call app should now hear silence, and focus moves on to the check's second half, which
            // stays where it was beside Off (at 1280 px the transcript dock leaving with translating moves the whole card).
            const string PassThroughLeft = "document.getElementById('call-app-check-pass-through').getBoundingClientRect().left"
                + " - document.getElementById('call-app-check-off').getBoundingClientRect().left";
            var passThroughAt = page.Evaluate<double>(PassThroughLeft);
            page.ClickId("call-app-check-off");
            var relayed = page.Relay(app, 0);
            Assert.Equal("off", (string?)app.View["outgoing"]!["mode"]);
            Assert.Equal("In Off: say 'test'. The call should hear silence.", page.TextOf("call-app-check-feedback"));
            Assert.True(page.Evaluate<bool>("document.getElementById('call-app-check-off').disabled"));
            Assert.Equal("call-app-check-pass-through", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.Equal(passThroughAt, page.Evaluate<double>(PassThroughLeft), 0.5);

            // Pass-through by key: the user's own voice, and focus back on Off.
            page.KeyWithText("Enter", 13, "\r");
            page.Relay(app, relayed);
            Assert.Equal("pass-through", (string?)app.View["outgoing"]!["mode"]);
            Assert.Equal("In Pass-through: say 'test'. The call should hear your voice.", page.TextOf("call-app-check-feedback"));
            Assert.Equal("call-app-check-off", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.Equal("No app listening on CABLE Output", page.TextOf("audio-virtual-mic-use"));
            var hit = page.Evaluate<bool>("(() => { const b = document.getElementById('call-app-check-off').getBoundingClientRect();"
                + " return document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2)?.closest('#call-app-check-off') !== null; })()");
            Assert.True(hit, "Off is covered");

            // The virtual microphone stops working with focus on Off: its steps hide, and focus goes to the card's heading.
            var sentBefore = app.Sent.Count;
            app.Cable!.FailStream();
            app.Advance(Poll);
            foreach (var message in app.Sent.Skip(sentBefore).ToArray())
            {
                page.Deliver(message);
            }

            Assert.True(page.Evaluate<bool>("document.getElementById('audio-virtual-mic-present-box').hidden"));
            Assert.Equal("call-app-title", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            return true;
        });
    }

    /// <summary>Everything present, Discord running, and Windows' sessions on the virtual microphone as given.</summary>
    private static AppRig ListenedTo(ThemeChoice theme, List<CaptureSession>? sessions)
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        app.Edge.CableRecording!.Sessions = sessions;
        app.PageLoaded();
        app.Advance(Poll);
        return app;
    }

    private static JsonObject Read(PointerSession page) => JsonNode.Parse(page.Evaluate<string>(Places))!.AsObject();

    private static JsonObject Read(AppRig app, int width, int height) =>
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", Read);

    private static JsonObject AssertWarns(JsonObject places, int width, string header, string session)
    {
        Assert.Equal(header, (string?)places["now"]);
        Assert.True((bool)places["nowAmber"]!, "The header is not amber");
        Assert.Equal(session, (string?)places["sub"]);
        Assert.True((bool)places["subAmber"]!, "Session's line is not amber");
        Assert.True((bool)places["subInside"]!, "Session's line leaves its box");
        Assert.Equal("No app listening on CABLE Output", (string?)places["audio"]);
        Assert.True((bool)places["audioAmber"]!, "Audio's line is not amber");
        Assert.Equal("No app listening on CABLE Output", (string?)places["rail"]);
        Assert.True((bool)places["railAmber"]!, "The rail's line is not amber");
        Assert.True((bool)places["railUnused"]!, "The rail does not warn");
        Assert.True((bool)places["dotAmber"]!, "The rail icon's dot is not amber");
        Assert.True((bool)places["mainFits"]!, "The page scrolls sideways at " + width);
        return places;
    }

    private static void AssertQuiet(JsonObject places, string header)
    {
        Assert.Equal(header, (string?)places["now"]);
        Assert.False((bool)places["nowAmber"]!);
        Assert.DoesNotContain("listening", (string?)places["sub"]);
        Assert.Equal("", (string?)places["audio"]);
        Assert.Equal("", (string?)places["rail"]);
        Assert.False((bool)places["audioAmber"]!);
        Assert.False((bool)places["railUnused"]!);
        Assert.False((bool)places["dotAmber"]!);
    }
}

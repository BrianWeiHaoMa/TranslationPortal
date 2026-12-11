using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A cause Incoming and Listening share is said once, in Incoming's banner; a lack Incoming's banner does not list still
/// shows for Listening; and once the one banner is closed, Session's Incoming box and the header still say what
/// Listening lacks (G21, G25). Through the composed app and the shipped page.
/// </summary>
public sealed class IncomingAndListeningBannerPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    // Incoming and Listening on, then the call app ends.
    private static AppRig CallAppEnded()
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        var callApp = app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsksIncoming("on", 1)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        app.Edge.RemoveProcess(callApp);
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.NotNull(app.View["incoming"]!["listeningBlocked"]);
        return app;
    }

    [Fact]
    public void The_call_app_ending_with_Incoming_and_Listening_on_is_said_in_one_banner_and_still_named_once_it_is_closed()
    {
        using var app = CallAppEnded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Inspect(new { banners = new[] { "incoming-refusal" }, said = 1, paused = false })], Inspection);
        Assert.Contains("Example Call is not running.", page.TextOf("incoming-refusal-items"), StringComparison.Ordinal);

        var closed = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Inspect(new { close = "incoming-refusal" }),
            Inspect(new { banners = Array.Empty<string>(), said = 0, paused = true })], Inspection);
        Assert.Equal("Listening: call app not running", closed.TextOf("incoming-summary-activity"));
    }

    [Fact]
    public void A_lack_Incomings_banner_does_not_list_still_shows_for_Listening()
    {
        using var app = CallAppEnded();

        // Incoming's banner as it would stand for its headphones alone, beside Listening's call app.
        var view = app.View.DeepClone().AsObject();
        var setback = view["incoming"]!["setback"]!.AsObject();
        setback["items"] = new JsonArray(new JsonObject
        {
            ["lack"] = "headphones",
            ["missing"] = true,
            ["says"] = "Your headphones are missing.",
            ["remedy"] = "Connect them, or choose others on Audio.",
        });
        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString()),
            Inspect(new { banners = new[] { "incoming-refusal", "listening-missing" }, said = 1, paused = false })], Inspection);
        Assert.Contains("Example Call is not running.", page.TextOf("listening-missing-items"), StringComparison.Ordinal);
        Assert.DoesNotContain("headphones", page.TextOf("listening-missing-items"), StringComparison.OrdinalIgnoreCase);
    }

    // `banners`: the ids of the banners standing in #setbacks; `said`: how many of them say the call app is not running;
    // `paused`: whether the header's Listening paused line shows; `close`: the banner whose close button is clicked.
    private const string Inspection = """
        function inspectPage({ banners, said, paused, close }) {
          const fail = (message) => { throw new Error(message); };
          const visible = (node) => Boolean(node?.getClientRects().length);
          if (close) {
            document.getElementById(close).querySelector('.message-close').click();
            return;
          }
          const standing = [...document.querySelectorAll('#setbacks > *')].filter(visible);
          if (JSON.stringify(standing.map((each) => each.id)) !== JSON.stringify(banners)) fail('Banners: ' + standing.map((each) => each.id).join(', '));
          const saying = standing.filter((each) => each.innerText.includes('is not running')).length;
          if (saying !== said) fail(saying + ' banners say the call app is not running');
          if (visible(document.getElementById('listening-blocked-summary')) !== paused) fail('Listening paused is ' + (paused ? 'hidden' : 'shown'));
        }
        """;
}

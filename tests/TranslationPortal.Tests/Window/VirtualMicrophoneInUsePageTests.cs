using System.Text.RegularExpressions;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Whether a program records from the virtual microphone, on Audio's virtual-microphone section and the rail's foot:
/// "In use by …" whenever one does, "No app listening on CABLE Output" only while translating or in pass-through with
/// none, and nothing while it is unknown, while no program records outside translating, or without VB-CABLE; one line on the rail, never
/// overflowing it or the card.
/// </summary>
public sealed class VirtualMicrophoneInUsePageTests
{
    private const string LongName = "Conference Recorder Professional Edition for Simultaneous Interpretation";
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);

    [Fact]
    public void The_line_says_who_records_and_warns_of_nobody_only_while_translating()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        app.PageLoaded();
        app.Settle();

        // Unknown (Windows lists no sessions yet): nothing.
        AssertSays(app, "");

        // Read, and nobody records, while off: nothing to alarm an idle user.
        app.Edge.CableRecording!.Sessions = [new CaptureSession(50, false, false, null)];
        app.Advance(Poll);
        AssertSays(app, "");

        // Translating with nobody recording: the call hears nothing, and the line says so (INTENT A-93: "when the list is
        // known and empty while translating or in pass-through, the header, Session and the rail's dot say \"no app
        // listening on CABLE Output\"").
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        app.Settle();
        AssertSays(app, "No app listening on CABLE Output", unused: true);

        // Pass-through with nobody recording: the user's own voice reaches no call either.
        Assert.True((bool)app.PageAsks("pass-through", 4)["accepted"]!);
        app.Settle();
        AssertSays(app, "No app listening on CABLE Output", unused: true);
        Assert.True((bool)app.PageAsks("translating", 5)["accepted"]!);
        app.Settle();

        // Discord opens its microphone with nothing else changing: the next read names it.
        app.Edge.CableRecording.Sessions = [new CaptureSession(50, true, false, null)];
        app.Advance(Poll);
        AssertSays(app, "In use by Discord");

        // Off again: still said, since Discord still records.
        Assert.True((bool)app.PageAsks("off", 2)["accepted"]!);
        app.Settle();
        AssertSays(app, "In use by Discord");

        // Windows stops listing the sessions: unknown again, never "nobody".
        Assert.True((bool)app.PageAsks("translating", 3)["accepted"]!);
        app.Edge.CableRecording.Sessions = null;
        app.Advance(Poll);
        AssertSays(app, "");

        // While the virtual microphone is not working, or without VB-CABLE's recording endpoint, there is nothing to say,
        // though Discord still records from it.
        app.Edge.CableRecording.Sessions = [new CaptureSession(50, true, false, null)];
        app.Advance(Poll);
        AssertSays(app, "In use by Discord");
        app.Cable!.FailStream();
        app.Advance(Poll);
        Assert.False((bool)app.View["virtualMicrophone"]!["present"]!);
        Assert.Equal("Discord", (string?)app.View["virtualMicrophone"]!["recordingPrograms"]![0]);
        AssertSays(app, "");
        app.Edge.CableRecording.Remove();
        app.Settle();
        AssertSays(app, "");
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1080, 720, ThemeChoice.Light)]
    [InlineData(1080, 720, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void Several_long_names_stay_on_one_cut_short_rail_line_and_wrap_inside_the_card(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        app.Edge.AddProcess(60, 10, 100, @"C:\Apps\Recorder\recorder.exe", LongName);
        app.Edge.AddProcess(70, 10, 100, @"C:\Apps\obs\obs64.exe", "OBS Studio");
        app.Edge.CableRecording!.Sessions = [new(50, true, false, null), new(60, true, false, null), new(70, true, false, null), new(80, true, false, null)];
        app.PageLoaded();
        app.Advance(Poll);
        var says = $"In use by {LongName}, Discord, OBS Studio, {RecordingPrograms.Unnamed}";

        PageStep[] railFits = width < 1080 ? [] : [FitsWithoutClipping("#virtual-microphone-rail")];
        var page = RunAtCssViewport(width, height,
        [
            .. app.Sent.Select(Deliver),
            ReadStyle("#rail-microphone-use", "white-space"), ReadStyle("#rail-microphone-use", "text-overflow"),
            ReadStyle(".rail-foot > span:last-child", "height"), ReadStyle(".rail-foot > span:last-child", "line-height"),
            .. railFits, WithinViewport("rail-microphone-use"),
            Click("nav-audio-devices"), FitsWithoutClipping("#audio-virtual-mic-use"), Reveal("audio-virtual-mic-use"), WithinViewport("audio-virtual-mic-use"), NoHorizontalOverflow(),
        ]);

        Assert.Equal(says, page.TextOf("rail-microphone-use"));
        Assert.Equal(says, page.TextOf("audio-virtual-mic-use"));
        Assert.Matches("<button[^>]*id=\"virtual-microphone-rail\"[^>]*title=\"" + Regex.Escape(says) + "\"", page.Dom);
        Assert.Equal("nowrap", page.Styles["#rail-microphone-use white-space"]);
        Assert.Equal("ellipsis", page.Styles["#rail-microphone-use text-overflow"]);
        if (width >= 1080)
        {
            // The installed state and who records: two lines, never a third from wrapping.
            static double Pixels(string css) => double.Parse(css.Replace("px", ""), System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(Pixels(page.Styles[".rail-foot > span:last-child height"]) < 2.5 * Pixels(page.Styles[".rail-foot > span:last-child line-height"]),
                "The rail foot's words wrap: " + page.Styles[".rail-foot > span:last-child height"]);
        }
    }

    /// <summary>The rail's line and Audio's, as the shipped page draws them from the latest view.</summary>
    private static void AssertSays(AppRig app, string says, bool unused = false)
    {
        var page = Run([.. app.Sent.Select(Deliver)]);
        Assert.Equal(says, page.TextOf("rail-microphone-use"));
        Assert.Equal(says, page.TextOf("audio-virtual-mic-use"));
        Assert.Equal(says.Length == 0, page.IsHidden("rail-microphone-use"));
        Assert.Equal(unused, Regex.IsMatch(page.Dom, "class=\"call-app-status is-unused\" id=\"audio-virtual-mic-use\""));
        Assert.Equal(unused, Regex.IsMatch(page.Dom, "class=\"rail-microphone-use is-unused\""));
    }
}

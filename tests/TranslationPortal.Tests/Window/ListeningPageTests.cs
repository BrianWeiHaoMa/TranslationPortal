using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Listening UI and wire checks through <see cref="AppRig"/> and <see cref="HeadlessPage"/> (G18, G23, G25,
/// Composition Window): Incoming view toggle and <c>set-listening</c> intent, header Listening indicator across views,
/// missing-prerequisite banner, and Heard transcript rendering and clipboard copy.
/// </summary>
public sealed class ListeningPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    private static List<JsonObject> Intents(PageRun page) => page.Posted
        .Select(message => JsonNode.Parse(message)!.AsObject())
        .Where(message => (string?)message["type"] == WindowMessages.IntentType)
        .ToList();

    [Fact]
    public void Listening_toggle_saves_shows_missing_prerequisites_and_header_indicator_across_views()
    {
        using var folder = new ScratchFolder();
        using var app = new AppRig(storage: folder) { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.Settle();
        app.PageLoaded();

        // Off by default; header Listening indicator is hidden.
        var initial = Run([.. app.Sent.Select(Deliver), Click("nav-incoming")]);
        Assert.Equal("false", initial.FieldValues["listening"]);
        Assert.False(initial.IsDisabled("listening"));
        Assert.True(initial.IsHidden("listening-indicator"));
        Assert.True(initial.IsHidden("listening-missing"));

        // Toggle Listening on via the Incoming view -> sends set-listening and persists.
        var toggled = Run([.. app.Sent.Select(Deliver), Click("nav-incoming"), Click("listening")]);
        var intent = Assert.Single(Intents(toggled));
        Assert.Equal("set-listening", (string?)intent["name"]);
        Assert.Equal("true", (string?)intent["arguments"]!["value"]);
        app.PageSays(intent.ToJsonString());
        Assert.True(app.Settings.Current.Listening);

        // With no call app chosen, Listening is on and Incoming is off -> missing-prerequisite banner names what is missing.
        var blocked = Run([.. app.Sent.Select(Deliver), Click("nav-incoming")]);
        Assert.Equal("true", blocked.FieldValues["listening"]);
        Assert.True(blocked.IsHidden("listening-indicator"));
        Assert.False(blocked.IsHidden("listening-missing"));
        Assert.Contains("No call app is chosen.", blocked.TextOf("listening-missing-items"), StringComparison.Ordinal);

        // Choose a running call app and commit the run's first direction switch -> header shows Listening on every view!
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        Assert.True((bool)app.PageAsks("pass-through", id: 10)["accepted"]!);
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        Assert.True((bool)app.View["incoming"]!["listeningActive"]!);

        var onSession = Run([.. app.Sent.Select(Deliver)]);
        Assert.False(onSession.IsHidden("listening-indicator"));
        Assert.Equal("Listening", onSession.TextOf("listening-indicator"));
        Assert.True(onSession.IsHidden("listening-missing"));
        Assert.Contains("Listening", onSession.TextOf("incoming-summary-status"), StringComparison.Ordinal);

        var onProfiles = Run([.. app.Sent.Select(Deliver), Click("nav-profiles")]);
        Assert.False(onProfiles.IsHidden("listening-indicator"));
        Assert.Equal("Listening", onProfiles.TextOf("listening-indicator"));

        // Call app exits -> Listening stops, header indicator hides, missing-prerequisite banner reappears.
        app.Edge.RemoveProcess(discord);
        app.Settle();
        var afterExit = Run([.. app.Sent.Select(Deliver)]);
        Assert.True(afterExit.IsHidden("listening-indicator"));
        Assert.False(afterExit.IsHidden("listening-missing"));
        Assert.Contains("Discord is not running.", afterExit.TextOf("listening-missing-items"), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_entry_renders_recognized_text_only_and_copies_cleanly_to_clipboard()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.Settle();
        app.PageLoaded();

        Assert.True((bool)app.PageAsks("pass-through", id: 1)["accepted"]!);
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        app.Steps.EndRecognize("Has your sister found her keys?");
        app.Settle();

        var page = Run([.. app.Sent.Select(Deliver), Click("entry-1-copy")]);
        Assert.Equal("Has your sister found her keys?", page.TextOf("entry-1-recognized"));
        Assert.False(page.Has("entry-1-translated"));
        Assert.False(page.Has("entry-1-delay"));
        Assert.Equal("Heard", page.TextOf("entry-1-outcome"));
        Assert.Equal("Incoming\nRecognized: Has your sister found her keys?\nHeard", page.Clipboard.Single());
    }
}

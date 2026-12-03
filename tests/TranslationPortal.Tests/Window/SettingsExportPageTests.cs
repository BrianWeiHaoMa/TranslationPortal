using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The General view's Export control in the shipped page (G31): it asks the host to export, sending no path, and shows
/// what the host answers: the file written in a toast, why nothing was written in the card, or nothing after a cancel.
/// Through the composed app and headless Edge.
/// </summary>
public sealed partial class SettingsExportPageTests : IDisposable
{
    private const string General = "nav-general";
    private const string Button = "export-settings";
    private const string Feedback = "file-feedback";
    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    [Fact]
    public void The_export_control_asks_without_a_path_and_shows_the_file_written()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedPath = elsewhere.File("moved.tpsettings");

        var shown = Export(app, accepted: true);

        Assert.True(File.Exists(elsewhere.File("moved.tpsettings")));
        // "confirmations as short-lived toasts", "status inside the card it belongs to": the written file is confirmed in a
        // toast and leaves no line in the card.
        Assert.Equal(["Everything saved was exported to moved.tpsettings. It holds no cloud key."], ToastsShown(shown));
        Assert.True(shown.IsHidden(Feedback));
    }

    [Fact]
    public void The_export_control_shows_why_nothing_was_written()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedPath = elsewhere.File("refused.tpsettings");
        PageRun shown;
        using (elsewhere.DenyCreatingFiles())
        {
            shown = Export(app, accepted: false);
        }

        Assert.False(shown.IsHidden(Feedback));
        Assert.Contains("not exported", shown.TextOf(Feedback), StringComparison.OrdinalIgnoreCase);
        Assert.True(IsError(shown));
        Assert.Empty(ToastsShown(shown));
    }

    [Fact]
    public void A_cancelled_export_shows_nothing()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedPath = null;

        var shown = Export(app, accepted: true);

        Assert.True(shown.IsHidden(Feedback));
        Assert.Equal("", shown.TextOf("file-feedback-text"));
        Assert.Empty(ToastsShown(shown));
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere.Path));
    }

    // The page's click, the host's handling of the intent it posts, and the page shown the replies.
    private static PageRun Export(AppRig app, bool accepted)
    {
        app.Settle();
        var at = app.Sent.Count;
        PageStep[] click = [.. app.Sent.Select(Deliver), InstallPageTimers(), Click(General), Click(Button)];
        var asking = Run(click);
        Assert.True(asking.Has(Button));
        Assert.True(asking.IsDisabled(Button));
        var request = JsonNode.Parse(Assert.Single(asking.Posted, posted => posted.Contains("\"intent\"", StringComparison.Ordinal)))!.AsObject();
        Assert.Equal(SettingsFileIntents.ExportName, (string?)request["name"]);
        Assert.Empty(request["arguments"]!.AsObject());
        app.PageSays(request.ToJsonString());
        app.Settle();

        var replies = app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var answer = Assert.Single(replies, message => (string?)message["type"] == WindowMessages.AnswerType);
        Assert.Equal(accepted, (bool)answer["accepted"]!);
        var shown = Run([.. click, .. replies.Select(message => Deliver(message.ToJsonString()))]);
        Assert.False(shown.IsDisabled(Button));
        return shown;
    }

    private static bool IsError(PageRun run) => FeedbackTag().Match(run.Dom) is { Success: true } tag
        ? tag.Value.Contains("is-error", StringComparison.Ordinal)
        : throw new InvalidOperationException("The page has no export feedback.");

    [GeneratedRegex(@"<p[^>]*id=""file-feedback""[^>]*>")]
    private static partial Regex FeedbackTag();
}

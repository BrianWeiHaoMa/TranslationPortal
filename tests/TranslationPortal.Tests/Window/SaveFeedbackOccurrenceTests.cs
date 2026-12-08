using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class SaveFeedbackOccurrenceTests
{
    [Fact]
    public void A_fresh_refusal_changes_its_occurrence_while_an_unrelated_save_or_replay_keeps_it()
    {
        using var app = new AppRig();
        // Only a ready engine can be chosen from the page.
        app.Gemini.SetReady(true);
        app.PageLoaded();
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "light", 1)["accepted"]!);
        }
        var first = Refusal(app);
        PageStep[] closed = [.. app.Sent.Select(Deliver), PointerClick("#save-feedback .message-close")];
        var before = app.Sent.Count;

        app.PageChoosesEngine(EngineName.Gemini, 2);
        Assert.Equal(first, Refusal(app));
        var replayFrom = app.Sent.Count;
        app.PageLoaded();
        Assert.Equal(first, Refusal(app));

        PageStep[] stillClosed = [.. closed, Click("nav-profiles"), .. app.Sent.Skip(before).Select(Deliver)];
        var samePage = Run(stillClosed);
        // Confirmations are short-lived toasts that push nothing; the dismissed refusal stays dismissed beside one.
        Assert.Equal(["Engine choice saved."], Toasts(samePage));
        Assert.DoesNotContain("Engine choice saved", samePage.TextOf("save-feedback-text"), StringComparison.Ordinal);
        Assert.True(samePage.IsHidden("save-feedback"));
        var freshPage = Run([.. app.Sent.Skip(replayFrom).Select(Deliver)]);
        Assert.False(freshPage.IsHidden("save-feedback"));

        before = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "light", 3)["accepted"]!);
        }
        Assert.False(Run([.. stillClosed, .. app.Sent.Skip(before).Select(Deliver)]).IsHidden("save-feedback"));
        Assert.NotEqual(first, Refusal(app));
        ThemePage.Choose(app, "light", 4);
        Assert.Empty(Occurrences(app));
    }

    [Fact]
    public void A_confirmation_is_told_once_to_the_page_that_saved_and_a_reloaded_page_hears_only_standing_refusals()
    {
        using var app = new AppRig();
        // Only a ready engine can be chosen from the page.
        app.Gemini.SetReady(true);
        app.Local.SetReady(true);
        app.PageLoaded();
        var before = app.Sent.Count;
        app.PageChoosesEngine(EngineName.Gemini, 1);
        Assert.Equal("Engine choice saved.", (string?)Latest(app.Sent.Skip(before))["confirmation"]);

        var replayFrom = app.Sent.Count;
        app.PageLoaded();
        Assert.DoesNotContain(app.Sent.Skip(replayFrom), text => (string?)JsonNode.Parse(text)!["type"] == WindowMessages.SaveFeedbackType);
        Assert.Empty(Toasts(Run([.. app.Sent.Skip(replayFrom).Select(Deliver)])));

        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "light", 11)["accepted"]!);
        }
        before = app.Sent.Count;
        app.PageChoosesEngine(EngineName.Local, 12);
        var beside = Latest(app.Sent.Skip(before));
        Assert.Equal("Engine choice saved.", (string?)beside["confirmation"]);
        Assert.Contains("could not be saved", (string?)beside["text"], StringComparison.Ordinal);
        Assert.False((bool)beside["accepted"]!);

        replayFrom = app.Sent.Count;
        app.PageLoaded();
        var replayed = Latest(app.Sent.Skip(replayFrom));
        Assert.Null((string?)replayed["confirmation"]);
        Assert.Single(replayed["refusalOccurrences"]!.AsArray());
        var reloaded = Run([.. app.Sent.Skip(replayFrom).Select(Deliver)]);
        Assert.Empty(Toasts(reloaded));
        Assert.True(reloaded.IsShown("save-feedback"));
        Assert.DoesNotContain("Engine choice saved", reloaded.TextOf("save-feedback-text"), StringComparison.Ordinal);
    }

    private static JsonObject Latest(IEnumerable<string> sent) =>
        sent.Select(text => JsonNode.Parse(text)!.AsObject()).Last(message => (string?)message["type"] == WindowMessages.SaveFeedbackType);

    private static List<string> Toasts(PageRun page) =>
        [.. System.Text.RegularExpressions.Regex.Matches(page.Dom, "<p class=\"toast\"[^>]*>([^<]*)</p>").Select(match => System.Net.WebUtility.HtmlDecode(match.Groups[1].Value))];

    private static string Refusal(AppRig app) => Assert.Single(Occurrences(app))!.GetValue<string>();

    private static JsonArray Occurrences(AppRig app) =>
        Assert.IsType<JsonArray>(app.Sent.Select(text => JsonNode.Parse(text)!)
            .Last(message => (string?)message["type"] == WindowMessages.SaveFeedbackType)["refusalOccurrences"]);
}

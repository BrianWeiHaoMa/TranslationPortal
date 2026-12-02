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
        Assert.Contains("Engine choice saved", samePage.TextOf("save-feedback-text"), StringComparison.Ordinal);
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

    private static string Refusal(AppRig app) => Assert.Single(Occurrences(app))!.GetValue<string>();

    private static JsonArray Occurrences(AppRig app) =>
        Assert.IsType<JsonArray>(app.Sent.Select(text => JsonNode.Parse(text)!)
            .Last(message => (string?)message["type"] == WindowMessages.SaveFeedbackType)["refusalOccurrences"]);
}

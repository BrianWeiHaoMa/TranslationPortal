using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>The outgoing lag limit's control in the shipped page: None apart from every finite choice, saved only when Settings accepts it (G23, G27, State *Settings*).</summary>
public sealed class LagLimitPageTests
{
    [Fact]
    public void A_fresh_run_and_an_older_document_show_none_apart_from_the_finite_choices()
    {
        using var storage = new ScratchFolder();
        using (var fresh = new AppRig(storage: storage))
        {
            fresh.PageLoaded();
            var page = Run(Show(fresh), Click(Outgoing));
            Assert.Equal("none", page.SelectedValues[LagLimit]);
            Assert.False(page.IsDisabled(LagLimit));
            Assert.Equal(
                ["None", .. SettingsRules.OutgoingLagLimitChoicesMilliseconds.Select(choice => choice / 1000 + " seconds")],
                OptionTexts(page));
            Assert.Equal("2 seconds", OptionTexts(page)[1]);
            Assert.True(fresh.Settings.SetOpenMicPauseMilliseconds(333).IsSaved);
        }

        // A document written before the lag limit existed has no field for it.
        var path = storage.File(SettingsStore.FileName);
        var older = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(older.Remove("outgoingLagLimitMilliseconds"));
        File.WriteAllText(path, older.ToJsonString());

        using var reopened = new AppRig(storage: storage);
        reopened.PageLoaded();
        var shown = Run(Show(reopened), Click(Outgoing));
        Assert.Equal("none", shown.SelectedValues[LagLimit]);
        Assert.Equal("0.333", shown.FieldValues[Pause]);
    }

    [Fact]
    public void The_shortest_choice_and_none_read_back_after_navigation_reload_and_restart()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.PageLoaded();
            var edit = Run(Show(app), Click(Outgoing), ChooseOption(LagLimit, "2000"));
            // The page keeps showing the confirmed choice until a view confirms the new one.
            Assert.Equal("none", edit.SelectedValues[LagLimit]);
            Assert.Equal(1, SendIntents(app, edit));
            Assert.Equal(2000, app.Settings.Current.OutgoingLagLimitMilliseconds);
            Assert.Equal("2000", Run(Show(app), Click(Outgoing), Click("nav-session"), Click(Outgoing)).SelectedValues[LagLimit]);

            var viewsBeforeFailure = app.ViewsSent.Count;
            app.PageFails();
            app.PageLoaded();
            // The reloaded page is sent the state again; render that view, not one from before the failure.
            var views = app.ViewsSent;
            Assert.True(views.Count > viewsBeforeFailure);
            Assert.Equal("2000", Run(Deliver(views[^1].ToJsonString()), Click(Outgoing)).SelectedValues[LagLimit]);
        }

        using (var restarted = new AppRig(storage: storage))
        {
            restarted.PageLoaded();
            Assert.Equal("2000", Run(Show(restarted), Click(Outgoing)).SelectedValues[LagLimit]);
            Assert.Equal(1, SendIntents(restarted, Run(Show(restarted), Click(Outgoing), ChooseOption(LagLimit, "none"))));
            Assert.Null(restarted.Settings.Current.OutgoingLagLimitMilliseconds);
        }

        using var again = new AppRig(storage: storage);
        again.PageLoaded();
        Assert.Equal("none", Run(Show(again), Click(Outgoing)).SelectedValues[LagLimit]);
    }

    [Fact]
    public void A_saved_limit_the_list_does_not_offer_is_shown_as_it_is()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetOutgoingLagLimitMilliseconds(2500).IsSaved);
        app.Settle();
        app.PageLoaded();
        var page = Run(Show(app), Click(Outgoing));
        Assert.Equal("2500", page.SelectedValues[LagLimit]);
        Assert.Contains("2.5 seconds", OptionTexts(page));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"value":"0"}""")]
    [InlineData("""{"value":"1999"}""")]
    [InlineData("""{"value":"60001"}""")]
    [InlineData("""{"value":2000}""")]
    [InlineData("""{"value":"2.5"}""")]
    [InlineData("""{"value":"None"}""")]
    [InlineData("""{"value":""}""")]
    [InlineData("""{"value":"2000","extra":"1"}""")]
    public void Bad_lag_limits_are_refused_and_leave_the_file_view_and_choice_alone(string arguments)
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        Assert.True(app.Settings.SetOutgoingLagLimitMilliseconds(3000).IsSaved);
        app.Settle();
        app.PageLoaded();
        var path = storage.File(SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        var viewCount = app.ViewsSent.Count;

        app.PageSays($$"""{"type":"intent","id":1,"name":"set-outgoing-lag-limit","arguments":{{arguments}}}""");
        Assert.False((bool)Answer(app, 1)["accepted"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)Answer(app, 1)["reason"]));
        Assert.Equal(viewCount, app.ViewsSent.Count);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(3000, app.Settings.Current.OutgoingLagLimitMilliseconds);
        Assert.Equal(3000, (int)app.View["outgoingSettings"]!["lagLimitMilliseconds"]!);

        app.PageSays("""{"type":"intent","id":2,"name":"set-outgoing-lag-limit","arguments":{"value":"none"}}""");
        Assert.True((bool)Answer(app, 2)["accepted"]!, Answer(app, 2).ToJsonString());
        Assert.Null(app.Settings.Current.OutgoingLagLimitMilliseconds);
        Assert.Null(app.View["outgoingSettings"]!["lagLimitMilliseconds"]);
    }

    [Fact]
    public void The_control_fits_or_scrolls_into_view_at_the_minimum_window_size()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunAtSize(800, 560, Show(app), Click(Outgoing), Reveal(LagLimit), WithinViewport(LagLimit));
        Assert.Equal("none", page.SelectedValues[LagLimit]);
    }

    private static List<string> OptionTexts(PageRun page)
    {
        var select = Regex.Match(page.Dom, $"<select[^>]*id=\"{LagLimit}\"[^>]*>(.*?)</select>", RegexOptions.Singleline);
        Assert.True(select.Success);
        return Regex.Matches(select.Groups[1].Value, "<option[^>]*>(.*?)</option>").Select(option => option.Groups[1].Value).ToList();
    }
}

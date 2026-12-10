using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Profiles' Active profiles card and the header menu that mirrors it: which profile governs each direction, chosen one
/// direction at a time (G16), the switch on through a pick that makes one profile govern both.
/// </summary>
public sealed class ActiveProfilesCardPageTests
{
    private const string OpenProfiles = "nav-profiles";

    [Fact]
    public void With_the_switch_on_an_outgoing_pick_never_moves_incoming_and_the_same_profile_for_both_keeps_it_on()
    {
        using var app = new AppRig();
        var (a, b, c) = ThreeProfiles(app);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.PageLoaded();
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click(OpenProfiles)];

        var shown = RunAtCssViewport(1280, 800, [.. open, Inspect(new { Switch = true, Out = a, In = b, OutLabel = "Outgoing · you speak with" })], CardScript);
        Assert.False(shown.IsHidden("active-profiles-card"));
        Assert.Contains("Apex (JA → EN)", shown.TextOf("active-profile-outgoing"), StringComparison.Ordinal);
        Assert.Contains("Banter (EN → ZH)", shown.TextOf("active-profile-incoming"), StringComparison.Ordinal);

        // Outgoing set to the Incoming profile: one save, and the switch stays on.
        PageStep[] toB = [.. open, FocusId("active-profile-outgoing"), ChooseOption("active-profile-outgoing", b)];
        var picked = RunAtCssViewport(1280, 800, toB);
        var intent = JsonNode.Parse(Assert.Single(Intents(picked)))!;
        Assert.Equal("select-outgoing-profile", (string?)intent["name"]);
        Assert.Equal(b, (string?)intent["arguments"]!["id"]);
        app.PageSays(intent.ToJsonString());
        Assert.Null(app.Settings.Current.IncomingProfileId);
        PageStep[] heldOn = [.. toB, Deliver(app.View.ToJsonString()), Deliver("""{"type":"answer","id":1,"accepted":true}""")];
        RunAtCssViewport(1280, 800, [.. heldOn, Inspect(new { Switch = true, Out = b, In = b, Focus = "active-profile-outgoing" })], CardScript);

        // The next Outgoing pick leaves Incoming with Banter, on the page and in what is saved.
        var toC = RunAtCssViewport(1280, 800, [.. heldOn, ChooseOption("active-profile-outgoing", c)]);
        var second = JsonNode.Parse(Intents(toC).Last())!;
        Assert.Equal("select-outgoing-profile", (string?)second["name"]);
        second["id"] = 2;
        app.PageSays(second.ToJsonString());
        Assert.Equal(c, app.Settings.Current.SelectedProfileId);
        Assert.Equal(b, app.Settings.Current.IncomingProfileId);
        var after = RunAtCssViewport(1280, 800, [
            .. heldOn, ChooseOption("active-profile-outgoing", c), Deliver(app.View.ToJsonString()),
            Deliver("""{"type":"answer","id":2,"accepted":true}"""), Inspect(new { Switch = true, Out = c, In = b }),
        ], CardScript);
        Assert.Matches("Comms</span>.*Banter</span>", after.TextOf("profile-chip"));
    }

    [Fact]
    public void From_on_with_one_profile_for_both_each_pick_on_the_card_or_in_the_menu_moves_only_its_direction()
    {
        using var app = new AppRig();
        var (a, b, c) = ThreeProfiles(app);
        app.PageLoaded();
        var shared = app.View.ToJsonString();

        // Turning the switch on asks nothing and shows both directions with the one profile.
        var armed = RunAtCssViewport(1280, 800, [Deliver(shared), Click(OpenProfiles), Click("separate-incoming-toggle"),
            Inspect(new { Switch = true, Out = a, In = a })], CardScript);
        Assert.Empty(Intents(armed));

        var card = RunAtCssViewport(1280, 800, [Deliver(shared), Click(OpenProfiles), Click("separate-incoming-toggle"),
            ChooseOption("active-profile-outgoing", c)]);
        Assert.Equal("select-outgoing-profile", (string?)JsonNode.Parse(Assert.Single(Intents(card)))!["name"]);
        var menu = RunAtCssViewport(1280, 800, [Deliver(shared), Click("profile-chip"), Click("profile-menu-separate"),
            Click("profile-menu-item-2")]);
        var menuIntent = JsonNode.Parse(Assert.Single(Intents(menu)))!;
        Assert.Equal("select-outgoing-profile", (string?)menuIntent["name"]);
        Assert.False(menu.IsHidden("profile-menu"));
        app.PageSays(menuIntent.ToJsonString());
        Assert.Equal(c, app.Settings.Current.SelectedProfileId);
        Assert.Equal(a, app.Settings.Current.IncomingProfileId);

        var incomingPick = RunAtCssViewport(1280, 800, [Deliver(shared), Click(OpenProfiles), Click("separate-incoming-toggle"),
            ChooseOption("active-profile-incoming", b)]);
        var incomingIntent = JsonNode.Parse(Assert.Single(Intents(incomingPick)))!;
        Assert.Equal("select-incoming-profile", (string?)incomingIntent["name"]);
        Assert.Equal(b, (string?)incomingIntent["arguments"]!["id"]);
    }

    [Fact]
    public void A_pick_while_another_save_runs_waits_for_its_answer_and_a_refused_pick_shows_the_saved_profile_again()
    {
        using var app = new AppRig();
        var (a, b, c) = ThreeProfiles(app);
        app.PageLoaded();
        PageStep[] twoPicks = [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            ChooseOption("active-profile-outgoing", b), ChooseOption("active-profile-outgoing", c)];

        var waiting = RunAtCssViewport(1280, 800, twoPicks);
        Assert.Equal(b, (string?)JsonNode.Parse(Assert.Single(Intents(waiting)))!["arguments"]!["id"]);
        var sent = RunAtCssViewport(1280, 800, [.. twoPicks, Deliver("""{"type":"answer","id":1,"accepted":true}""")]);
        Assert.Equal([b, c], Intents(sent).Select(text => (string?)JsonNode.Parse(text)!["arguments"]!["id"]));

        RunAtCssViewport(1280, 800, [
            Deliver(app.View.ToJsonString()), Click(OpenProfiles), ChooseOption("active-profile-outgoing", c),
            Deliver("""{"type":"answer","id":1,"accepted":false,"reason":"The change was not saved."}"""),
            Inspect(new { Switch = false, Out = a, OutLabel = "Both directions" }),
        ], CardScript);
    }

    [Fact]
    public void Picks_waiting_for_a_save_keep_one_per_direction_and_a_switch_turned_off_meanwhile_is_respected()
    {
        using var app = new AppRig();
        var (a, b, c) = ThreeProfiles(app);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.PageLoaded();
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click(OpenProfiles)];

        var three = RunAtCssViewport(1280, 800, [.. open,
            ChooseOption("active-profile-outgoing", b), ChooseOption("active-profile-incoming", c), ChooseOption("active-profile-outgoing", c),
            Deliver("""{"type":"answer","id":1,"accepted":true}"""), Deliver("""{"type":"answer","id":2,"accepted":true}""")]);
        Assert.Equal(["select-outgoing-profile:" + b, "select-incoming-profile:" + c, "select-outgoing-profile:" + c],
            Intents(three).Select(text => JsonNode.Parse(text)!).Select(intent => (string?)intent["name"] + ":" + (string?)intent["arguments"]!["id"]));

        // The switch turned off while its clear is saving: an Outgoing pick made meanwhile then governs both.
        var cleared = RunAtCssViewport(1280, 800, [.. open, Click("separate-incoming-toggle"), ChooseOption("active-profile-outgoing", c),
            ChooseOption("active-profile-incoming", a), Deliver("""{"type":"answer","id":1,"accepted":true}""")]);
        Assert.Equal(["clear-incoming-profile", "select-profile"], Intents(cleared).Select(text => (string?)JsonNode.Parse(text)!["name"]));
    }

    [Fact]
    public void The_trays_same_as_outgoing_turns_the_switch_off_and_with_no_profile_governing_it_is_not_offered()
    {
        using var app = new AppRig();
        var (a, b, _) = ThreeProfiles(app);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.PageLoaded();
        var separate = app.View.ToJsonString();
        Assert.True(app.Settings.SelectIncomingProfile(null).IsSaved);
        app.Settle();
        RunAtCssViewport(1280, 800, [Deliver(separate), Click(OpenProfiles), Inspect(new { Switch = true }),
            Deliver(app.View.ToJsonString()), Inspect(new { Switch = false, Out = a, InHidden = true })], CardScript);

        Assert.True(app.Settings.DeleteProfile(a).IsSaved);
        app.Settle();
        var none = RunAtCssViewport(1280, 800, [Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("profile-chip"),
            Inspect(new { Switch = false, Out = "" })], CardScript);
        Assert.True(none.IsHidden("separate-profile-switch"));
        Assert.False(none.Has("profile-menu-separate"));
        Assert.False(none.IsHidden("active-profiles-card"));
    }

    [Fact]
    public void A_deleted_governing_profile_leaves_its_direction_reading_no_profile_and_the_one_for_both_turns_the_switch_off()
    {
        using var app = new AppRig();
        var (a, b, c) = ThreeProfiles(app);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.PageLoaded();
        var separate = app.View.ToJsonString();
        Assert.True(app.Settings.DeleteProfile(a).IsSaved);
        app.Settle();
        var outgoingGone = RunAtCssViewport(1280, 800, [Deliver(separate), Click(OpenProfiles), Deliver(app.View.ToJsonString()),
            Inspect(new { Switch = true, Out = "", In = b })], CardScript);
        Assert.Contains("No profile", outgoingGone.TextOf("active-profile-outgoing"), StringComparison.Ordinal);
        Assert.Matches("No profile</span>.*Banter</span>", outgoingGone.TextOf("profile-chip"));
        Assert.Null((string?)app.View["profiles"]!["selectedId"]);

        // Picking a new Outgoing leaves Incoming alone.
        var picked = RunAtCssViewport(1280, 800, [Deliver(app.View.ToJsonString()), Click(OpenProfiles), ChooseOption("active-profile-outgoing", c)]);
        app.PageSays(Assert.Single(Intents(picked)));
        Assert.Equal(c, app.Settings.Current.SelectedProfileId);
        Assert.Equal(b, app.Settings.Current.IncomingProfileId);

        // Held on with one profile for both, deleting it leaves neither with one and the switch off.
        using var second = new AppRig();
        var (d, _, _) = ThreeProfiles(second);
        second.PageLoaded();
        var shared = second.View.ToJsonString();
        Assert.True(second.Settings.DeleteProfile(d).IsSaved);
        second.Settle();
        var bothGone = RunAtCssViewport(1280, 800, [Deliver(shared), Click(OpenProfiles), Click("separate-incoming-toggle"),
            Deliver(second.View.ToJsonString()), Inspect(new { Switch = false, Out = "", OutLabel = "Both directions" })], CardScript);
        Assert.Equal("No profile selected", bothGone.TextOf("active-profile"));
        var next = RunAtCssViewport(1280, 800, [Deliver(second.View.ToJsonString()), Click(OpenProfiles),
            ChooseOption("active-profile-outgoing", second.Settings.Current.Profiles[0].Id)]);
        Assert.Equal("select-profile", (string?)JsonNode.Parse(Assert.Single(Intents(next)))!["name"]);
    }

    [Fact]
    public void A_reloaded_page_shows_the_saved_pair_with_the_switch_off_while_one_profile_governs_both()
    {
        using var app = new AppRig();
        var (a, b, _) = ThreeProfiles(app);
        app.PageLoaded();
        RunAtCssViewport(1280, 800, [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            Inspect(new { Switch = false, Out = a, OutLabel = "Both directions", InHidden = true })], CardScript);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.Settle();
        RunAtCssViewport(1280, 800, [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            Inspect(new { Switch = true, Out = a, In = b, OutLabel = "Outgoing · you speak with" })], CardScript);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Eight_long_profiles_with_the_switch_on_fit_the_card_and_the_menu_keeps_its_foot_in_reach_while_docked(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var ids = Enumerable.Range(1, 7)
            .Select(index => app.Settings.CreateProfile($"Profile {index} for the Tokyo partner support desk calls", Language.MandarinChinese, Language.English, "").ProfileId!)
            .Prepend(app.Settings.Current.SelectedProfileId!)
            .ToList();
        Assert.True(app.Settings.SelectIncomingProfile(ids[7]).IsSaved);
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        app.Hold();
        app.Steps.EndRecognize("テスト");
        app.Steps.EndTranslate("Docked live transcript");
        app.Steps.EndSynthesize();
        app.Settle();

        var run = RunAtCssViewport(width, height, [
            Deliver(app.View.ToJsonString()), Click(OpenProfiles), Deliver(app.EntriesSent.Last().ToJsonString()),
            NoHorizontalOverflow(), Inspect(new { Fit = true }),
            Click("profile-chip"), WithinViewport("profile-menu"), Inspect(new { Foot = true }),
        ], CardScript);
        Assert.False(run.IsHidden("live-transcript-dock"));
    }

    private static (string A, string B, string C) ThreeProfiles(AppRig app)
    {
        var a = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        var b = app.Settings.CreateProfile("Banter", Language.MandarinChinese, Language.English, "").ProfileId!;
        var c = app.Settings.CreateProfile("Comms", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(a).IsSaved);
        return (a, b, c);
    }

    private const string CardScript = """
        function inspectPage({ Switch, Out, In, OutLabel, InHidden, Focus, Fit, Foot }) {
          const byId = (id) => document.getElementById(id);
          const shown = (element) => element.getClientRects().length > 0 && !element.closest('[hidden]');
          if (Switch !== undefined && byId('separate-incoming-toggle').getAttribute('aria-checked') !== String(Switch))
            throw Error('Switch reads ' + byId('separate-incoming-toggle').getAttribute('aria-checked'));
          if (Out !== undefined && byId('active-profile-outgoing').value !== Out)
            throw Error('Outgoing picker reads ' + byId('active-profile-outgoing').value);
          if (In !== undefined && (!shown(byId('active-profile-incoming')) || byId('active-profile-incoming').value !== In))
            throw Error('Incoming picker reads ' + byId('active-profile-incoming').value);
          if (InHidden && shown(byId('active-profile-incoming'))) throw Error('The Incoming picker shows with one profile for both');
          if (OutLabel !== undefined && byId('active-profile-outgoing-label').textContent !== OutLabel)
            throw Error('Outgoing label reads ' + byId('active-profile-outgoing-label').textContent);
          if (Focus && document.activeElement.id !== Focus) throw Error('Focus on #' + document.activeElement.id);
          if (Fit) {
            const card = byId('active-profiles-card').getBoundingClientRect();
            for (const id of ['active-profile-outgoing', 'active-profile-incoming', 'separate-incoming-toggle']) {
              const box = byId(id).getBoundingClientRect();
              if (box.left < card.left - 0.5 || box.right > card.right + 0.5) throw Error('#' + id + ' leaves the card');
              const style = getComputedStyle(byId(id));
              if (id !== 'separate-incoming-toggle' && style.textOverflow !== 'ellipsis') throw Error('#' + id + ' cuts without an ellipsis');
            }
          }
          if (Foot) {
            const menu = byId('profile-menu');
            for (const id of ['profile-menu-edit', 'profile-menu-edit-incoming', 'profile-menu-manage']) {
              const box = byId(id).getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (box.bottom > innerHeight || !byId(id).contains(hit)) throw Error('#' + id + ' is not in reach');
            }
            const note = menu.querySelector('.profile-menu-foot .menu-note').getBoundingClientRect();
            if (note.bottom > menu.getBoundingClientRect().bottom + 0.5) throw Error('The memory note is cut off');
            const choices = menu.querySelector('.profile-menu-choices');
            if (choices.scrollHeight <= choices.clientHeight) throw Error('Eight profiles in two groups fit without scrolling');
          }
        }
        """;
}

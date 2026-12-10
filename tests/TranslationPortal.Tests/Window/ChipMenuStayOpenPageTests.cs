using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A menu item that picks a value keeps its menu open, so a second pick needs no reopening: the header's Profile and
/// Engine menus and Session's call-app menu take two picks in one opening by keys alone, focus staying inside the menu
/// through each pick, its save and the host's answer. An item whose save runs takes no second press, and a refused save
/// leaves the tick where it was with the reason on screen. Through the page's files in headless Edge, each intent
/// answered by the composed app and its replies delivered back.
/// </summary>
public sealed class ChipMenuStayOpenPageTests
{
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice Meet = new(@"C:\Apps\Meet\Meet.exe", "Meet", "Meet Inc.");

    [Fact]
    public void The_profile_menu_takes_two_picks_by_keys_in_one_opening_with_focus_inside_throughout()
    {
        using var app = new AppRig();
        var first = SaveProfile(app, "First");
        var second = SaveProfile(app, "Second");
        var third = SaveProfile(app, "Third");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        var hostId = 900L;

        PageStep[] steps = [
            .. app.Sent.Select(Deliver), PressKey("profile-chip", "Enter"), Inside("profile-menu", "profile-menu-item-1"),
            PressKey("profile-menu-item-1", "Enter"), Inside("profile-menu", "profile-menu-item-1"),
            // A second press while its save runs sends nothing.
            PressKey("profile-menu-item-1", "Enter"), Inside("profile-menu", "profile-menu-item-1"),
        ];
        var waiting = RunAtCssViewport(800, 580, steps, InsideInspection);
        Assert.Equal(second, (string?)JsonNode.Parse(Assert.Single(Intents(waiting)))!["arguments"]!["id"]);

        steps = [.. Answered(app, steps, ref hostId), Inside("profile-menu", null), Key("profile-menu", "ArrowDown", "profile-menu-item-2"),
            PressKey("profile-menu-item-2", "Enter"), Inside("profile-menu", "profile-menu-item-2")];
        steps = [.. Answered(app, steps, ref hostId), Inside("profile-menu", null)];
        var page = RunAtCssViewport(800, 580, steps, InsideInspection);

        Assert.Equal([second, third], Intents(page).Select(text => (string?)JsonNode.Parse(text)!["arguments"]!["id"]));
        Assert.False(page.IsHidden("profile-menu"));
        Assert.True(Ticked(page, "profile-menu-item-2"));
        Assert.False(Ticked(page, "profile-menu-item-1"));
    }

    [Fact]
    public void A_refused_profile_pick_leaves_the_tick_where_it_was_the_menu_open_and_the_reason_on_screen()
    {
        using var app = new AppRig();
        var first = SaveProfile(app, "First");
        SaveProfile(app, "Second");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        var hostId = 900L;

        PageStep[] steps = [.. app.Sent.Select(Deliver), PressKey("profile-chip", "Enter"), PressKey("profile-menu-item-1", "Enter")];
        using (app.DenyCreatingSettingsFiles())
        {
            steps = [.. Answered(app, steps, ref hostId, accepted: false), Inside("profile-menu", "profile-menu-item-1")];
        }

        var page = RunAtCssViewport(800, 580, steps, InsideInspection);
        Assert.False(page.IsHidden("profile-menu"));
        Assert.True(Ticked(page, "profile-menu-item-0"));
        Assert.False(Ticked(page, "profile-menu-item-1"));
        Assert.False(page.IsHidden("save-feedback"));
        Assert.Contains("not saved", page.TextOf("save-feedback"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_separate_switch_keeps_the_menu_open_turned_on_and_turned_off_with_focus_on_it()
    {
        using var app = new AppRig();
        var first = SaveProfile(app, "First");
        var second = SaveProfile(app, "Second");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(second).IsSaved);
        app.PageLoaded();
        var hostId = 900L;

        // Turned off: a saved clear, answered by the host.
        PageStep[] steps = [.. app.Sent.Select(Deliver), PressKey("profile-chip", "Enter"), Key("profile-menu", "ArrowDown", "profile-menu-separate"),
            PressKey("profile-menu-separate", " "), Inside("profile-menu", "profile-menu-separate")];
        steps = [.. Answered(app, steps, ref hostId), Inside("profile-menu", "profile-menu-separate"),
            // Turned on again: the page's own state, the Incoming choices shown under it.
            PressKey("profile-menu-separate", " "), Inside("profile-menu", "profile-menu-separate")];
        var page = RunAtCssViewport(800, 580, steps, InsideInspection);

        Assert.Equal("clear-incoming-profile", (string?)JsonNode.Parse(Assert.Single(Intents(page)))!["name"]);
        Assert.False(page.IsHidden("profile-menu"));
        Assert.Matches("id=\"profile-menu-separate\"[^>]*aria-checked=\"true\"", page.Dom);
        Assert.Contains("id=\"profile-menu-incoming-0\"", page.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void The_engine_menu_takes_two_choices_by_keys_in_one_opening_with_focus_inside_throughout()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.Local.SetReady(true);
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests-7Q2f"));
        app.Settle();
        var hostId = 900L;

        // Both engines ready on the page, so each is a choice and neither goes to Engines.
        var ready = WindowMessages.LocalModels(new LocalModelsState(true, true, 1024, null, null), removing: false);
        PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(ready), PressKey("engine-chip", "Enter"), Inside("engine-menu", "engine-menu-gemini"),
            PressKey("engine-menu-gemini", "Enter"), Inside("engine-menu", "engine-menu-gemini"),
            PressKey("engine-menu-gemini", "Enter"), Inside("engine-menu", "engine-menu-gemini")];
        Assert.Single(Intents(RunAtCssViewport(800, 580, steps, InsideInspection)));

        steps = [.. Answered(app, steps, ref hostId), Inside("engine-menu", "engine-menu-local"),
            PressKey("engine-menu-local", "Enter"), Inside("engine-menu", "engine-menu-local")];
        steps = [.. Answered(app, steps, ref hostId), Inside("engine-menu", null)];
        var page = RunAtCssViewport(800, 580, steps, InsideInspection);

        Assert.Equal(["gemini", "local"], Intents(page).Select(text => (string?)JsonNode.Parse(text)!["arguments"]!["engine"]));
        Assert.False(page.IsHidden("engine-menu"));
    }

    [Fact]
    public void The_call_app_menu_takes_two_choices_by_keys_in_one_opening_with_focus_inside_throughout()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        app.Edge.AddProcess(101, 0, 201, Meet.Path, Meet.ProductName, Meet.CompanyName);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        app.PageLoaded();
        var hostId = 900L;

        PageStep[] steps = [.. app.Sent.Select(Deliver), PressKey("incoming-summary-call-app", "Enter"), Inside("incoming-call-app-menu", "call-app-menu-1"),
            PressKey("call-app-menu-1", "Enter"), Inside("incoming-call-app-menu", "call-app-menu-1")];
        steps = [.. Answered(app, steps, ref hostId, width: 1280, height: 800), Inside("incoming-call-app-menu", "call-app-menu-0"),
            PressKey("call-app-menu-0", "Enter"), Inside("incoming-call-app-menu", "call-app-menu-0")];
        steps = [.. Answered(app, steps, ref hostId, width: 1280, height: 800), Inside("incoming-call-app-menu", null)];
        var page = RunAtCssViewport(1280, 800, steps, InsideInspection);

        Assert.Equal([Meet.Path, Discord.Path], Intents(page).Select(text => (string?)JsonNode.Parse(text)!["arguments"]!["path"]));
        Assert.False(page.IsHidden("incoming-call-app-menu"));
        Assert.True(Ticked(page, "call-app-menu-0"));
    }

    [Theory]
    [InlineData("incoming-summary-call-app", "call-app-menu-settings", "incoming-call-app-menu", "audio-devices-view")]
    [InlineData("profile-chip", "profile-menu-manage", "profile-menu", "profiles-view")]
    public void An_item_that_goes_somewhere_closes_its_menu(string chip, string item, string menu, string panel)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        SaveProfile(app, "Second");
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), PressKey(chip, "Enter"), PressKey(item, "Enter")]);

        Assert.True(page.IsHidden(menu));
        Assert.True(page.IsShown(panel));
        Assert.Empty(Intents(page));
    }

    // Runs the steps, answers the last intent they posted through the composed app, and returns them followed by the
    // host's replies, the answer carrying the page's own id.
    private static PageStep[] Answered(AppRig app, PageStep[] steps, ref long hostId, bool accepted = true, int width = 800, int height = 580)
    {
        var intent = JsonNode.Parse(Intents(RunAtCssViewport(width, height, steps, InsideInspection)).Last())!.AsObject();
        var pageId = (long)intent["id"]!;
        var at = app.Sent.Count;
        var id = hostId;
        intent["id"] = id;
        app.PageSays(intent.ToJsonString());
        app.Settle();
        var replies = app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var answer = Assert.Single(replies, message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
        Assert.Equal(accepted, (bool)answer["accepted"]!);
        answer["id"] = pageId;
        hostId++;
        return [.. steps, .. replies.Select(reply => Deliver(reply.ToJsonString()))];
    }

    private static string SaveProfile(AppRig app, string name)
    {
        var result = app.Settings.CreateProfile(name, Language.Japanese, Language.English, "");
        Assert.True(result.IsSaved);
        return result.ProfileId!;
    }

    private static bool Ticked(PageRun page, string id) =>
        Regex.IsMatch(page.Dom, $"<button(?=[^>]*id=\"{id}\")(?=[^>]*class=\"menu-item is-selected\")[^>]*>");

    private static PageStep Inside(string menu, string? focus) => Inspect(new { Menu = menu, Focus = focus });

    private static PageStep Key(string menu, string key, string focus) => Inspect(new { Menu = menu, Key = key, Focus = focus });

    private const string InsideInspection = """
        function inspectPage({ Menu, Key, Focus }) {
          const menu = document.getElementById(Menu);
          const inside = () => {
            if (menu.hidden) throw new Error(`#${Menu} closed`);
            const item = document.activeElement;
            if (!menu.contains(item) || !item.matches('button[role]:enabled')) throw new Error(`Focus left #${Menu} for #${item.id || item.tagName}`);
          };
          inside();
          if (Key) {
            document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: Key, bubbles: true, cancelable: true }));
            inside();
          }
          if (Focus && document.activeElement.id !== Focus) throw new Error(`Expected focus on #${Focus}, found #${document.activeElement.id}`);
        }
        """;
}

using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class ChipMenuPageTests
{
    [Fact]
    public void Moving_focus_out_of_the_page_closes_the_menu_without_taking_focus_back()
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunInFrame(800, 580, [Deliver(app.View.ToJsonString()), PressKey("engine-chip", "Enter"), Inspect(true)], """
            function inspectPage() {
              const menu = document.getElementById('engine-menu');
              if (!menu.contains(document.activeElement)) throw Error('Focus never entered Engine');
              const frame = document.createElement('iframe');
              document.body.append(frame);
              const outside = frame.contentDocument.createElement('button');
              frame.contentDocument.body.append(outside);
              outside.focus();
              if (!menu.hidden || document.activeElement !== frame || frame.contentDocument.activeElement !== outside)
                throw Error('Leaving the page did not dismiss Engine and keep outside focus');
            }
            """);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Engine_menu_retains_focus_during_download_or_moves_to_an_enabled_item_on_completion(bool completed)
    {
        using var app = new AppRig();
        app.PageLoaded();
        const long total = 4 * 1024 * 1024;
        var downloading = new LocalModelsState(false, true, total, total / 4, null);
        var update = completed ? new LocalModelsState(true, true, total, null, null) : downloading with { ArrivedBytes = total / 2 };

        var page = RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), Deliver(WindowMessages.LocalModels(downloading, removing: false)),
            PressKey("engine-chip", "Enter"), Inspect(new { Focus = "engine-menu-local", Menu = "engine-menu", Hold = true }),
            Deliver(WindowMessages.LocalModels(update, removing: false)),
            Inspect(new { Focus = completed ? null : "engine-menu-local", Menu = "engine-menu", StillHeld = !completed }),
        ], MenuFocusInspection);

        Assert.Equal(completed, page.IsDisabled("engine-menu-local"));
        Assert.Contains("<p class=\"menu-note\">Applies from the next utterance and clears conversation memory.</p>", page.Dom, StringComparison.Ordinal);
        Assert.Contains(completed ? "Downloaded" : "2.0 MB of 4.0 MB", page.TextOf("local-model-status"), StringComparison.Ordinal);
        // The row keeps its kind in the tag and rewords its cause in place as the download moves.
        Assert.Contains(">Local</span>", page.TextOf("engine-menu-local"), StringComparison.Ordinal);
        if (completed)
        {
            Assert.DoesNotContain("menu-cause", page.TextOf("engine-menu-local"), StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("<span class=\"menu-cause\">50%</span>", page.TextOf("engine-menu-local"), StringComparison.Ordinal);
        }

        Assert.Empty(Intents(page));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Profile_menu_keeps_the_same_profile_after_rows_move_or_falls_back_when_it_becomes_selected(bool selected)
    {
        using var app = new AppRig();
        var first = SaveProfile(app, "First");
        var second = SaveProfile(app, "Second");
        SaveProfile(app, "Third");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        var before = app.View.ToJsonString();
        if (selected)
        {
            Assert.True(app.Settings.SelectProfile(second).IsSaved);
        }
        else
        {
            Assert.True(app.Settings.DeleteProfile(first).IsSaved);
        }
        app.Settle();

        var page = RunAtCssViewport(800, 580, [
            Deliver(before), PressKey("profile-chip", "Enter"), Inspect(new { Focus = "profile-menu-item-1", Menu = "profile-menu" }),
            Deliver(app.View.ToJsonString()),
            Inspect(new { Focus = selected ? null : "profile-menu-item-0", Menu = "profile-menu" }),
        ], MenuFocusInspection);

        var secondRow = selected ? "profile-menu-item-1" : "profile-menu-item-0";
        Assert.Contains("Second", page.TextOf(secondRow), StringComparison.Ordinal);
        Assert.Contains(">JA → EN</span>", page.TextOf(secondRow), StringComparison.Ordinal);
        Assert.DoesNotContain("⇄", page.TextOf(secondRow), StringComparison.Ordinal);
        Assert.Contains("<p class=\"menu-note\">Changing active profiles applies from the next utterance and clears conversation memory.</p>", page.Dom, StringComparison.Ordinal);
        Assert.Equal(selected, page.IsDisabled(secondRow));
        Assert.Empty(Intents(page));
    }

    [Theory]
    [InlineData("engine", "engine-menu-local", "engine-menu-gemini")]
    [InlineData("profile", "profile-menu-item-1", "profile-menu-edit")]
    public void Chip_menu_Home_End_and_arrows_move_focus_and_Tab_or_focus_leaving_keeps_the_new_focus(
        string chip, string first, string beforeLast)
    {
        using var app = new AppRig();
        var firstProfile = SaveProfile(app, "First");
        SaveProfile(app, "Second");
        Assert.True(app.Settings.SelectProfile(firstProfile).IsSaved);
        app.PageLoaded();

        var menu = $"{chip}-menu";
        var last = $"{menu}-manage";
        var tabTarget = chip == "engine" ? "profile-chip" : "engine-chip";
        var page = RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), PressKey($"{chip}-chip", "Enter"), Inspect(new { Focus = first, Menu = menu }),
            MenuKey(menu, "End", last), MenuKey(menu, "ArrowUp", beforeLast), MenuKey(menu, "Home", first),
            MenuKey(menu, "ArrowDown", chip == "profile" ? "profile-menu-separate" : beforeLast),
            Inspect(new { Menu = menu, MoveFocusTo = "nav-session", Focus = "nav-session" }),
            PressKey($"{chip}-chip", "Enter"),
            Inspect(new { Menu = menu, TabTo = tabTarget, Shift = chip == "profile", Focus = tabTarget }),
        ], MenuFocusInspection);

        Assert.True(page.IsHidden(menu));
        Assert.Equal(tabTarget, page.FocusedId);
        if (chip == "profile")
        {
            Assert.Matches("id=\"profile-menu-separate\"[^>]*role=\"menuitemcheckbox\"", page.Dom);
        }
        Assert.Empty(Intents(page));
    }

    [Theory]
    [InlineData("engine", "engine-menu-gemini", "choose-engine", "engine")]
    [InlineData("profile", "profile-menu-item-1", "select-profile", "id")]
    [InlineData("profile", "profile-menu-separate", "clear-incoming-profile", null)]
    public void An_in_place_keyboard_selection_posts_its_intent_and_keeps_the_menu_open_with_focus_on_the_item(
        string chip, string item, string intentName, string? argument)
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.Local.SetReady(true);
        var first = SaveProfile(app, "First");
        var second = SaveProfile(app, "Second");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        if (argument is null)
        {
            Assert.True(app.Settings.SelectIncomingProfile(second).IsSaved);
        }
        app.PageLoaded();
        if (chip == "engine")
        {
            app.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests-7Q2f"));
        }
        app.Settle();

        var menu = $"{chip}-menu";
        var page = RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), PressKey($"{chip}-chip", "Enter"),
            // The ready local engine in effect is not offered again, so the menu opens on Gemini.
            argument is not null ? Inspect(new { Focus = item, Menu = menu }) : MenuKey(menu, "ArrowDown", item),
            PressKey(item, argument is null ? " " : "Enter"),
        ], MenuFocusInspection);

        // A pick keeps its menu open for another; the item waits, still focused, while its save runs.
        Assert.False(page.IsHidden(menu));
        Assert.Equal(item, page.FocusedId);
        Assert.Matches($"id=\"{item}\"[^>]*aria-disabled=\"true\"|aria-disabled=\"true\"[^>]*id=\"{item}\"", page.Dom);
        Assert.False(page.IsDisabled(item));
        Assert.True(page.IsShown("session-view"));
        var intent = JsonNode.Parse(Assert.Single(Intents(page)))!;
        Assert.Equal(intentName, (string?)intent["name"]);
        if (argument is not null)
        {
            Assert.Equal(chip == "engine" ? "gemini" : second, (string?)intent["arguments"]![argument]);
        }
    }

    [Theory]
    // An unready engine leads to what readies it in Engines; here nothing of its own is offered, so to its row.
    [InlineData("engine", "engine-menu-local", "Home", "engines-view", "local-engine-row")]
    [InlineData("engine", "engine-menu-manage", "End", "engines-view", "engines-view")]
    [InlineData("profile", "profile-menu-manage", "End", "profiles-view", "profiles-view")]
    [InlineData("profile", "profile-menu-edit", "ArrowUp", "profile-editor", "profile-name")]
    public void A_navigating_keyboard_action_focuses_the_destination_panel_or_editor_field(
        string chip, string item, string key, string panel, string focus)
    {
        using var app = new AppRig();
        var first = SaveProfile(app, "First");
        SaveProfile(app, "Second");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();

        var menu = $"{chip}-menu";
        var page = RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), PressKey($"{chip}-chip", "Enter"),
            .. (key == "ArrowUp" ? new[] { MenuKey(menu, "End", "profile-menu-manage") } : []),
            MenuKey(menu, key, item), PressKey(item, "Enter"),
        ], MenuFocusInspection);

        Assert.True(page.IsHidden(menu));
        Assert.True(page.IsShown(panel));
        Assert.Equal(focus, page.FocusedId);
        if (item == "profile-menu-edit")
        {
            // Over the current view: Session stays current.
            Assert.False(page.IsHidden("profile-editor"));
            Assert.True(page.IsHidden("profiles-view"));
        }
        Assert.Empty(Intents(page));
    }

    [Theory]
    [InlineData("engine", "engine-menu-gemini")]
    [InlineData("profile", "profile-menu-item-1")]
    public void A_translation_leaves_a_menu_clear_of_its_text_open_with_focus_and_the_text_shown_at_acknowledgment(string chip, string item)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        SaveProfile(app, "Second");
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        app.Hold();
        app.Steps.EndRecognize("Test speech");
        app.Steps.EndTranslate("Test translation");
        app.Steps.EndSynthesize();
        app.Settle();

        var entry = app.Entry(1);
        var menu = $"{chip}-menu";
        // The transcript fills from the top, so on Session the menu lies over the new row; docked below Hotkeys it is clear.
        var page = RunAtCssViewport(800, 580, [
            Deliver(app.View.ToJsonString()), Click("nav-hotkeys"),
            PressKey($"{chip}-chip", "Enter"), Inspect(new { Focus = item, Menu = menu }),
            Inspect(new { Menu = menu, OpenAtAcknowledgment = item }), Deliver(entry.ToJsonString()),
        ], MenuFocusInspection);

        var ack = page.AcknowledgmentIndex(1, (int)entry["revision"]!);
        Assert.Contains("Test translation", page.ShownWhenPosted[ack], StringComparison.Ordinal);
        Assert.True(page.TranslationVisibleWhenPosted[ack]);
        Assert.False(page.IsHidden(menu));
        Assert.Equal(item, page.FocusedId);
    }

    private static string SaveProfile(AppRig app, string name)
    {
        var result = app.Settings.CreateProfile(name, Language.Japanese, Language.English, "");
        Assert.True(result.IsSaved);
        return result.ProfileId!;
    }

    private static PageStep MenuKey(string menu, string key, string focus) => Inspect(new { Menu = menu, Key = key, Focus = focus });

    private const string MenuFocusInspection = """
        let pressedItem;
        function inspectPage({ Menu, Key, Focus, MoveFocusTo, TabTo, Shift, OpenAtAcknowledgment, Hold, StillHeld }) {
          const menu = document.getElementById(Menu);
          function checkFocus(expected) {
            if (document.activeElement.id !== expected) {
              throw new Error(`Expected focus on #${expected}, found #${document.activeElement.id || document.activeElement.tagName}`);
            }
          }
          function checkMenuItemFocus() {
            const item = document.activeElement;
            if (menu.hidden || !menu.contains(item) || !item.matches('button[role]:enabled')) {
              throw new Error(`Expected an enabled item focused in #${Menu}, found #${item.id || item.tagName}`);
            }
          }
          if (OpenAtAcknowledgment) {
            const webview = window.chrome.webview;
            const post = webview.postMessage.bind(webview);
            webview.postMessage = message => {
              if (message.type === 'acknowledged') {
                if (menu.hidden) throw new Error(`#${Menu} closed though it covers none of the text`);
                checkFocus(OpenAtAcknowledgment);
              }
              post(message);
            };
            return;
          }
          checkMenuItemFocus();
          if (Hold) pressedItem = document.activeElement;
          if (StillHeld && document.activeElement !== pressedItem)
            throw Error('Download progress replaced the button before the held key could activate it');
          if (MoveFocusTo) {
            document.getElementById(MoveFocusTo).focus();
            if (!menu.hidden) throw new Error(`#${Menu} stayed open when focus left it`);
          } else if (TabTo) {
            const tab = new KeyboardEvent('keydown', { key: 'Tab', shiftKey: Shift, bubbles: true, cancelable: true });
            // Synthetic Tab has no default action. Observe dismissal before continuing the browser's traversal.
            if (!document.activeElement.dispatchEvent(tab) || !menu.hidden ||
                document.activeElement.getAttribute('aria-controls') !== Menu) throw Error('Tab did not leave from the chip');
            document.getElementById(TabTo).focus();
          } else if (Key) {
            document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: Key, bubbles: true, cancelable: true }));
            checkMenuItemFocus();
          }
          if (Focus) checkFocus(Focus);
        }
        """;
}

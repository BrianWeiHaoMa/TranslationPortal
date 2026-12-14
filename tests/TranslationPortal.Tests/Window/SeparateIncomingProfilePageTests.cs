using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A separate Incoming profile seen and changed from the header's Profile chip and its menu, and ended from Profiles' one
/// control (G16, G24).
/// </summary>
public sealed class SeparateIncomingProfilePageTests
{
    private const string LongOutgoing = "Outgoing support desk for Tokyo customers";
    private const string LongIncoming = "Incoming escalations from Shanghai partner";

    public static TheoryData<int, int, string, string, Language> ChipCases()
    {
        TheoryData<int, int, string, string, Language> cases = new();
        foreach (var (width, height) in new[] { (800, 580), (1280, 800) })
        {
            cases.Add(width, height, LongOutgoing, LongIncoming, Language.MandarinChinese);
            cases.Add(width, height, "Apex", "Chat", Language.MandarinChinese);
            cases.Add(width, height, "Ranked squad", "Casual squad", Language.Japanese);
            cases.Add(width, height, "東京の取引先サポート", "محادثات مع الفريق في القاهرة", Language.MandarinChinese);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(ChipCases))]
    public void The_chip_shows_both_names_by_direction_without_moving_the_header(
        int width, int height, string outgoingName, string incomingName, Language incomingUserLanguage)
    {
        using var app = new AppRig();
        var outgoing = app.Settings.CreateProfile(outgoingName, Language.Japanese, Language.English, "").ProfileId!;
        var incoming = app.Settings.CreateProfile(incomingName, incomingUserLanguage, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(outgoing).IsSaved);
        app.PageLoaded();
        var shared = app.View.ToJsonString();
        Assert.True(app.Settings.SelectIncomingProfile(incoming).IsSaved);
        app.Settle();
        var separate = app.View.ToJsonString();
        Assert.True(app.Settings.SelectIncomingProfile(null).IsSaved);
        app.Settle();

        RunAtCssViewport(width, height, [
            Deliver(shared), Inspect(new { Separate = false }),
            Deliver(separate), Inspect(new { Separate = true }),
            Deliver(app.View.ToJsonString()), Inspect(new { Separate = false }),
        ], ProfileNameStartsScript + $$"""
            let geometry;
            function languagePairsProblem(expected) {
              const chip = document.getElementById('profile-chip').getBoundingClientRect();
              const pairs = [...document.querySelectorAll('#active-profile .direction-pair')];
              if (pairs.map(pair => pair.textContent).join('|') !== expected) return 'Wrong pairs on the chip: ' + pairs.map(pair => pair.textContent);
              for (const pair of pairs) {
                const box = pair.getBoundingClientRect();
                if (!pair.getClientRects().length || pair.scrollWidth > pair.clientWidth || box.left < chip.left - 0.5 || box.right > chip.right + 0.5)
                  return '"' + pair.textContent + '" is not whole on the chip';
                if (pair.parentElement.querySelector('.direction-name').getClientRects().length) return 'A name shows beside its pair';
              }
              return '';
            }
            function inspectPage({ Separate }) {
              const header = document.querySelector('.status');
              const chip = document.getElementById('profile-chip');
              const chipBox = chip.getBoundingClientRect();
              // The chip sizes to its names, so only its width may change; it starts where it did and moves nothing else.
              const boxes = [...[header, ...header.querySelectorAll('.status-group')]
                .map(element => { const r = element.getBoundingClientRect(); return [r.x, r.y, r.width, r.height].join(','); }),
                [chipBox.x, chipBox.y, chipBox.height].join(',')].join(' | ');
              if (geometry && geometry !== boxes) throw Error('Header moved from ' + geometry + ' to ' + boxes);
              geometry = boxes;
              const headerBox = header.getBoundingClientRect();
              const room = headerBox.right - parseFloat(getComputedStyle(header).paddingRight) - chipBox.left;
              const profileWidth = parseFloat(getComputedStyle(header).getPropertyValue('--profile-width'));
              if (chipBox.width < Math.min(profileWidth, room) - 0.5 || chipBox.width > 400.5 || chipBox.right > headerBox.right + 0.5)
                throw Error('Chip is ' + chipBox.width + ' px wide, outside --profile-width to 400 px or the header');
              const active = document.getElementById('active-profile');
              const pair = document.getElementById('active-profile-pair');
              if (!Separate) {
                if (active.textContent !== {{Js(outgoingName)}} || active.title !== active.textContent || pair.hidden
                    || pair.textContent !== 'JA → EN' || chip.hasAttribute('aria-label'))
                  throw Error('One profile for both no longer reads as before: ' + chip.textContent);
                return;
              }
              // Below 1080 px each direction's language pair stands in its name's place, whole: two names there were
              // each cut to a letter.
              const problem = innerWidth < 1080 ? languagePairsProblem({{Js("JA → EN|EN → " + incomingUserLanguage.Name().ToUpperInvariant())}}) : profileNameStartsProblem();
              if (problem) throw Error(problem);
              const names = [...active.querySelectorAll('.direction-name')].map(name => name.textContent);
              if (names.join('|') !== {{Js(outgoingName + "|" + incomingName)}}) throw Error('Wrong names on the chip: ' + names);
              for (const words of [chip.title, chip.getAttribute('aria-label')]) {
                if (!words || !words.includes('Outgoing: ' + {{Js(outgoingName)}}) || !words.includes('Incoming: ' + {{Js(incomingName)}}))
                  throw Error('Tooltip or accessible name lacks both full names by direction: ' + words);
              }
              if (document.getElementById('profile-status-label').textContent !== 'Profiles') throw Error('Label does not say Profiles');
            }
            """);
    }

    [Theory]
    [InlineData("profile-menu-incoming-2", "select-incoming-profile")]
    [InlineData("profile-menu-item-2", "select-outgoing-profile")]
    public void The_menu_marks_both_directions_and_each_choice_sends_its_own_intent(string item, string intentName)
    {
        using var app = new AppRig();
        var a = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        var b = app.Settings.CreateProfile("Banter", Language.MandarinChinese, Language.English, "").ProfileId!;
        var c = app.Settings.CreateProfile("Comms", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(a).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.PageLoaded();
        var before = app.View.ToJsonString();

        var page = RunAtCssViewport(800, 580, [
            Deliver(before), Click("nav-engines"), PressKey("profile-chip", "Enter"),
            Inspect(new { Outgoing = 0, Incoming = 1 }), PressKey(item, "Enter"),
        ], MenuMarksScript);

        // A pick keeps the menu open for the other direction's, focus on the item while its save runs.
        Assert.False(page.IsHidden("profile-menu"));
        Assert.True(page.IsShown("engines-view"));
        Assert.Equal(item, page.FocusedId);
        var intent = JsonNode.Parse(Assert.Single(Intents(page)))!;
        Assert.Equal(intentName, (string?)intent["name"]);
        Assert.Equal(c, (string?)intent["arguments"]!["id"]);
        Assert.Single(intent["arguments"]!.AsObject());

        app.PageSays(intent.ToJsonString());
        var incomingChoice = intentName == "select-incoming-profile";
        Assert.Equal(incomingChoice ? a : c, app.Settings.Current.SelectedProfileId);
        Assert.Equal(incomingChoice ? c : b, app.Settings.Current.IncomingProfileId);
        var after = RunAtCssViewport(800, 580, [
            Deliver(before), Click("nav-engines"), Deliver(app.View.ToJsonString()), PressKey("profile-chip", "Enter"),
            Inspect(new { Outgoing = incomingChoice ? 0 : 2, Incoming = incomingChoice ? 2 : 1 }),
        ], MenuMarksScript);
        Assert.Matches(incomingChoice ? "Apex</span>.*Comms</span>" : "Comms</span>.*Banter</span>", after.TextOf("profile-chip"));
        Assert.True(after.IsShown("engines-view"));
    }

    [Fact]
    public void Turning_the_switch_on_from_the_menu_stays_in_place_and_offers_the_Incoming_choices_at_once()
    {
        using var app = new AppRig();
        var a = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        app.Settings.CreateProfile("Banter", Language.MandarinChinese, Language.English, "Saved context");
        var c = app.Settings.CreateProfile("Comms", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(a).IsSaved);
        app.PageLoaded();
        PageStep[] choosing = [
            Deliver(app.View.ToJsonString()), Click("nav-profiles"), Click("edit-profile-1"), TypeIn("profile-context", "Draft for tomorrow"),
            PressKey("profile-chip", "Enter"), MenuKey("ArrowDown", "profile-menu-item-2"), MenuKey("ArrowDown", "profile-menu-separate"),
            PressKey("profile-menu-separate", " "),
            Inspect(new { Focus = "profile-menu-separate", Outgoing = 0, Incoming = 0 }),
            MenuKey("ArrowDown", "profile-menu-incoming-1"), MenuKey("End", "profile-menu-manage"),
            MenuKey("ArrowUp", "profile-menu-edit"), MenuKey("ArrowUp", "profile-menu-incoming-2"),
            PressKey("profile-menu-incoming-2", "Enter"),
        ];

        var page = RunAtCssViewport(800, 580, choosing, MenuMarksScript);
        var intent = JsonNode.Parse(Assert.Single(Intents(page)))!;
        Assert.Equal("select-incoming-profile", (string?)intent["name"]);
        Assert.Null(app.Settings.Current.IncomingProfileId);

        // The editor the user left open keeps its draft once the host answers the selection.
        app.PageSays(intent.ToJsonString());
        Assert.Equal(c, app.Settings.Current.IncomingProfileId);
        var answered = RunAtCssViewport(800, 580, [
            .. choosing, Deliver(app.View.ToJsonString()), Deliver("""{"type":"answer","id":1,"accepted":true}"""),
            Inspect(new { Draft = "Draft for tomorrow" }),
        ], MenuMarksScript);
        Assert.True(answered.IsShown("profiles-view"));
        Assert.False(answered.IsHidden("profile-editor"));
        Assert.Equal("Edit profile", answered.TextOf("profile-editor-title"));
    }

    [Fact]
    public void Turning_the_switch_on_sends_nothing_until_a_profile_is_picked_and_off_sends_one_clear()
    {
        using var app = new AppRig();
        var a = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        var b = app.Settings.CreateProfile("Banter", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(a).IsSaved);
        app.PageLoaded();
        var shared = app.View.ToJsonString();

        var armed = RunAtCssViewport(800, 580, [Deliver(shared), Click("profile-chip"), Click("profile-menu-separate")]);
        Assert.Empty(Intents(armed));
        Assert.False(armed.IsHidden("profile-menu"));
        Assert.True(armed.IsShown("session-view"));
        Assert.Contains("id=\"profile-menu-separate\" role=\"menuitemcheckbox\" aria-checked=\"true\"", armed.Dom, StringComparison.Ordinal);
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"true\"", armed.Dom, StringComparison.Ordinal);
        Assert.Equal("Apex", armed.TextOf("active-profile"));

        var disarmed = RunAtCssViewport(800, 580, [
            Deliver(shared), Click("profile-chip"), Click("profile-menu-separate"), Click("profile-menu-separate")]);
        Assert.Empty(Intents(disarmed));
        Assert.Contains("id=\"profile-menu-separate\" role=\"menuitemcheckbox\" aria-checked=\"false\"", disarmed.Dom, StringComparison.Ordinal);
        Assert.False(disarmed.Has("profile-menu-incoming-1"));

        // Off with the outgoing profile deleted: one profile left, still the Incoming one, and the switch ends it.
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        Assert.True(app.Settings.DeleteProfile(a).IsSaved);
        app.Settle();
        var oneLeft = RunAtCssViewport(800, 580, [Deliver(app.View.ToJsonString()), Click("profile-chip"), Click("profile-menu-separate")]);
        Assert.Equal("clear-incoming-profile", (string?)JsonNode.Parse(Assert.Single(Intents(oneLeft)))!["name"]);
        Assert.False(oneLeft.IsHidden("profile-menu"));
        Assert.Matches("No profile</span>.*Banter</span>", oneLeft.TextOf("profile-chip"));
    }

    [Fact]
    public void Twelve_profiles_in_both_groups_keep_the_menu_inside_the_window_and_clear_of_the_rail()
    {
        using var app = new AppRig();
        var ids = Enumerable.Range(1, 12)
            .Select(index => app.Settings.CreateProfile($"Profile number {index} with a longer name", Language.Japanese, Language.English, "").ProfileId!)
            .ToList();
        Assert.True(app.Settings.SelectProfile(ids[0]).IsSaved);
        app.PageLoaded();
        var shared = app.View.ToJsonString();
        Assert.True(app.Settings.SelectIncomingProfile(ids[1]).IsSaved);
        app.Settle();

        RunAtCssViewport(800, 580, [
            Deliver(shared), Click("profile-chip"), Click("profile-menu-separate"), Inspect(new { FirstIncomingShown = true }),
        ], MenuMarksScript);
        RunAtCssViewport(800, 580, [
            Deliver(app.View.ToJsonString()), PressKey("profile-chip", "Enter"), WithinViewport("profile-menu"),
            MenuKey("End", "profile-menu-manage"), Reveal("profile-menu-incoming-11"), Inspect(new { ClearOfRail = true }),
        ], MenuMarksScript);
    }

    [Fact]
    public void Profiles_keeps_one_control_for_one_profile_and_focus_on_it_after_the_host_answers()
    {
        using var app = new AppRig();
        var a = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        var b = app.Settings.CreateProfile("Banter", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(a).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(b).IsSaved);
        app.PageLoaded();
        var separate = app.View.ToJsonString();
        Assert.True(app.Settings.SelectIncomingProfile(null).IsSaved);
        app.Settle();

        // The steps share one script turn, so the browser never gets to move focus off the switch it disabled while the
        // save is pending; the inspection does that as Edge's focus fix-up would before the answer lands.
        var page = RunAtCssViewport(800, 580, [
            Deliver(separate), Click("nav-profiles"), PressKey("separate-incoming-toggle", " "), Inspect(true),
            Deliver(app.View.ToJsonString()), Deliver("""{"type":"answer","id":1,"accepted":true}"""),
        ], """
            function inspectPage() {
              const focused = document.activeElement;
              if (focused.id !== 'separate-incoming-toggle' || !focused.disabled) throw Error('The pending switch is not the focused, disabled control');
              focused.blur();
            }
            """);

        Assert.False(page.Has("clear-incoming-profile"));
        Assert.Equal("clear-incoming-profile", (string?)JsonNode.Parse(Assert.Single(Intents(page)))!["name"]);
        Assert.Equal("separate-incoming-toggle", page.FocusedId);
        Assert.False(page.IsDisabled("separate-incoming-toggle"));
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"false\"", page.Dom, StringComparison.Ordinal);
        Assert.Contains("Both directions", page.TextOf("profile-list"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_holding_both_ids_equal_shows_one_profile_and_the_next_selection_governs_both()
    {
        using var app = new AppRig();
        var a = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        var c = app.Settings.CreateProfile("Comms", Language.English, Language.Japanese, "").ProfileId!;
        using var scratch = new ScratchFolder();
        var file = Path.Combine(scratch.Path, "equal-ids.tpsettings");
        Assert.True(app.Settings.Export(file).IsSaved);
        var exported = File.ReadAllText(file);
        var document = JsonNode.Parse(exported[..exported.LastIndexOf('\n')])!;
        document["selectedProfile"] = a;
        document["incomingProfile"] = a;
        File.WriteAllBytes(file, TranslationPortal.Tests.Settings.SettingsImportTests.Seal(document));
        var reading = app.Settings.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(app.Settings.Import(reading.Import!).IsSaved);
        Assert.Equal(a, app.Settings.Current.IncomingProfileId);
        app.PageLoaded();
        app.Settle();
        Assert.Null((string?)app.View["profiles"]!["incomingId"]);

        var page = RunAtCssViewport(800, 580, [
            Deliver(app.View.ToJsonString()), Click("nav-profiles"), PressKey("profile-chip", "Enter"),
            Inspect(new { Outgoing = 0, Incoming = -1 }), PressKey("profile-menu-item-1", "Enter"),
        ], MenuMarksScript);
        Assert.Equal("Apex", page.TextOf("active-profile"));
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"false\"", page.Dom, StringComparison.Ordinal);
        Assert.Contains("Both directions", page.TextOf("profile-list"), StringComparison.Ordinal);

        app.PageSays(Assert.Single(Intents(page)));
        Assert.Equal(c, app.Settings.Current.GoverningProfileId(Direction.Outgoing));
        Assert.Equal(c, app.Settings.Current.GoverningProfileId(Direction.Incoming));
        Assert.Null(app.Settings.Current.IncomingProfileId);
    }

    private static PageStep MenuKey(string key, string focus) => Inspect(new { Key = key, Focus = focus });

    // Outgoing and Incoming name the index of the marked choice in each group; -1 means the group is absent.
    private const string MenuMarksScript = """
        function inspectPage({ Key, Focus, Outgoing, Incoming, ClearOfRail, Draft, FirstIncomingShown }) {
          if (Draft !== undefined) {
            if (document.getElementById('profile-editor').hidden || document.getElementById('profile-context').value !== Draft)
              throw Error('The open editor lost its draft');
            return;
          }
          const menu = document.getElementById('profile-menu');
          if (menu.hidden) throw Error('The Profile menu is closed');
          if (Key) {
            document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: Key, bubbles: true, cancelable: true }));
          }
          if (Focus && document.activeElement.id !== Focus)
            throw Error('Expected focus on #' + Focus + ', found #' + (document.activeElement.id || document.activeElement.tagName));
          const marked = (prefix) => [...menu.querySelectorAll('[id^="' + prefix + '"]')]
            .findIndex(item => item.classList.contains('is-selected') && item.disabled);
          const labels = [...menu.querySelectorAll('.menu-label')].map(label => label.textContent).join('|');
          if (Outgoing !== undefined) {
            if (marked('profile-menu-item-') !== Outgoing) throw Error('Outgoing mark at ' + marked('profile-menu-item-'));
            const incomingItems = menu.querySelectorAll('[id^="profile-menu-incoming-"]').length;
            if (Incoming === -1) {
              if (incomingItems || labels !== 'Both directions') throw Error('One profile for both shows groups: ' + labels);
            } else if (labels !== 'Outgoing · you speak with|Incoming · you hear with' || marked('profile-menu-incoming-') !== Incoming) {
              throw Error('Incoming group wrong: ' + labels + ' mark ' + marked('profile-menu-incoming-'));
            }
          }
          if (FirstIncomingShown) {
            const box = menu.getBoundingClientRect();
            const first = document.getElementById('profile-menu-incoming-0').getBoundingClientRect();
            if (first.top < box.top - 1 || first.bottom > box.bottom + 1)
              throw Error('The first Incoming choice is outside the menu: ' + [first.top, first.bottom, box.top, box.bottom, menu.scrollTop].join(','));
          }
          if (ClearOfRail) {
            const box = menu.getBoundingClientRect();
            const rail = document.querySelector('.rail').getBoundingClientRect();
            if (box.left < rail.right || box.bottom > innerHeight || box.top < 0) throw Error('Menu leaves the window or covers the rail');
            const choices = menu.querySelector('.profile-menu-choices');
            if (choices.scrollHeight <= choices.clientHeight || !['auto', 'scroll'].includes(getComputedStyle(choices).overflowY))
              throw Error('Twelve profiles in two groups do not scroll in the menu');
          }
        }
        """;

    private static string Js(string text) => System.Text.Json.JsonSerializer.Serialize(text);
}

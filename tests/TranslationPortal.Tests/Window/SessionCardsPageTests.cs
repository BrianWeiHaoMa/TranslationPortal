using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's direction cards: the optional keys' chips (G11), Incoming's state-first status box with faults only for what
/// Incoming or Listening itself lacks (G13, G21, G25), each box's governing language pair (G16, G17), and Incoming's
/// call-app menu (G13, P2).
/// </summary>
public sealed class SessionCardsPageTests
{
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice Meet = new(@"C:\Apps\Meet\Meet.exe", "Meet", "Meet Ltd.");

    [Theory]
    [InlineData("off")]
    [InlineData("cancel")]
    [InlineData("incoming")]
    public void An_unassigned_optional_key_is_a_chip_that_sets_it_and_a_key_reminder_once_assigned(string hotkey)
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var before = Run([.. rig.Sent.Select(Deliver)]);
        // Nothing assigns a key until the user does (G11).
        Assert.DoesNotContain(before.Posted, message => message.Contains("assign-hotkey", StringComparison.Ordinal));
        Assert.Contains("Off · set a key", before.TextOf("session-outgoing-keys"), StringComparison.Ordinal);
        Assert.Contains("Cancel · set a key", before.TextOf("session-outgoing-keys"), StringComparison.Ordinal);
        Assert.Contains("Incoming · set a key", before.TextOf("session-incoming-keys"), StringComparison.Ordinal);

        var clicked = Run([.. rig.Sent.Select(Deliver), PointerClick($"[data-assign-hotkey=\"{hotkey}\"]")]);
        var intent = JsonNode.Parse(Assert.Single(OutgoingControlsPage.Intents(clicked)))!;
        Assert.Equal("assign-hotkey", (string?)intent["name"]);
        Assert.Equal(hotkey, (string?)intent["arguments"]!["hotkey"]);
        Assert.True(clicked.IsShown("hotkeys-view"));
        Assert.False(clicked.IsHidden($"{hotkey}-hotkey-box"));
        Assert.Contains("hotkey-prompt", clicked.TextOf($"{hotkey}-hotkey-box"), StringComparison.Ordinal);

        var hotkeys = HotkeysPage.Latest(rig);
        hotkeys["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == hotkey)!["words"] = "Ctrl + F10";
        var assigned = Run([.. rig.Sent.Select(Deliver), Deliver(hotkeys.ToJsonString())]);
        var line = assigned.TextOf(hotkey == "incoming" ? "session-incoming-keys" : "session-outgoing-keys");
        Assert.Contains("<span class=\"kbd\">Ctrl + F10</span>", line, StringComparison.Ordinal);
        // Assigned, the chip still opens its row: it changes the key as it set it.
        Assert.Contains($"data-assign-hotkey=\"{hotkey}\" class=\"key-assigned\"", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void The_key_chips_show_whole_rows_without_the_side_column_overflowing(int width, int height, bool fullest)
    {
        using var rig = new AppRig();
        var state = fullest ? SessionFitStates.Fullest(rig) : SessionFitStates.Ordinary(rig);
        RunAtCssViewport(width, height, [.. state.Shown(), Inspect(new { fullest })], SessionFitStates.Inspection + """
            function inspectPage({ fullest }) {
              const fit = sideCards();
              // Chips wrap rather than cut a key: at 800 x 580 the fullest state's column reaches the rest by its scroll.
              if (fit.scrolls && !(fullest && innerWidth === 800)) throw new Error('The side column scrolls');
              if (innerWidth === 800 && !fit.compact) throw new Error('Not the compact form at 800 x 580');
              const memory = document.getElementById('empty-conversation').getBoundingClientRect();
              if (!fit.scrolls && memory.bottom > side.getBoundingClientRect().bottom) throw new Error('Conversation memory is cut off');
              for (const id of ['session-outgoing-keys', 'session-incoming-keys']) {
                const line = document.getElementById(id);
                const chips = [...line.children].filter(chip => chip.getClientRects().length > 0);
                if (chips.length === 0) throw new Error('#' + id + ' shows no key');
                const card = line.closest('.side-card').getBoundingClientRect();
                for (const chip of chips) {
                  const box = chip.getBoundingClientRect();
                  if (box.left < card.left || box.right > card.right) throw new Error('A chip leaves its card: ' + chip.textContent);
                  if (!chip.contains(document.elementFromPoint(box.left + 3, box.top + box.height / 2))) throw new Error('A chip is covered: ' + chip.textContent);
                  for (const part of [chip, ...chip.children]) {
                    if (part.scrollWidth > part.clientWidth + 0.5) throw new Error('"' + part.textContent + '" is cut');
                  }
                }
                const unset = line.querySelectorAll('.key-unset').length;
                if (unset !== (fullest ? 0 : id === 'session-outgoing-keys' ? 2 : 1)) throw new Error('#' + id + ' has ' + unset + ' chips that set a key');
              }
            }
            """);
    }

    [Theory]
    [InlineData(384, 580, true)]
    [InlineData(800, 580, false)]
    [InlineData(1280, 800, false)]
    public void Incoming_leads_with_its_state_and_faults_only_for_what_it_or_listening_lacks(int width, int height, bool clamped)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        var ready = rig.View;
        List<PageStep> steps = [.. rig.Sent.Select(Deliver)];
        void Observe(string says, bool fault, Action<JsonObject> change)
        {
            var view = ready.DeepClone().AsObject();
            change(view);
            steps.Add(Deliver(view.ToJsonString()));
            steps.Add(Inspect(new { says, fault }));
        }

        void HeadphonesGone(JsonObject view)
        {
            view["headphones"]!["present"] = false;
            view["incoming"]!["lacks"] = new JsonArray("headphones");
        }

        Observe("Off", false, view => { });
        Observe("Off", false, view =>
        {
            view["incoming"]!["callApp"]!["path"] = null;
            view["incoming"]!["callApp"]!["name"] = null;
            view["incoming"]!["callApp"]!["state"] = null;
            view["incoming"]!["lacks"] = new JsonArray("call-app-not-chosen");
        });
        // Incoming is optional: with no call app chosen, missing headphones are no fault of its own (G13).
        Observe("Off", false, view =>
        {
            view["incoming"]!["callApp"]!["path"] = null;
            view["incoming"]!["callApp"]!["name"] = null;
            view["incoming"]!["callApp"]!["state"] = null;
            view["headphones"]!["present"] = false;
            view["incoming"]!["lacks"] = new JsonArray("call-app-not-chosen", "headphones");
        });
        Observe("Headphones not connected", true, HeadphonesGone);
        // Listening voices nothing and needs no headphones (G25).
        Observe("Listening · conversation memory", false, view =>
        {
            HeadphonesGone(view);
            view["incoming"]!["settings"]!["listening"] = true;
            view["incoming"]!["listeningActive"] = true;
        });
        Observe("Off · listening after first switch", false, view =>
        {
            HeadphonesGone(view);
            view["incoming"]!["settings"]!["listening"] = true;
        });
        Observe("Call app not running", true, view =>
        {
            view["incoming"]!["callApp"]!["state"] = "not-running";
            view["incoming"]!["lacks"] = new JsonArray("call-app-not-running");
        });
        Observe("Call app started TranslationPortal", true, view =>
        {
            view["incoming"]!["callApp"]!["state"] = "started-translation-portal";
            view["incoming"]!["lacks"] = new JsonArray("call-app-started-translation-portal");
        });
        Observe("Listening: call app not running", true, view =>
        {
            view["incoming"]!["callApp"]!["state"] = "not-running";
            view["incoming"]!["lacks"] = new JsonArray("call-app-not-running");
            view["incoming"]!["settings"]!["listening"] = true;
            view["incoming"]!["listeningLacks"] = new JsonArray("call-app-not-running");
            view["incoming"]!["listeningBlocked"] = new JsonObject { ["title"] = "Listening needs", ["items"] = new JsonArray() };
        });
        Observe("Translating in headphones", false, view => view["incoming"]!["on"] = true);
        Observe("Call shown · not voiced", false, view =>
        {
            view["incoming"]!["on"] = true;
            view["incoming"]!["sameLanguage"] = true;
        });

        var script = """
            const probe = document.createElement('span');
            probe.style.color = 'var(--red)';
            document.body.append(probe);
            const baselines = {};
            function inspectPage({ says, fault }) {
              const box = document.getElementById('session-incoming-speak');
              const title = document.getElementById('incoming-summary-activity');
              if (title.textContent !== says) throw new Error('The box says "' + title.textContent + '", not "' + says + '"');
              if (box.classList.contains('is-missing') !== fault) throw new Error(says + ': the fault fill is ' + !fault);
              if ((getComputedStyle(title).color === getComputedStyle(probe).color) !== fault) throw new Error(says + ': the title colour is wrong');
              if (box.querySelector('.speak-text').firstElementChild !== title.parentElement) throw new Error(says + ': the state does not lead');
              box.scrollIntoView({ block: 'nearest' });
              const bounds = box.getBoundingClientRect();
              const card = box.closest('.side-card');
              const slider = card.querySelector('.ctl');
              const row = slider.getBoundingClientRect();
              for (const part of [title, document.getElementById('incoming-summary-status')]) {
                const range = document.createRange();
                range.selectNodeContents(part);
                for (const line of range.getClientRects()) {
                  if (line.width === 0) continue;
                  if (line.top < bounds.top - 0.5 || line.bottom > bounds.bottom + 0.5 || line.right > bounds.right + 0.5 || line.bottom > row.top) {
                    throw new Error(says + ': text at ' + JSON.stringify(line) + ' leaves its box ' + JSON.stringify(bounds) + ' or reaches Translated voice');
                  }
                }
              }
              const origin = card.getBoundingClientRect();
              // A notice above the view (Listening's) may change the form; within a form nothing moves.
              const form = document.querySelector('.side').classList.contains('is-compact') ? 'compact' : 'full';
              const placed = JSON.stringify([bounds.y - origin.y, bounds.height, row.y - origin.y]);
              baselines[form] ??= placed;
              if (placed !== baselines[form]) throw new Error(says + ': the box or Translated voice moved in its card from ' + baselines[form] + ' to ' + placed);
            }
            """;
        if (clamped)
        {
            RunInFrame(width, height, [.. steps], script);
        }
        else
        {
            RunAtCssViewport(width, height, [.. steps], script);
        }
    }

    [Fact]
    public void Each_box_shows_the_language_pair_of_the_profile_governing_its_direction()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var pair = rig.Settings.CreateProfile("Ranked", Language.Japanese, Language.English, "").ProfileId!;
        var mandarin = rig.Settings.CreateProfile("Mandarin", Language.MandarinChinese, Language.English, "").ProfileId!;
        var same = rig.Settings.CreateProfile("Practice", Language.Japanese, Language.Japanese, "").ProfileId!;
        Assert.True(rig.Settings.SelectProfile(pair).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        List<PageStep> steps = [.. rig.Sent.Select(Deliver), Inspect(new { outgoing = "JA → EN", incoming = "EN → JA" })];
        void Then(string outgoing, string incoming)
        {
            rig.Settle();
            steps.Add(Deliver(rig.View.ToJsonString()));
            steps.Add(Inspect(new { outgoing, incoming }));
        }

        Assert.True(rig.Settings.SelectIncomingProfile(mandarin).IsSaved);
        Then("JA → EN", "EN → ZH");
        Assert.True(rig.Settings.SelectIncomingProfile(same).IsSaved);
        Then("JA → EN", "JA · shown only");
        Assert.True(rig.Settings.SelectIncomingProfile(null).IsSaved);
        Assert.True(rig.Settings.SelectProfile(same).IsSaved);
        Then("JA · voice only", "JA · shown only");
        RunAtCssViewport(800, 580, [.. steps], """
            function inspectPage({ outgoing, incoming }) {
              for (const [id, words] of [['session-outgoing-pair', outgoing], ['session-incoming-pair', incoming]]) {
                const shown = document.getElementById(id);
                if (shown.hidden || shown.textContent !== words || !window.standInTextVisible(shown)) {
                  throw new Error('#' + id + ' says "' + shown.textContent + '", not "' + words + '", or is cut');
                }
              }
            }
            """);
    }

    [Fact]
    public void The_call_app_menu_lists_running_programs_chooses_one_and_follows_a_program_that_exits()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        var meet = rig.Edge.AddProcess(101, 0, 201, Meet.Path, Meet.ProductName, Meet.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        var both = rig.View.ToJsonString();
        var started = rig.View.DeepClone();
        started["incoming"]!["callApp"]!["state"] = "started-translation-portal";
        rig.Edge.RemoveProcess(meet);
        rig.Settle();
        var exited = rig.View.ToJsonString();

        var page = RunAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Deliver(both), Click("incoming-summary-call-app"), Inspect(new { step = "open" }),
            Deliver(exited), Inspect(new { step = "exited" }), Deliver(started.ToJsonString()), Inspect(new { step = "started" })], """
            function inspectPage({ step }) {
              const menu = document.getElementById('incoming-call-app-menu');
              const names = [...menu.querySelectorAll('[role="menuitem"]')].map(item => item.textContent);
              if (menu.hidden) throw new Error(step + ': the menu is closed');
              // A chosen program that started TranslationPortal is named once, with why, and cannot be chosen again.
              const expected = { open: ['Discord', 'Meet', 'Call app settings…'], exited: ['Discord', 'Call app settings…'],
                started: ['Meet', 'DiscordStarted TranslationPortal', 'Call app settings…'] }[step];
              if (JSON.stringify(names) !== JSON.stringify(expected)) throw new Error(step + ': the menu lists ' + JSON.stringify(names));
              if (step === 'started') return;
              const chosen = menu.querySelector('.menu-item.is-selected');
              if (!chosen || chosen.textContent !== 'Discord' || !chosen.querySelector('.i-check') || !chosen.disabled) throw new Error(step + ': Discord is not checked');
            }
            """);
        Assert.Empty(OutgoingControlsPage.Intents(page));

        var chosen = Run([.. rig.Sent.Select(Deliver), Deliver(both), Click("incoming-summary-call-app"), Click("call-app-menu-1")]);
        var intent = JsonNode.Parse(Assert.Single(OutgoingControlsPage.Intents(chosen)))!;
        Assert.Equal("choose-call-app", (string?)intent["name"]);
        Assert.Equal(Meet.Path, (string?)intent["arguments"]!["path"]);
        // A choice keeps the menu open; its tick moves once the host has saved it.
        Assert.False(chosen.IsHidden("incoming-call-app-menu"));

        var settings = Run([.. rig.Sent.Select(Deliver), Click("incoming-summary-call-app"), Click("call-app-menu-settings")]);
        Assert.True(settings.IsShown("audio-devices-view"));
        Assert.Equal("call-app-title", settings.FocusedId);
    }

    [Fact]
    public void A_choice_of_a_program_that_has_exited_says_once_that_it_was_not_saved()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        var meet = rig.Edge.AddProcess(101, 0, 201, Meet.Path, Meet.ProductName, Meet.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        PageStep[] choose = [.. rig.Sent.Select(Deliver), Click("incoming-summary-call-app"), Click("call-app-menu-1")];
        var intent = Assert.Single(OutgoingControlsPage.Intents(Run(choose)));
        var sentBefore = rig.Sent.Count;
        rig.Edge.RemoveProcess(meet);
        rig.Settle();
        rig.PageSays(intent);
        PageStep[] replies = [.. rig.Sent.Skip(sentBefore).Select(Deliver)];
        var answer = rig.Sent.Skip(sentBefore).Select(message => JsonNode.Parse(message)!)
            .Single(message => (string?)message["type"] == WindowMessages.AnswerType);
        Assert.False((bool)answer["accepted"]!);

        var page = Run([.. choose, .. replies]);
        Assert.Contains("Not saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Contains("no longer running", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.False(page.IsHidden("save-feedback"));
        Assert.True(page.IsHidden("note"));
    }
}

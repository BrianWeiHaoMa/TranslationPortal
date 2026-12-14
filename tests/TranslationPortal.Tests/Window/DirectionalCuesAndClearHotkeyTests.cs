using TranslationPortal.Audio;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The clear-memory hotkey over the running composition, operated with the browser's own pointer: assigned, refused as
/// another hotkey's, and cleared on Settings → Hotkeys &amp; sounds at the usual and smallest windows and at 150 %, the
/// list whole beside five long combinations; pressed in another program, it empties conversation memory with its own
/// sound, and an open Clear transcript confirmation loses its memory box; Session names it only in Clear's tooltip
/// (G11, G18, G24, G30, G31).
/// </summary>
public sealed class DirectionalCuesAndClearHotkeyTests
{
    private const string Row = "clear-conversation";

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    [InlineData(533, 387)]
    public void Assigning_refusing_and_clearing_it_by_pointer_keep_the_row_whole(int width, int height)
    {
        using var app = new AppRig();
        NameKeys(app);
        AssignLongHotkeys(app);
        Assert.True(app.Settings.ClearHotkey(HotkeyAction.ClearConversation).IsSaved);
        // Off on a plain key, so pressing it at the keyboard edge is another hotkey's combination.
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-hotkeys");
            Assert.Equal("Clear conversation memory", page.Evaluate<string>($"document.querySelector('[data-hotkey-row=\"{Row}\"] .title').textContent"));
            Assert.Equal("Not assigned", page.TextOf($"{Row}-hotkey-words"));
            AssertRowWhole(page, width == 1280);

            page.ClickId($"assign-{Row}-hotkey");
            var relayed = page.Relay(app, 0);
            Assert.True(page.Evaluate<bool>($"document.getElementById('{Row}-hotkey-box').classList.contains('is-recording')"));
            var sent = app.Sent.Count;
            var refused = PressForRefusal(app, KeyboardKey.F7);
            sent = DeliverSince(page, app, sent);
            Assert.Equal(Row, (string?)refused["refusal"]!["hotkey"]);
            var refusal = page.TextOf($"{Row}-hotkey-refusal");
            Assert.Contains("already the off hotkey", refusal, StringComparison.Ordinal);
            Assert.False(page.Evaluate<bool>($"document.getElementById('{Row}-hotkey-refusal').hidden"));
            AssertRowWhole(page, width == 1280);
            Assert.Null(app.Settings.Current.HotkeyFor(HotkeyAction.ClearConversation));

            PressForAssignment(app, KeyboardKey.F9);
            sent = DeliverSince(page, app, sent);
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), app.Settings.Current.HotkeyFor(HotkeyAction.ClearConversation));
            Assert.Equal("F9", page.TextOf($"{Row}-hotkey-words"));
            Assert.False(page.Evaluate<bool>($"document.getElementById('clear-{Row}-hotkey').hidden"));
            AssertRowWhole(page, width == 1280);

            page.ClickId($"clear-{Row}-hotkey");
            page.Relay(app, relayed);
            Assert.Null(app.Settings.Current.HotkeyFor(HotkeyAction.ClearConversation));
            Assert.Equal("Not assigned", page.TextOf($"{Row}-hotkey-words"));
            Assert.Equal($"assign-{Row}-hotkey", page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Pressed_in_another_program_it_empties_memory_with_its_sound_and_the_open_confirmation_follows(int width, int height)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        NameKeys(app);
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.ClearConversation, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("一つ目");
        app.Steps.EndTranslate("First");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (int)app.View["recentConversation"]!["count"]!);

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            Assert.Equal("Clear conversation memory (F7)", page.Evaluate<string>("document.getElementById('empty-conversation').title"));
            page.ClickId("clear-transcript");
            Assert.False(page.Evaluate<bool>("document.getElementById('clear-transcript-confirm').hidden"));
            page.ClickId("clear-transcript-memory");
            Assert.True(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').checked"));

            var sent = app.Sent.Count;
            var heard = headphones.Handed.Length;
            Press(app, KeyboardKey.F7);
            app.Advance(TimeSpan.FromSeconds(1));
            DeliverSince(page, app, sent);

            HeardCues.AssertCue(ProductSound.ConversationEmptied, headphones.Handed[heard..]);
            Assert.Equal(0, (int)app.View["recentConversation"]!["count"]!);
            Assert.False(page.Evaluate<bool>("document.getElementById('clear-transcript-confirm').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').disabled"));
            Assert.False(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').checked"));
            Assert.True(page.Evaluate<bool>("document.getElementById('empty-conversation').disabled"));

            // Clearing the transcript now leaves memory alone, and the window's control makes no sound (G30).
            heard = headphones.Handed.Length;
            page.ClickId("clear-transcript-confirm-button");
            page.Relay(app, 0);
            app.Advance(TimeSpan.FromSeconds(1));
            Assert.DoesNotContain(page.Intents(), intent => intent.Contains("emptyConversation", StringComparison.Ordinal));
            Assert.Empty(HeardCues.TrimSilence(headphones.Handed[heard..]));
            return 0;
        });
    }

    [Fact]
    public void Session_names_it_only_in_Clears_tooltip_and_adds_no_chip()
    {
        using var app = new AppRig();
        NameKeys(app);
        app.MakeEverythingPresent();
        app.PageLoaded();
        var unassigned = app.Sent.Count;
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.ClearConversation, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.Settle();

        OperateAtCssViewport(800, 580, [.. app.Sent.Take(unassigned).Select(Deliver)], "", page =>
        {
            Assert.Equal("Clear conversation memory", page.Evaluate<string>("document.getElementById('empty-conversation').title"));
            var chips = page.Evaluate<int>("document.querySelectorAll('#session-view .key-unset, #session-view .key-assigned').length");
            DeliverSince(page, app, unassigned);
            Assert.Equal("Clear conversation memory (F7)", page.Evaluate<string>("document.getElementById('empty-conversation').title"));
            Assert.Equal(chips, page.Evaluate<int>("document.querySelectorAll('#session-view .key-unset, #session-view .key-assigned').length"));
            Assert.Equal("Clear conversation memory", page.Evaluate<string>("document.getElementById('empty-conversation').getAttribute('aria-label')"));
            return 0;
        });
    }

    [Fact]
    public void An_import_names_it_as_the_Hotkeys_view_does()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var file = saved with { Hotkeys = saved.Hotkeys.SetItem(HotkeyAction.ClearConversation, Hotkey.FromVirtualKey(0x76, HotkeyModifiers.Ctrl)) };

        var row = Assert.Single(SettingsComparison.Differences(saved, file, hotkey => hotkey.VirtualKey == 0x76 ? "Ctrl + F7" : "?"));

        Assert.Equal(("Clear conversation memory hotkey", "Not assigned", "Ctrl + F7"), (row.Label, row.Before, row.After));
        Assert.Equal("Clear conversation memory", HotkeyMessages.Capitalized(HotkeyAction.ClearConversation));
    }

    private static void NameKeys(AppRig app)
    {
        app.Keyboard.KeyNames[(KeyboardKey.F7.ScanCode, false, 0)] = "F7";
        app.Keyboard.KeyNames[(KeyboardKey.F9.ScanCode, false, 0)] = "F9";
    }

    // The host's messages since the mark reach the page, as its WebView hands them over; returns the new mark.
    private static int DeliverSince(PointerSession page, AppRig app, int mark)
    {
        var sent = app.Sent.ToArray();
        foreach (var message in sent.Skip(mark))
        {
            page.Deliver(message);
        }

        return sent.Length;
    }

    // The row's words, buttons and refusal stay inside its card, uncovered and uncut; at 1280 × 800 the hotkey list fits
    // the pane unscrolled.
    private static void AssertRowWhole(PointerSession page, bool listFitsUnscrolled)
    {
        var problem = page.Evaluate<string>($$"""
            (() => {
              const row = document.querySelector('[data-hotkey-row="{{Row}}"]');
              const card = row.closest('.card');
              const pane = document.querySelector('#hotkeys-view > .page');
              const inside = (a, b) => a.left >= b.left - 0.5 && a.right <= b.right + 0.5 && a.top >= b.top - 0.5 && a.bottom <= b.bottom + 0.5;
              if (card.scrollWidth > card.clientWidth + 1) return 'the card overflows sideways';
              if ({{(listFitsUnscrolled ? "true" : "false")}}) {
                pane.scrollTop = 0;
                if (!inside(row.closest('.hotkey-list').getBoundingClientRect(), pane.getBoundingClientRect())) return 'the hotkey list needs scrolling';
              }
              const parts = [...row.querySelectorAll('.title, .sub, .kbd, button, .hotkey-refusal')]
                .filter(part => !part.hidden && getComputedStyle(part).display !== 'none' && getComputedStyle(part).visibility === 'visible' && part.getBoundingClientRect().width > 0);
              for (const part of parts) {
                part.scrollIntoView({ block: 'nearest' });
                const box = part.getBoundingClientRect();
                if (!inside(box, card.getBoundingClientRect())) return (part.id || part.className) + ' leaves its card';
                if (!inside(box, pane.getBoundingClientRect())) return (part.id || part.className) + ' leaves the pane';
                if (part.scrollWidth > part.clientWidth + 1) return (part.id || part.className) + ' overflows';
                if (part.tagName === 'BUTTON') {
                  const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                  if (hit !== part && !part.contains(hit)) return part.id + ' is covered by ' + (hit && (hit.id || hit.className));
                }
              }
              return '';
            })()
            """);
        Assert.Equal(string.Empty, problem);
    }
}

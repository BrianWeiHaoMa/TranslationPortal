using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Hotkeys &amp; sounds view in the shipped page while a hotkey waits for its combination, given only what the
/// composed app sent it: a refused combination is shown under the row as it waits on, Escape pressed in the page acts
/// on nothing of the page's own, and the line the host gives about a key that types fits under its row (G11,
/// Composition Hotkeys and Window).
/// </summary>
public sealed class HotkeyAssignmentEscapePageTests
{
    private const string Refused = "Key 43 is already the Translate on/off hotkey. Push-to-talk still uses F8.";

    [Fact]
    public void A_refused_combination_is_shown_while_its_row_waits_on_and_the_next_one_binds_it_away()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var loaded = app.Sent.Count;
        Assert.True(Assign(app, "push-to-talk", id: 1));
        PressForRefusal(app, KeyboardKey.F9);
        var refused = app.Sent.Count;
        PressForAssignment(app, KeyboardKey.F7);

        PageStep[] waiting = [.. app.Sent.Take(loaded).Select(Deliver), Click("nav-hotkeys"), Click("assign-push-to-talk-hotkey"),
            .. app.Sent.Take(refused).Skip(loaded).Select(Deliver)];
        var shown = Run(waiting);
        Assert.Equal(Refused, shown.TextOf("push-to-talk-hotkey-refusal-text"));
        Assert.False(shown.IsHidden("push-to-talk-hotkey-refusal"));
        Assert.True(HasClass(shown.Dom, "push-to-talk-hotkey-box", "is-recording"));
        foreach (var other in new[] { "pass-through", "off", "cancel", "incoming" })
        {
            Assert.True(shown.IsDisabled("assign-" + other + "-hotkey"));
            Assert.True(shown.IsHidden(other + "-hotkey-refusal"));
        }

        var bound = Run([.. waiting, .. app.Sent.Skip(refused).Select(Deliver)]);
        Assert.True(bound.IsHidden("push-to-talk-hotkey-refusal"));
        Assert.Equal("Key 41", bound.TextOf("push-to-talk-hotkey-words"));
        Assert.False(HasClass(bound.Dom, "push-to-talk-hotkey-box", "is-recording"));
        Assert.False(HasClass(bound.Dom, "push-to-talk-hotkey-box", "is-error"));
    }

    [Fact]
    public void Escape_pressed_in_the_page_while_a_row_waits_reaches_none_of_the_page_s_own_handling()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var loaded = app.Sent.Count;
        Assert.True(Assign(app, "push-to-talk", id: 1));
        PressForRefusal(app, KeyboardKey.F9);
        PageStep[] steps = [.. app.Sent.Take(loaded).Select(Deliver), Click("nav-hotkeys"), Click("assign-push-to-talk-hotkey"),
            .. app.Sent.Skip(loaded).Select(Deliver)];

        var (posted, heard, prevented, recording, focused) = OperateAtCssViewport(1280, 800, steps, "", page =>
        {
            page.Evaluate<bool>("""
                window.escapeHeard = 0;
                document.addEventListener('keydown', (event) => { if (event.key === 'Escape') window.escapeHeard++; });
                window.addEventListener('keydown', (event) => { if (event.key === 'Escape') window.escapeEvent = event; }, true);
                // Where a pointer's press on Change leaves keyboard focus once the row waits.
                document.getElementById('stop-assigning-push-to-talk-hotkey').focus();
                true
                """);
            var before = page.Evaluate<int>("window.standInPosted.length");
            page.Key("Escape", 0x1B);
            return (
                page.Evaluate<int>("window.standInPosted.length") - before,
                page.Evaluate<int>("window.escapeHeard"),
                page.Evaluate<bool>("window.escapeEvent.defaultPrevented"),
                page.Evaluate<bool>("document.getElementById('push-to-talk-hotkey-box').classList.contains('is-recording')"),
                page.Evaluate<string>("document.activeElement.id"));
        });

        // The keyboard's Escape reaches Hotkeys Windows-wide; in the page it closes, dismisses and asks nothing.
        Assert.Equal(0, posted);
        Assert.Equal(0, heard);
        Assert.True(prevented);
        // Only the host ends the wait, on the combination Hotkeys reports.
        Assert.True(recording);
        Assert.Equal("stop-assigning-push-to-talk-hotkey", focused);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_line_that_a_key_still_types_shows_whole_under_its_row_and_moves_nothing_beside_it(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var loaded = app.Sent.Count;
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.A)).IsSaved);
        app.Settle();
        Assert.Contains(HotkeyMessages.TypingNote, Latest(app).ToJsonString(), StringComparison.Ordinal);

        var page = RunAtCssViewport(width, height, [
            .. app.Sent.Take(loaded).Select(Deliver), Click("nav-hotkeys"), Reveal("assign-cancel-hotkey"), Inspect("before"),
            .. app.Sent.Skip(loaded).Select(Deliver), Inspect("after"),
        ], """
            function place(selector) {
              const box = document.querySelector(selector).getBoundingClientRect();
              return [Math.round(box.left), Math.round(box.top), Math.round(box.width), Math.round(box.height)].join(',');
            }
            const watched = ['[data-hotkey-row="cancel"] .text', '#cancel-hotkey-box', '[data-hotkey-row="incoming"] .text'];
            function inspectPage(phase) {
              const note = document.getElementById('cancel-hotkey-note');
              if (phase === 'before') {
                if (!note.hidden) throw Error('A line shows before the host gives one');
                window.placesBefore = watched.slice(0, 2).map(place);
                return;
              }
              if (note.hidden || note.textContent !== 'This key still types in other programs.') throw Error('Line: ' + note.textContent);
              if (!window.standInTextVisible(note)) throw Error('The line is clipped');
              if (note.scrollWidth > note.clientWidth + 1) throw Error('The line overflows');
              const box = note.getBoundingClientRect();
              const card = note.closest('.card').getBoundingClientRect();
              if (box.left < card.left || box.right > card.right) throw Error('The line leaves its card');
              const after = watched.slice(0, 2).map(place);
              if (JSON.stringify(after) !== JSON.stringify(window.placesBefore))
                throw Error('The row moved: ' + JSON.stringify(window.placesBefore) + ' to ' + JSON.stringify(after));
              for (const other of ['push-to-talk', 'pass-through', 'off', 'incoming']) {
                if (!document.getElementById(other + '-hotkey-note').hidden) throw Error('A line on ' + other);
              }
            }
            """);

        Assert.False(page.IsHidden("cancel-hotkey-note"));
    }

    private static bool HasClass(string dom, string id, string className) =>
        Regex.Match(dom, $"<\\w+[^>]*\\bid=\"{id}\"[^>]*>").Value is var tag
        && Regex.Match(tag, "class=\"([^\"]*)\"").Groups[1].Value.Split(' ').Contains(className);
}

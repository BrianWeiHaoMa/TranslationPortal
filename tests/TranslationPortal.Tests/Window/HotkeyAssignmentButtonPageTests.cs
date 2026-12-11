using System.Text.Json;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Hotkeys &amp; sounds view in the shipped page with a mouse's middle and side buttons, given only what the composed
/// app sent it: pressed over the page while a row waits, they neither scroll nor navigate it, even when the button
/// ends the wait before it is let go; the waiting prompt names a mouse button, and a button's words and line fit its row
/// (G11, Composition Hotkeys and Window).
/// </summary>
public sealed class HotkeyAssignmentButtonPageTests
{
    [Theory]
    [InlineData("middle", MouseButton.Middle, "Middle button")]
    [InlineData("back", MouseButton.X1, "Mouse 4")]
    [InlineData("forward", MouseButton.X2, "Mouse 5")]
    public void A_middle_or_side_button_pressed_over_the_page_while_a_row_waits_neither_scrolls_nor_navigates_it(string pressed, MouseButton button, string words)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var loaded = app.Sent.Count;
        Assert.True(Assign(app, "push-to-talk", id: 1));
        var waiting = app.Sent.Count;
        // What the host sends once Hotkeys reports the button's going down: the wait has ended before its release.
        PressForAssignment(app, button);
        var ended = JsonSerializer.Serialize(app.Sent.Skip(waiting).ToList());
        PageStep[] steps = [.. app.Sent.Take(loaded).Select(Deliver), Click("nav-hotkeys"), Click("assign-push-to-talk-hotkey"),
            .. app.Sent.Take(waiting).Skip(loaded).Select(Deliver)];

        var outcome = OperateAtCssViewport(800, 580, steps, "", page =>
        {
            page.Evaluate<bool>("""
                // History to go back and forward through, as a page that had moved would have.
                history.pushState({ at: 'earlier' }, '', '#earlier');
                history.pushState({ at: 'waiting' }, '', '#waiting');
                history.back();
                new Promise((done) => addEventListener('popstate', () => done(true), { once: true }))
                """);
            page.Evaluate<bool>("""
                window.moved = [];
                for (const type of ['popstate', 'hashchange', 'pagehide', 'beforeunload']) addEventListener(type, () => window.moved.push(type));
                window.scrolled = 0;
                addEventListener('scroll', () => window.scrolled++, true);
                true
                """);
            var at = page.Evaluate<double[]>("""
                (() => { const box = document.querySelector('[data-hotkey-row="incoming"] .text').getBoundingClientRect();
                  return [box.left + box.width / 2, box.top + box.height / 2]; })()
                """);
            Assert.Equal("#earlier", page.Evaluate<string>("location.hash"));
            page.Move(at[0], at[1]);
            page.Press(at[0], at[1], pressed);
            // Moved far from where it went down, as autoscroll would follow.
            page.Move(at[0], at[1] + 200);
            page.Evaluate<bool>("new Promise((done) => setTimeout(() => done(true), 150))");
            page.Evaluate<bool>($"for (const message of {ended}) window.chrome.webview.dispatchEvent(new MessageEvent('message', {{ data: JSON.parse(message) }})); true");
            var endedBeforeRelease = !page.Evaluate<bool>("document.getElementById('push-to-talk-hotkey-box').classList.contains('is-recording')");
            page.Release(at[0], at[1] + 200, pressed);
            page.Evaluate<bool>("new Promise((done) => setTimeout(() => done(true), 300))");
            return (
                endedBeforeRelease,
                Hash: page.Evaluate<string>("location.hash"),
                Moved: page.Evaluate<string[]>("window.moved"),
                Scrolled: page.Evaluate<int>("window.scrolled"),
                Words: page.Evaluate<string>("document.getElementById('push-to-talk-hotkey-words').textContent"));
        });

        Assert.True(outcome.endedBeforeRelease, "The wait had not ended before the button was let go.");
        Assert.Equal("#earlier", outcome.Hash);
        Assert.Empty(outcome.Moved);
        Assert.Equal(0, outcome.Scrolled);
        Assert.Equal(words, outcome.Words);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void A_button_with_modifiers_shows_whole_in_its_row_with_its_line_and_the_waiting_prompt_names_a_mouse_button(int width, int height)
    {
        using var app = new AppRig();
        app.Keyboard.KeyNames[(0x1D, false, 0)] = "Ctrl";
        app.Keyboard.KeyNames[(0x2A, false, 0)] = "Shift";
        app.PageLoaded();
        var loaded = app.Sent.Count;
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.PushToTalk, HotkeysRig.Button(MouseButton.X1, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift)).IsSaved);
        app.Settle();
        var assigned = app.Sent.Count;
        Assert.True(Assign(app, "pass-through", id: 1));

        RunAtCssViewport(width, height, [
            .. app.Sent.Take(loaded).Select(Deliver), Click("nav-hotkeys"), .. app.Sent.Take(assigned).Skip(loaded).Select(Deliver),
            Reveal("assign-push-to-talk-hotkey"), Inspect("assigned"),
            Click("assign-pass-through-hotkey"), .. app.Sent.Skip(assigned).Select(Deliver), Inspect("waiting"),
        ], """
            function whole(id, text) {
              const element = document.getElementById(id);
              if (element.textContent !== text) throw Error(id + ': ' + element.textContent);
              if (!window.standInTextVisible(element)) throw Error(id + ' is clipped');
              if (element.scrollWidth > element.clientWidth + 1) throw Error(id + ' overflows');
              const box = element.getBoundingClientRect();
              const row = element.closest('.hotkey-row').getBoundingClientRect();
              if (box.left < row.left || box.right > row.right) throw Error(id + ' leaves its row');
            }
            function inspectPage(phase) {
              if (phase === 'assigned') {
                whole('push-to-talk-hotkey-words', 'Ctrl + Shift + Mouse 4');
                whole('push-to-talk-hotkey-note', 'This button still does its usual job in other programs.');
                return;
              }
              whole('pass-through-hotkey-prompt', 'Press keys or a mouse button');
              const status = document.getElementById('pass-through-hotkey-status').textContent;
              if (status !== 'Press keys or a mouse button for Translate on/off.') throw Error('Status: ' + status);
              const prompt = document.querySelector('#pass-through-hotkey-box .hotkey-prompt').getBoundingClientRect();
              const box = document.getElementById('pass-through-hotkey-box').getBoundingClientRect();
              if (prompt.bottom > box.bottom + 0.5 || prompt.right > box.right + 0.5) throw Error('The prompt leaves its box');
            }
            """);
    }
}

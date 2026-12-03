using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings → Hotkeys &amp; sounds at rest: the five hotkey rows read as one table whose key boxes share a left edge and a
/// width, with the longest combination readable in full and no label squeezed, and the Sounds card is its switch and one
/// line that still says the warning and the failure sound keep playing (G11, G30).
/// </summary>
public sealed class HotkeysColumnPageTests
{
    private const string OpenHotkeys = "nav-hotkeys";

    // The Sounds card's height at 1280 × 800 while it listed each sound: the switch, five names, an "Always played" block and a closing line.
    private const double ListedSoundsCardHeight = 508;

    [Theory]
    [InlineData(800, 580, false, false)]
    [InlineData(800, 580, true, false)]
    [InlineData(800, 580, false, true)]
    [InlineData(800, 580, true, true)]
    [InlineData(1280, 800, false, false)]
    [InlineData(1280, 800, true, false)]
    [InlineData(1280, 800, false, true)]
    [InlineData(1280, 800, true, true)]
    [InlineData(1100, 800, true, false)]
    public void The_five_key_boxes_share_one_column_and_hold_the_longest_combinations_whole(int width, int height, bool translating, bool optionalUnassigned)
    {
        // Translating docks the transcript: a strip under the view at 800 wide, a column beside it from 1100. Beside a
        // 1100-wide window's dock the pane is too narrow for a label and its key side by side, so every row stacks.
        var dock = !translating ? "none" : width < 1100 ? "strip" : "beside";
        var words = LongHotkeyWords.ToDictionary(
            pair => pair.Key, pair => optionalUnassigned && pair.Key is not ("push-to-talk" or "pass-through") ? "Not assigned" : pair.Value);

        RunAtCssViewport(width, height, [
            .. LongHotkeysShown(translating, optionalUnassigned), Click(OpenHotkeys),
            Inspect(new { Action = "dock", Dock = dock }),
            Inspect(new { Action = "column", Words = words, SideBySide = width == 1100 ? false : width == 1280 && !translating ? true : (bool?)null }),
        ], Inspection);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void The_sounds_card_is_its_switch_and_one_line_saying_the_warning_and_failure_sound_keep_playing(int width, int height)
    {
        RunAtCssViewport(width, height, [
            .. LongHotkeysShown(translating: false, optionalUnassigned: false), Click(OpenHotkeys),
            Inspect(new { Action = "sounds", MaxHeight = width == 1280 ? ListedSoundsCardHeight / 3 + 8 : 10_000 }),
        ], Inspection);
    }

    private static PageStep[] LongHotkeysShown(bool translating, bool optionalUnassigned)
    {
        using var app = new AppRig();
        AssignLongHotkeys(app, optionalUnassigned);
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const box = element => element.getBoundingClientRect();
        const rows = ['push-to-talk', 'pass-through', 'cancel', 'incoming', 'off'];

        function check(condition, message) {
          if (!condition) throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight);
        }

        // Every element from the text's own up that clips its content must hold the text whole.
        function clipperOf(rect, element) {
          for (let up = element; up; up = up.parentElement) {
            const style = getComputedStyle(up);
            if (style.overflowX === 'visible' && style.overflowY === 'visible') continue;
            const c = box(up);
            if (rect.left < c.left - 0.5 || rect.right > c.right + 0.5 || rect.top < c.top - 0.5 || rect.bottom > c.bottom + 0.5) {
              return up.id || up.className;
            }
          }
          return '';
        }

        function rangeOver(node, start, end) {
          const range = document.createRange();
          range.setStart(node, start);
          range.setEnd(node, end);
          return range;
        }

        function lineCount(element) {
          const range = document.createRange();
          range.selectNodeContents(element);
          return new Set([...range.getClientRects()].filter(r => r.width > 0).map(r => Math.round(r.top))).size;
        }

        // Each word of the label sits whole on one line; returns the widest word's width.
        function widestWholeWord(label) {
          let widest = 0;
          const walker = document.createTreeWalker(label, NodeFilter.SHOW_TEXT);
          while (walker.nextNode()) {
            const node = walker.currentNode;
            for (const match of node.nodeValue.matchAll(/\S+/g)) {
              const range = rangeOver(node, match.index, match.index + match[0].length);
              const tops = new Set([...range.getClientRects()].filter(r => r.width > 0).map(r => Math.round(r.top)));
              check(tops.size === 1, 'The word ' + JSON.stringify(match[0]) + ' is broken across lines');
              widest = Math.max(widest, range.getBoundingClientRect().width);
            }
          }
          return widest;
        }

        function hitTestable(button, card) {
          button.scrollIntoView({ block: 'center', inline: 'nearest' });
          const b = box(button);
          const c = box(card);
          check(b.width > 0 && b.left >= c.left - 0.5 && b.right <= c.right + 0.5 && b.top >= c.top - 0.5 && b.bottom <= c.bottom + 0.5,
            button.id + ' leaves its card');
          const hit = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
          check(hit === button || button.contains(hit), button.id + ' is covered by ' + (hit && (hit.id || hit.className)));
          check(clipperOf(b, button) === '', button.id + ' is cut by ' + clipperOf(b, button));
        }

        function inspectColumn(expected) {
          const card = byId('push-to-talk-hotkey-box').closest('.card');
          check(card.scrollWidth <= card.clientWidth + 1, 'The Hotkeys card overflows sideways');
          const placed = rows.map(name => {
            const row = document.querySelector('[data-hotkey-row="' + name + '"]');
            return { name, row, label: row.querySelector('.text'), key: byId(name + '-hotkey-box'), words: byId(name + '-hotkey-words') };
          });
          for (const item of placed) {
            item.words.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            const w = box(item.words);
            check(item.words.textContent === expected.Words[item.name], item.name + ' shows ' + JSON.stringify(item.words.textContent));
            check(getComputedStyle(item.words).textOverflow !== 'ellipsis', item.name + "'s words are drawn with an ellipsis");
            check(item.words.scrollWidth <= item.words.clientWidth + 1, item.name + "'s words overflow their key");
            const k = box(item.key);
            check(w.left >= k.left - 0.5 && w.right <= k.right + 0.5 && w.top >= k.top - 0.5 && w.bottom <= k.bottom + 0.5, item.name + "'s words leave its box");
            const range = document.createRange();
            range.selectNodeContents(item.words);
            check(clipperOf(range.getBoundingClientRect(), item.words) === '', item.name + "'s words are cut by " + clipperOf(range.getBoundingClientRect(), item.words));
            // Stop stands in the box only while its row waits for a key.
            for (const button of item.key.querySelectorAll('button')) {
              if (!button.hidden && getComputedStyle(button).visibility === 'visible') hitTestable(button, card);
            }
            const lw = widestWholeWord(item.label);
            check(box(item.label).width > lw, item.name + "'s label is narrower than its longest word");
            const lines = lineCount(item.label.querySelector('.title')) + lineCount(item.label.querySelector('.sub'));
            check(lines <= 3, item.name + "'s label takes " + lines + ' lines');
            const style = getComputedStyle(item.row);
            const l = box(item.label);
            const own = Math.max(l.bottom, k.bottom) - Math.min(l.top, k.top) + parseFloat(style.paddingTop) + parseFloat(style.paddingBottom) + parseFloat(style.borderTopWidth);
            check(box(item.row).height <= own + 1, item.name + "'s row is taller than its own words");
          }
          const sideBySide = placed.map(item => box(item.key).left >= box(item.label).right - 0.5);
          const stacked = placed.map(item => box(item.key).top >= box(item.label).bottom - 0.5);
          check(sideBySide.every(Boolean) || stacked.every(Boolean), 'The rows are laid out differently: ' + JSON.stringify({ sideBySide, stacked }));
          if (expected.SideBySide !== null) {
            check(sideBySide.every(Boolean) === expected.SideBySide, 'Expected the labels and keys side by side ' + expected.SideBySide);
          }
          const lefts = placed.map(item => box(item.key).left);
          const widths = placed.map(item => box(item.key).width);
          check(Math.max(...lefts) - Math.min(...lefts) <= 0.5, 'The key boxes start at ' + JSON.stringify(lefts));
          check(Math.max(...widths) - Math.min(...widths) <= 0.5, 'The key boxes are ' + JSON.stringify(widths) + ' wide');
        }

        function inspectSounds(expected) {
          const toggle = byId('mode-sounds-switch');
          const card = toggle.closest('.card');
          const hint = byId('mode-sounds-hint');
          check(card.querySelectorAll('ul, ol, .sound-always, .field').length === 0, 'The Sounds card still lists the sounds');
          check(card.querySelectorAll('.toggle-row').length === 1 && card.querySelectorAll('button, input:not([hidden])').length === 1,
            'The Sounds card holds more than its one switch');
          const lines = [...card.querySelectorAll('p')].filter(p => !p.hidden && p.textContent.trim());
          check(lines.length === 1 && lines[0] === hint, 'The Sounds card has ' + lines.length + ' lines of words');
          const text = hint.textContent;
          for (const sound of ['Translating', 'Pass-through', 'Off', 'Incoming on', 'Incoming off']) {
            check(text.includes(sound), 'The line does not name ' + sound);
          }
          // The switch silences the five, never the warning or the failure sound, and every sound needs the headphones (G30).
          check(/warning and failure sounds play even with these off/i.test(text), 'The line does not say the warning and failure sound keep playing: ' + text);
          check(/headphones only/i.test(text), 'The line does not say the sounds play in the headphones only: ' + text);
          for (const attribute of ['aria-labelledby', 'aria-describedby']) {
            const target = byId(toggle.getAttribute(attribute) || '');
            check(target && target.textContent.trim().length > 0, 'The switch\'s ' + attribute + ' names no text');
          }
          const cards = [...document.querySelectorAll('#hotkeys-view .card')];
          for (const one of cards) {
            for (const other of cards) {
              const a = box(one);
              const b = box(other);
              if (one !== other && a.top < b.bottom && b.top < a.bottom) {
                check(a.height >= Math.max(a.height, b.height) / 2, 'A card beside a taller one leaves its column more than half empty');
              }
            }
          }
          const pane = box(document.querySelector('#hotkeys-view > .page'));
          for (const one of cards) {
            one.scrollIntoView({ block: 'nearest' });
            const c = box(one);
            check(c.height > pane.height || (c.top >= pane.top - 0.5 && c.bottom <= pane.bottom + 0.5), 'A card is not whole once scrolled to');
          }
          check(box(card).height <= expected.MaxHeight, 'The Sounds card is ' + box(card).height + ' tall');
        }

        function inspectPage(expected) {
          const { Action } = expected;
          if (Action === 'dock') {
            const dock = byId('live-transcript-dock');
            const pane = box(document.querySelector('[data-panel]:not([hidden]) > .page'));
            const placed = !isRenderedVisible(dock) ? 'none' : box(dock).left >= pane.right - 1 ? 'beside' : box(dock).top >= pane.bottom - 1 ? 'strip' : 'over';
            check(placed === expected.Dock, 'Expected the transcript dock ' + expected.Dock + ', found ' + placed);
          } else if (Action === 'column') {
            inspectColumn(expected);
          } else if (Action === 'sounds') {
            inspectSounds(expected);
          } else {
            throw new Error('Unknown inspection ' + Action);
          }
        }
        """;
}

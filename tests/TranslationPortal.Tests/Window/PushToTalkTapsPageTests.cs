using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Window.SoundsCardPageTests;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Tap twice to cancel, under the Push-to-talk row on Hotkeys &amp; sounds, in the shipped page with a real pointer and
/// keys against the composed app (G12): it shows only what is saved, on at first, and a refused save leaves it so.
/// </summary>
public sealed class PushToTalkTapsPageTests
{
    private const string Hotkeys = "nav-hotkeys";
    private const string Switch = "push-to-talk-taps-switch";

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_switch_is_operated_by_pointer_and_by_keys_and_shows_what_was_saved(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();

        var states = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
        {
            var seen = new List<bool> { On(page) };
            ClickAt(page, Switch);
            // Asked, not yet answered: the saved value stays shown.
            seen.Add(On(page));
            Answer(app, page);
            seen.Add(On(page));
            page.Evaluate<bool>($"(document.getElementById('{Switch}').focus(), true)");
            page.Key(" ", 0x20);
            Answer(app, page);
            seen.Add(On(page));
            return seen;
        });

        Assert.Equal([true, true, false, true], states);
        Assert.True(app.Settings.Current.PushToTalkTapsCancel);
    }

    [Fact]
    public void A_refused_save_shows_the_saved_value_again()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.PageLoaded();

        var on = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
        {
            using (storage.DenyCreatingFiles())
            {
                ClickAt(page, Switch);
                Answer(app, page);
            }

            return On(page);
        });

        Assert.True(on);
        Assert.True(app.Settings.Current.PushToTalkTapsCancel);
    }

    [Fact]
    public void Turned_off_in_settings_the_page_shows_it_off()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetPushToTalkTapsCancel(false).IsSaved);
        app.PageLoaded();

        var on = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", On);

        Assert.False(on);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_switch_sits_under_push_to_talk_whole_with_its_words_and_takes_the_pointer(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(Hotkeys), Reveal(Switch),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#push-to-talk-taps-label"),
            FitsWithoutClipping("#push-to-talk-taps-hint"),
        ]);

        Assert.Equal("Tap twice to cancel", run.TextOf("push-to-talk-taps-label"));
        var placed = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
            page.Evaluate<double[]>($$"""
                (() => {
                  const control = document.getElementById('{{Switch}}');
                  const row = control.closest('li');
                  control.scrollIntoView({ block: 'center' });
                  const box = control.getBoundingClientRect();
                  const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                  const whole = box.left >= 0 && box.right <= innerWidth && box.top >= 0 && box.bottom <= innerHeight;
                  const after = row.previousElementSibling?.dataset.hotkeyRow === 'push-to-talk' ? 1 : 0;
                  return [box.width, box.height, hit === control && whole ? 1 : 0, after];
                })()
                """));
        Assert.True(placed[0] >= 24 && placed[1] >= 24 && placed[2] == 1, $"The switch is {placed[0]} × {placed[1]} px, reached: {placed[2]}.");
        Assert.Equal(1, placed[3]);
    }

    [Fact]
    public void Checked_it_shows_the_teal_of_the_sounds_switches_beside_it()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
        {
            var colours = new List<string> { Colours(page) };
            ClickAt(page, Switch);
            Answer(app, page);
            colours.Add(Colours(page));
            page.Evaluate<bool>($"(document.getElementById('{Switch}').focus(), true)");
            page.Key(" ", 0x20);
            Answer(app, page);
            colours.Add(Colours(page));
            return colours;
        });

        Assert.Equal(["on teal teal", "off other", "on teal teal"], seen);
    }

    private static bool On(PointerSession page) =>
        page.Evaluate<string>($"document.getElementById('{Switch}').getAttribute('aria-checked')") == "true";

    /// <summary>
    /// The switch's state, and whether its fill and edge are the theme's teal and match the checked Sound effects switch.
    /// </summary>
    private static string Colours(PointerSession page) => page.Evaluate<string>($$"""
        (() => {
          const own = getComputedStyle(document.getElementById('{{Switch}}'));
          const sounds = getComputedStyle(document.getElementById('sound-effects-switch'));
          const probe = document.createElement('span');
          probe.style.cssText = 'background-color: var(--teal-fill); border: 1px solid var(--teal)';
          document.body.append(probe);
          const teal = getComputedStyle(probe);
          const [tealFill, tealEdge] = [teal.backgroundColor, teal.borderTopColor];
          probe.remove();
          if (document.getElementById('sound-effects-switch').getAttribute('aria-checked') !== 'true'
              || sounds.backgroundColor !== tealFill) {
            return 'sound effects not checked teal';
          }
          const on = document.getElementById('{{Switch}}').getAttribute('aria-checked') === 'true';
          const fill = own.backgroundColor === tealFill && own.backgroundColor === sounds.backgroundColor;
          const edge = own.borderTopColor === tealEdge && own.borderTopColor === sounds.borderTopColor;
          return on ? `on ${fill ? 'teal' : own.backgroundColor} ${edge ? 'teal' : own.borderTopColor}`
            : `off ${fill || edge ? 'teal' : 'other'}`;
        })()
        """);
}

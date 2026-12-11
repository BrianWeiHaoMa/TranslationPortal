using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The shell says what is true at a glance: a running headphone test in the header's Outgoing words and in the top band,
/// Off still the pressed mode (G6, G29); the user's own voice reaching the call in the band for as long as the mode is
/// translating (G26); and the docked transcript staying through every change of mode once the run has entries.
/// </summary>
public sealed class TestAndOwnVoiceInShellPageTests
{
    private const string TestWords = "· headphone test · only you hear";

    public enum TestEnd
    {
        TurnedOff,
        Translating,
        HeadphonesUnplugged,
    }

    [Theory]
    [InlineData(TestEnd.TurnedOff)]
    [InlineData(TestEnd.Translating)]
    [InlineData(TestEnd.HeadphonesUnplugged)]
    public void A_running_test_shows_in_the_header_and_band_on_Session_and_Profiles_and_its_end_returns_both(TestEnd end)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        rig.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test","arguments":{}}""");
        rig.WaitForView(view => (bool)view["headphoneTest"]!["active"]!);
        var during = rig.Sent.Count;

        switch (end)
        {
            case TestEnd.TurnedOff:
                rig.PageSays("""{"type":"intent","id":901,"name":"stop-headphone-test","arguments":{}}""");
                break;
            case TestEnd.Translating:
                Assert.True((bool)rig.PageAsks("translating", 2)["accepted"]!);
                break;
            case TestEnd.HeadphonesUnplugged:
                headphones.Remove();
                break;
        }

        rig.Settle();
        rig.WaitForView(view => !(bool)view["headphoneTest"]!["active"]!);
        var afterwards = end == TestEnd.Translating ? "translating" : "off";
        foreach (var view in new[] { "nav-session", "nav-profiles" })
        {
            RunAtCssViewport(1280, 800, [.. rig.Sent.Take(during).Select(Deliver), Click(view),
                Inspect(new { words = TestWords, pressed = "off", band = "test" }),
                .. rig.Sent.Skip(during).Select(Deliver),
                Inspect(new { words = afterwards == "off" ? "· call hears nothing" : "· call hears the translation", pressed = afterwards, band = afterwards == "off" ? "none" : "translating" })],
                InspectShell);
        }
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void The_own_voice_cue_follows_the_mode_and_the_original_volume_and_never_the_held_key(ThemeChoice theme)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 1)["accepted"]!);
        rig.Settle();
        List<PageStep> steps = [.. rig.Sent.Select(Deliver)];
        void Observe(string band)
        {
            rig.Settle();
            steps.Add(Deliver(rig.View.ToJsonString()));
            steps.Add(Inspect(new { band }));
        }

        // Push-to-talk, no key held: the call does not hear the microphone this instant, but the mode carries it.
        Assert.False((bool)rig.View["microphoneMeter"]!["capturing"]!);
        Observe("own-voice");
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(300));
        Observe("own-voice-capturing");
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Observe("own-voice");
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        Observe("translating");
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True((bool)rig.PageAsks("pass-through", 2)["accepted"]!);
        Observe("pass-through");

        RunAtCssViewport(1280, 800, [.. steps], InspectShell);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(776, 468)]
    public void The_dock_stays_through_every_change_of_mode_and_a_control_keeps_its_place_under_the_pointer(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        rig.PageLoaded();
        rig.Settle();
        Assert.True(RunAtCssViewport(width, height, [.. rig.Sent.Select(Deliver), Click("nav-profiles")]).IsHidden("live-transcript-dock"));

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        PageStep[] start = [.. rig.Sent.Select(Deliver), Deliver(Voiced(1)), Deliver(Voiced(2)), Click("nav-profiles")];
        var changes = new List<string[]>();
        foreach (var (key, mode) in new[] { (KeyboardKey.F9, "pass-through"), (KeyboardKey.F7, "off"), (KeyboardKey.F9, "translating") })
        {
            var before = rig.Sent.Count;
            rig.Tap(key);
            Assert.Equal(mode, rig.Mode);
            changes.Add([.. rig.Sent.Skip(before)]);
        }

        var moved = OperateAtCssViewport(width, height, start, "", page =>
        {
            const string Place = "(() => { const box = document.getElementById('new-profile').getBoundingClientRect();"
                + " const dock = document.getElementById('live-transcript-dock');"
                + " return [box.left, box.top, box.width, box.height, dock.hidden ? 0 : 1].join(); })()";
            var at = page.Evaluate<double[]>(
                "(() => { const button = document.getElementById('new-profile'); button.scrollIntoView({ block: 'nearest' });"
                + " const box = button.getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Move(at[0], at[1]);
            var first = page.Evaluate<string>(Place);
            var failures = new List<string>();
            foreach (var change in changes)
            {
                foreach (var message in change)
                {
                    page.Deliver(message);
                }

                var now = page.Evaluate<string>(Place);
                var under = page.Evaluate<string>("document.elementFromPoint(" + at[0] + ", " + at[1] + ")?.closest('button')?.id ?? ''");
                if (now != first || under != "new-profile" || !now.EndsWith(",1", StringComparison.Ordinal))
                {
                    failures.Add(now + " under " + under + " (was " + first + ")");
                }
            }

            return failures;
        });
        Assert.Empty(moved);
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void The_test_words_show_whole_and_turning_the_test_on_and_off_moves_no_header_control(int width, int height, TextSize size)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseTextSize(size).IsSaved);
        rig.PageLoaded();
        List<PageStep> steps = [.. rig.Sent.Select(Deliver), Inspect(new { steady = true })];
        rig.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test","arguments":{}}""");
        rig.WaitForView(view => (bool)view["headphoneTest"]!["active"]!);
        steps.Add(Deliver(rig.View.ToJsonString()));
        steps.Add(Inspect(new { steady = true, words = TestWords }));
        rig.PageSays("""{"type":"intent","id":901,"name":"stop-headphone-test","arguments":{}}""");
        rig.WaitForView(view => !(bool)view["headphoneTest"]!["active"]!);
        steps.Add(Deliver(rig.View.ToJsonString()));
        steps.Add(Inspect(new { steady = true }));

        RunAtCssViewport(width, height, [.. steps, NoHorizontalOverflow()], InspectShell);
    }

    private static string Voiced(int number) =>
        WindowMessages.Entry(new(number, 4, Direction.Outgoing, "左の建物に入った", "She went into the building on the left", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(900), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English));

    // `words`: the header's Outgoing words, shown whole; `pressed`: the one pressed mode; `band`: none, test, translating,
    // own-voice, own-voice-capturing or pass-through, each told by its shape where hue alone would not; `steady`: no header
    // control moves from the last steady step, none overlaps another, and none is cut.
    private const string InspectShell = """
        let geometry;
        function inspectPage({ words, pressed, band, steady }) {
          const fail = (message) => { throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight); };
          const now = document.getElementById('outgoing-now');
          if (words) {
            if (now.textContent !== words) fail('The header says "' + now.textContent + '"');
            if (now.scrollWidth > now.clientWidth + 0.5 || !now.getClientRects().length) fail('The header words are cut: ' + now.scrollWidth + ' > ' + now.clientWidth);
          }
          if (pressed) {
            const shown = [...document.querySelectorAll('.status [data-mode]')].filter((each) => each.getAttribute('aria-pressed') === 'true').map((each) => each.dataset.mode);
            if (JSON.stringify(shown) !== JSON.stringify([pressed])) fail('Pressed: ' + JSON.stringify(shown));
          }
          if (band) {
            const element = document.getElementById('mode-band');
            const style = getComputedStyle(element);
            const resolve = (token) => { const probe = document.createElement('div'); probe.style.backgroundColor = 'var(' + token + ')'; document.body.append(probe); const colour = getComputedStyle(probe).backgroundColor; probe.remove(); return colour; };
            const teal = resolve('--teal-fill');
            const amber = resolve('--amber-fill');
            const height = element.getClientRects().length ? element.getBoundingClientRect().height : 0;
            const image = style.backgroundImage;
            const looks = {
              'none': () => height === 0,
              'test': () => height === 5 && image.startsWith('repeating-linear-gradient(90deg, ' + teal) && image.includes('rgba(0, 0, 0, 0)') && !image.includes(amber),
              'translating': () => height === 5 && image === 'none' && style.backgroundColor === teal,
              'pass-through': () => height === 5 && image === 'none' && style.backgroundColor === amber,
              // A full line on top and a dotted row under it: two rows and gaps, whatever the hues look like.
              'own-voice': () => height === 9 && image.startsWith('linear-gradient(' + teal) && image.includes('repeating-linear-gradient(90deg, ' + amber) && image.includes('rgba(0, 0, 0, 0)')
                && style.backgroundSize.startsWith('100% 5px, 100% 4px'),
              'own-voice-capturing': () => height === 13 && style.backgroundSize.startsWith('100% 9px, 100% 4px') && image.includes(amber),
            };
            if (!looks[band]()) fail('The band is not ' + band + ': ' + height + 'px ' + style.backgroundColor + ' ' + image + ' ' + style.backgroundSize);
          }
          if (steady) {
            const header = document.querySelector('header.status');
            const controls = [...header.querySelectorAll('.seg, .chip, button')].filter((each) => each.getClientRects().length);
            const boxes = controls.map((each) => each.getBoundingClientRect());
            const bounds = header.getBoundingClientRect();
            boxes.forEach((box, index) => {
              if (box.left < bounds.left - 0.5 || box.right > bounds.right + 0.5 || box.top < bounds.top - 0.5 || box.bottom > bounds.bottom + 0.5) fail('#' + controls[index].id + ' is cut by the header');
              boxes.forEach((other, second) => {
                const inside = controls[index].contains(controls[second]) || controls[second].contains(controls[index]);
                if (second > index && !inside && box.left < other.right - 0.5 && other.left < box.right - 0.5 && box.top < other.bottom - 0.5 && other.top < box.bottom - 0.5) {
                  fail('#' + controls[index].id + ' overlaps #' + controls[second].id);
                }
              });
            });
            for (const label of header.querySelectorAll('.status-label')) {
              if (label.getClientRects().length && label.scrollWidth > label.clientWidth + 0.5) fail('A header label is cut: ' + label.textContent);
            }
            const placed = boxes.map((box) => [box.x, box.y, box.width, box.height].join(',')).join(';');
            if (geometry && geometry !== placed) fail('A header control moved');
            geometry = placed;
          }
        }
        """;
}

using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Sounds card on Hotkeys &amp; sounds in the shipped page, operated with a real pointer and keys against the composed
/// app (G30): Sound effects, the cue volume and the three groups each show only what is saved; turning Sound effects off
/// keeps the three as saved and makes them and the volume unusable under a note; a refused save shows the saved value.
/// </summary>
public sealed class SoundsCardPageTests
{
    private const string Hotkeys = "nav-hotkeys";
    private const string Master = "sound-effects-switch";
    private static readonly string[] Groups = ["mode-sounds-switch", "press-sound-switch", "warning-sounds-switch"];

    [Fact]
    public void Sound_effects_off_then_on_keeps_the_groups_as_saved_and_says_why_they_do_not_apply()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetPressSoundSilenced(true).IsSaved);
        app.PageLoaded();

        var states = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
        {
            var seen = new List<CardState> { Read(page) };
            ClickAt(page, Master);
            seen.Add(Read(page));
            Answer(app, page);
            seen.Add(Read(page));
            ClickAt(page, Master);
            Answer(app, page);
            seen.Add(Read(page));
            return seen;
        });

        Assert.Equal(new CardState(true, false, [true, false, true], ["", "", ""], 50, false, true), states[0]);
        // Asked, not yet answered: the saved value stays shown.
        Assert.True(states[1].MasterOn);
        Assert.Equal(new CardState(false, true, [true, false, true], ["true", "true", "true"], 50, true, false), states[2]);
        Assert.Equal(states[0], states[3]);
        Assert.True(app.Settings.Current.PressSoundSilenced);
        Assert.False(app.Settings.Current.ModeSoundsSilenced);
        Assert.False(app.Settings.Current.SoundEffectsSilenced);
    }

    [Fact]
    public void Each_switch_and_the_volume_are_operated_by_pointer_and_by_keys_and_show_what_was_saved()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var states = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
        {
            var seen = new List<CardState>();
            foreach (var group in Groups)
            {
                ClickAt(page, group);
                Answer(app, page);
            }

            seen.Add(Read(page));
            // By keys: Space on a focused switch, then the arrow keys on the volume.
            foreach (var group in Groups)
            {
                page.Evaluate<bool>($"(document.getElementById('{group}').focus(), true)");
                page.Key(" ", 0x20);
                Answer(app, page);
            }

            seen.Add(Read(page));
            ClickAt(page, "cue-volume", fraction: 1.0);
            Answer(app, page);
            seen.Add(Read(page));
            page.Key("ArrowLeft", 0x25);
            Answer(app, page);
            seen.Add(Read(page));
            return seen;
        });

        Assert.Equal([false, false, false], states[0].GroupsOn);
        Assert.Equal([true, true, true], states[1].GroupsOn);
        Assert.Equal(100, states[2].Volume);
        Assert.Equal(95, states[3].Volume);
        Assert.Equal(0.95, app.Settings.Current.CueVolume, 6);
        Assert.False(app.Settings.Current.WarningSoundsSilenced);
    }

    [Fact]
    public void A_refused_save_shows_the_saved_value_again()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.PageLoaded();

        var states = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
        {
            using (storage.DenyCreatingFiles())
            {
                ClickAt(page, "warning-sounds-switch");
                Answer(app, page);
                ClickAt(page, "cue-volume", fraction: 0.0);
                Answer(app, page);
            }

            return Read(page);
        });

        Assert.Equal([true, true, true], states.GroupsOn);
        Assert.Equal(50, states.Volume);
        Assert.False(app.Settings.Current.WarningSoundsSilenced);
        Assert.Equal(SettingsRules.DefaultCueVolume, app.Settings.Current.CueVolume);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.05")]
    [InlineData("1.2")]
    [InlineData("NaN")]
    [InlineData("loud")]
    public void An_intent_with_a_volume_outside_its_range_is_refused_and_changes_nothing(string value)
    {
        using var app = new AppRig();
        app.PageLoaded();

        var answer = app.PageAsks(900, "set-cue-volume", new JsonObject { ["value"] = value });

        Assert.False((bool)answer["accepted"]!);
        Assert.Equal(SettingsRules.DefaultCueVolume, app.Settings.Current.CueVolume);
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard, false)]
    [InlineData(776, 468, TextSize.Standard, true)]
    [InlineData(819, 512, TextSize.Larger, false)]
    [InlineData(819, 512, TextSize.Larger, true)]
    public void The_cards_controls_show_whole_with_their_labels_and_nothing_overflows(int width, int height, TextSize size, bool silenced)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        Assert.True(app.Settings.SetSoundEffectsSilenced(silenced).IsSaved);
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(Hotkeys), Reveal("warning-sounds-switch"),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#sounds-title"),
            FitsWithoutClipping("#sound-effects-label"),
            FitsWithoutClipping("#cue-volume-label"),
            FitsWithoutClipping("#mode-sounds-label"),
            FitsWithoutClipping("#press-sound-label"),
            FitsWithoutClipping("#warning-sounds-label"),
        ]);

        Assert.Equal("Sound effects", run.TextOf("sound-effects-label"));
        Assert.Equal("Cue volume", run.TextOf("cue-volume-label"));
        Assert.Equal(silenced, !run.IsHidden("sounds-off-note"));
        var sizes = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click(Hotkeys)], "", page =>
            page.Evaluate<double[][]>("""
                [...document.querySelectorAll('.sounds-card .switch-track, .sounds-card .slider-range')].map((control) => {
                  control.scrollIntoView({ block: 'center' });
                  const box = control.getBoundingClientRect();
                  const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                  const whole = box.left >= 0 && box.right <= innerWidth && box.top >= 0 && box.bottom <= innerHeight;
                  return [box.width, box.height, hit === control && whole ? 1 : 0];
                })
                """));
        Assert.Equal(5, sizes.Length);
        // Each control, scrolled to, is whole in the window, takes the pointer at its middle, and is at least 24 px each way.
        Assert.All(sizes, size => Assert.True(size[0] >= 24 && size[1] >= 24 && size[2] == 1, $"A control is {size[0]} × {size[1]} px, reached: {size[2]}."));
    }

    private sealed record CardState(bool MasterOn, bool NoteShown, bool[] GroupsOn, string[] GroupsDisabled, int Volume, bool VolumeDisabled, bool Usable)
    {
        public bool Equals(CardState? other) => other is not null && MasterOn == other.MasterOn && NoteShown == other.NoteShown
            && GroupsOn.SequenceEqual(other.GroupsOn) && GroupsDisabled.SequenceEqual(other.GroupsDisabled) && Volume == other.Volume
            && VolumeDisabled == other.VolumeDisabled && Usable == other.Usable;

        public override int GetHashCode() => HashCode.Combine(MasterOn, NoteShown, Volume, VolumeDisabled, Usable);

        public override string ToString() =>
            $"master {MasterOn}, note {NoteShown}, groups [{string.Join(",", GroupsOn)}] disabled [{string.Join(",", GroupsDisabled)}], volume {Volume} disabled {VolumeDisabled}, usable {Usable}";
    }

    private static CardState Read(PointerSession page)
    {
        var state = page.Evaluate<JsonObject>($$"""
            (() => {
              const byId = (id) => document.getElementById(id);
              const groups = {{JsonSerializer.Serialize(Groups)}}.map(byId);
              return {
                masterOn: byId('{{Master}}').getAttribute('aria-checked') === 'true',
                noteShown: !byId('sounds-off-note').hidden,
                groupsOn: groups.map((group) => group.getAttribute('aria-checked') === 'true'),
                groupsDisabled: groups.map((group) => group.disabled ? 'true' : ''),
                volume: Number(byId('cue-volume').value),
                readout: byId('cue-volume-value').textContent,
                volumeDisabled: byId('cue-volume').disabled,
                usable: groups.every((group) => !group.disabled) && !byId('cue-volume').disabled,
              };
            })()
            """);
        Assert.Equal($"{(int)state["volume"]!}%", (string?)state["readout"]);
        return new CardState((bool)state["masterOn"]!, (bool)state["noteShown"]!,
            [.. state["groupsOn"]!.AsArray().Select(node => (bool)node!)], [.. state["groupsDisabled"]!.AsArray().Select(node => (string)node!)],
            (int)state["volume"]!, (bool)state["volumeDisabled"]!, (bool)state["usable"]!);
    }

    /// <summary>A real click on the control, at its middle or at a fraction of its width.</summary>
    internal static void ClickAt(PointerSession page, string id, double fraction = 0.5)
    {
        var box = page.Evaluate<double[]>($$"""
            (() => {
              const control = document.getElementById('{{id}}');
              control.scrollIntoView({ block: 'center' });
              const box = control.getBoundingClientRect();
              return [box.left, box.top, box.width, box.height];
            })()
            """);
        var (x, y) = (box[0] + Math.Clamp(box[2] * fraction, 1, box[2] - 1), box[1] + box[3] / 2);
        page.Move(x, y);
        page.Press(x, y);
        page.Release(x, y);
    }

    /// <summary>Hands the app the page's newest intent, then hands the page everything the app said back.</summary>
    internal static void Answer(AppRig app, PointerSession page)
    {
        var intents = page.Evaluate<string[]>("window.standInPosted").Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(message => (string?)message["type"] == WindowMessages.IntentType).ToList();
        var answered = page.Evaluate<int>("window.soundsCardAnswered ?? 0");
        Assert.True(intents.Count == answered + 1, $"The page asked {intents.Count - answered} new intents, not one.");
        page.Evaluate<bool>($"(window.soundsCardAnswered = {intents.Count}, true)");
        var intent = intents[^1];
        var at = app.Sent.Count;
        app.PageSays(intent.ToJsonString());
        app.Settle();
        foreach (var message in app.Sent.Skip(at))
        {
            page.Evaluate<bool>($"(window.chrome.webview.dispatchEvent(new MessageEvent('message', {{ data: {message} }})), true)");
        }
    }
}

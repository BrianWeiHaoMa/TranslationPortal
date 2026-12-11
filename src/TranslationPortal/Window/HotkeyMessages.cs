using System.Text.Json.Nodes;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The Hotkeys &amp; sounds view's message to the page, beside <see cref="WindowMessages"/>: <c>hotkeys</c>, with each
/// hotkey's name, label, words (null while unassigned) and whether it can be cleared; the hotkey waiting for its
/// combination; the last assignment if it was refused, with the hotkey it concerns and its occurrence; an accepted
/// assignment's words, on the one message that confirms it; and whether the mode sounds are silenced (G11, G30).
/// </summary>
internal static class HotkeyMessages
{
    public const string HotkeysType = "hotkeys";

    // The page's hotkey identifiers in the view's order.
    private static readonly (HotkeyAction Action, string Name)[] Rows =
    [
        (HotkeyAction.PushToTalk, "push-to-talk"),
        (HotkeyAction.PassThrough, "pass-through"),
        (HotkeyAction.Off, "off"),
        (HotkeyAction.Cancel, "cancel"),
        (HotkeyAction.Incoming, "incoming"),
    ];

    public static bool TryParseAction(string? name, out HotkeyAction action)
    {
        foreach (var row in Rows)
        {
            if (row.Name == name)
            {
                action = row.Action;
                return true;
            }
        }

        action = default;
        return false;
    }

    public static string Name(HotkeyAction action) => Rows.First(row => row.Action == action).Name;

    /// <summary>The hotkey's name within a sentence, as "the off hotkey".</summary>
    public static string Label(HotkeyAction action) => action == HotkeyAction.PassThrough ? Hotkey.TranslateOnOffLabel : Name(action);

    public static string Capitalized(HotkeyAction action)
    {
        var label = Label(action);
        return char.ToUpperInvariant(label[0]) + label[1..];
    }

    public static string Hotkeys(HotkeysState state, Func<Hotkey, string> say, string? confirmation = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(say);
        var rows = new JsonArray();
        foreach (var row in Rows)
        {
            rows.Add(new JsonObject
            {
                ["hotkey"] = row.Name,
                ["label"] = Capitalized(row.Action),
                ["words"] = state.Document.Hotkeys.TryGetValue(row.Action, out var hotkey) ? say(hotkey) : null,
                ["clearable"] = SettingsStore.CanClearHotkey(row.Action),
            });
        }

        return new JsonObject
        {
            ["type"] = HotkeysType,
            ["rows"] = rows,
            ["waiting"] = state.Waiting is { } waiting ? Name(waiting) : null,
            ["refusal"] = state.Refusal is not { } refusal ? null : new JsonObject
            {
                ["hotkey"] = Name(refusal.Hotkey),
                ["text"] = refusal.Words,
                ["occurrence"] = refusal.Occurrence,
            },
            ["confirmation"] = confirmation,
            ["modeSoundsSilenced"] = state.Document.ModeSoundsSilenced,
            ["soundEffectsSilenced"] = state.Document.SoundEffectsSilenced,
            ["pressSoundSilenced"] = state.Document.PressSoundSilenced,
            ["warningSoundsSilenced"] = state.Document.WarningSoundsSilenced,
            ["cueVolume"] = state.Document.CueVolume,
            ["cueVolumeMin"] = SettingsRules.MinCueVolume,
            ["cueVolumeMax"] = SettingsRules.MaxCueVolume,
        }.ToJsonString();
    }
}

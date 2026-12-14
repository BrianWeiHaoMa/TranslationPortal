using System.Text.Json.Nodes;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The Hotkeys &amp; sounds view's message to the page, beside <see cref="WindowMessages"/>: <c>hotkeys</c>, with each
/// hotkey's name, label, words (null while unassigned), whether it can be cleared, and the line its row carries about
/// what its key still does in other programs (null for none); the hotkey waiting for its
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
        (HotkeyAction.ClearConversation, "clear-conversation"),
        (HotkeyAction.Replay, "replay"),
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
    public static string Label(HotkeyAction action) => action switch
    {
        HotkeyAction.PassThrough => Hotkey.TranslateOnOffLabel,
        HotkeyAction.ClearConversation => "clear conversation memory",
        _ => Name(action),
    };

    public static string Capitalized(HotkeyAction action)
    {
        var label = Label(action);
        return char.ToUpperInvariant(label[0]) + label[1..];
    }

    /// <summary>The line a row carries about what its hotkey still does in other programs, or null.</summary>
    public static string? Note(Hotkey hotkey) => hotkey.IsButton ? ButtonNote : TypingKeys.Types(hotkey) ? TypingNote : null;

    internal const string TypingNote = "This key still types in other programs.";

    // Hotkeys takes no click from the focused program (S3): a side button still goes back in a browser.
    internal const string ButtonNote = "This button still does its usual job in other programs.";

    public static string Hotkeys(HotkeysState state, Func<Hotkey, string> say, string? confirmation = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(say);
        var rows = new JsonArray();
        foreach (var row in Rows)
        {
            var assigned = state.Document.Hotkeys.TryGetValue(row.Action, out var hotkey);
            rows.Add(new JsonObject
            {
                ["hotkey"] = row.Name,
                ["label"] = Capitalized(row.Action),
                ["words"] = assigned ? say(hotkey) : null,
                ["clearable"] = SettingsStore.CanClearHotkey(row.Action),
                ["note"] = assigned ? Note(hotkey) : null,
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
            ["cueVolumeDefault"] = SettingsRules.DefaultCueVolume,
            ["pushToTalkTapsCancel"] = state.Document.PushToTalkTapsCancel,
        }.ToJsonString();
    }
}

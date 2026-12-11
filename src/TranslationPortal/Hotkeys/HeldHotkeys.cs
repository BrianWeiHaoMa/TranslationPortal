using System.Collections.Immutable;
using System.Numerics;
using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>
/// Which assigned hotkeys are held, from the keys and mouse buttons going down and up (Composition Hotkeys): a hotkey is
/// pressed when its key or button and all its modifiers come to be down, whichever went down last and whatever else is
/// down, and released when any of them is let go. A button is matched as a key that is no modifier is. A key's own
/// modifier never counts toward its own hotkey. Not thread-safe: <see cref="HotkeysPart"/> serializes every call.
/// </summary>
internal sealed class HeldHotkeys
{
    // In the order they went down.
    private readonly List<KeyIdentity> down = [];

    // Keys down that start no hotkey until they go up and down again: keys newly assigned while down, and keys down when
    // an ask ended, so a hotkey is pressed only by keys going down while it is assigned and acting.
    private readonly HashSet<KeyIdentity> spent = [];

    // The held hotkeys, in the order they were pressed, each with its own key.
    private readonly List<(KeyIdentity Key, HotkeyAction Action, Hotkey Hotkey)> held = [];

    private ImmutableDictionary<HotkeyAction, Hotkey> assigned = ImmutableDictionary<HotkeyAction, Hotkey>.Empty;
    private bool asking;

    // While asked: the modifier key that went down last, and the other modifiers then down; the combination if it is
    // let go before a key that is no modifier goes down, whatever went up first.
    private (KeyIdentity Key, HotkeyModifiers Others)? loneModifier;

    public delegate void Report(HotkeyAction hotkey, KeyMotion motion);

    /// <summary>
    /// Takes the assignments of a saved document. A held hotkey whose action is now unassigned or assigned another
    /// combination is released; a key already down that a changed assignment names starts nothing until pressed again.
    /// </summary>
    public void Assign(ImmutableDictionary<HotkeyAction, Hotkey> hotkeys, Report report)
    {
        foreach (var entry in held.ToList())
        {
            if (!hotkeys.TryGetValue(entry.Action, out var now) || now != entry.Hotkey)
            {
                held.Remove(entry);
                report(entry.Action, KeyMotion.Release);
            }
        }

        foreach (var (action, hotkey) in hotkeys)
        {
            if (!assigned.TryGetValue(action, out var was) || was != hotkey)
            {
                var key = KeyIdentity.Of(hotkey);
                if (down.Contains(key) && !held.Any(entry => entry.Key == key))
                {
                    spent.Add(key);
                }
            }
        }

        assigned = hotkeys;
    }

    /// <summary>Starts reporting each combination instead of acting: every held hotkey is released.</summary>
    public void BeginAsking(Report report)
    {
        ReleaseAll(report);
        asking = true;
        loneModifier = null;
    }

    /// <summary>Releases every held hotkey; keys down now start nothing until pressed again.</summary>
    public void ReleaseAll(Report report)
    {
        foreach (var entry in held.ToList())
        {
            held.Remove(entry);
            report(entry.Action, KeyMotion.Release);
        }

        SpendAll();
    }

    /// <summary>Stops asking, so hotkeys act again; keys down now start nothing until pressed again.</summary>
    public void EndAsking()
    {
        asking = false;
        loneModifier = null;
        SpendAll();
    }

    /// <summary>
    /// Takes one stroke, reporting each hotkey it presses or releases; while asked, returns the combination it
    /// completes, if any, and goes on asking for the next until <see cref="EndAsking"/>.
    /// </summary>
    public Hotkey? Take(KeyStroke stroke, Report report)
    {
        var key = KeyIdentity.Of(stroke);
        if (!key.Names)
        {
            return null;
        }

        return stroke.IsDown ? GoDown(key, report) : GoUp(key, report);
    }

    private Hotkey? GoDown(KeyIdentity key, Report report)
    {
        if (down.Contains(key))
        {
            // The keyboard's auto-repeat.
            return null;
        }

        down.Add(key);
        if (asking)
        {
            if (key.Modifier == HotkeyModifiers.None)
            {
                return Complete(key.With(ModifiersDown()));
            }

            loneModifier = (key, ModifiersDown(except: key));
            return null;
        }

        foreach (var candidate in down.ToList())
        {
            if (spent.Contains(candidate))
            {
                continue;
            }

            // What this key going down made held on the candidate: before it, the candidate was not down (when it is
            // the key) or had the modifiers of every other key but this one.
            var before = candidate == key ? [] : Matching(candidate, ModifiersDown(except: candidate, alsoExcept: key)).ToHashSet();
            if (Meant(Matching(candidate, ModifiersDown(except: candidate)).Where(entry => !before.Contains(entry))) is { } meant
                && !held.Any(entry => entry.Action == meant.Action))
            {
                held.Add((candidate, meant.Action, meant.Hotkey));
                report(meant.Action, KeyMotion.Press);
            }
        }

        return null;
    }

    private Hotkey? GoUp(KeyIdentity key, Report report)
    {
        if (!down.Remove(key))
        {
            // Down since before the start: nothing was pressed by it.
            return null;
        }

        spent.Remove(key);
        if (asking)
        {
            if (loneModifier is { } lone && lone.Key == key)
            {
                return Complete(key.With(lone.Others));
            }

            return null;
        }

        foreach (var entry in held.ToList())
        {
            if (entry.Key == key || (entry.Hotkey.Modifiers & ~ModifiersDown(except: entry.Key)) != 0)
            {
                held.Remove(entry);
                report(entry.Action, KeyMotion.Release);
            }
        }

        return null;
    }

    /// <summary>The assigned hotkeys on <paramref name="key"/> whose modifiers are all among <paramref name="modifiers"/>.</summary>
    private IEnumerable<(HotkeyAction Action, Hotkey Hotkey)> Matching(KeyIdentity key, HotkeyModifiers modifiers) =>
        assigned
            .Where(entry => KeyIdentity.Of(entry.Value) == key && (entry.Value.Modifiers & ~modifiers) == 0)
            .Select(entry => (entry.Key, entry.Value));

    /// <summary>
    /// Of hotkeys on one key that became held together, the one meant: the one with the most modifiers, so with Ctrl
    /// down F8 going down means Ctrl+F8 and not F8 as well; ties go to the first action.
    /// </summary>
    private static (HotkeyAction Action, Hotkey Hotkey)? Meant(IEnumerable<(HotkeyAction Action, Hotkey Hotkey)> together) =>
        together
            .OrderByDescending(entry => BitOperations.PopCount((uint)entry.Hotkey.Modifiers))
            .ThenBy(entry => entry.Action)
            .Cast<(HotkeyAction Action, Hotkey Hotkey)?>()
            .FirstOrDefault();

    private Hotkey Complete(Hotkey combination)
    {
        // A modifier still down after the combination makes no combination of its own when it comes up.
        loneModifier = null;
        return combination;
    }

    private void SpendAll() => spent.UnionWith(down);

    private HotkeyModifiers ModifiersDown(KeyIdentity? except = null, KeyIdentity? alsoExcept = null)
    {
        var modifiers = HotkeyModifiers.None;
        foreach (var key in down)
        {
            if (key != except && key != alsoExcept)
            {
                modifiers |= key.Modifier;
            }
        }

        return modifiers;
    }
}

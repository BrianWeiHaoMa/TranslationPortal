namespace TranslationPortal.Directions;

/// <summary>A hotkey becoming held, or one of its keys let go.</summary>
public enum KeyMotion
{
    Press,
    Release,
}

/// <summary>What the page asks of Directions: a name with arguments.</summary>
public sealed record Intent(string Name, IReadOnlyDictionary<string, string> Arguments)
{
    /// <summary>Switch the outgoing direction to the mode named by the <c>mode</c> argument: <c>off</c>, <c>pass-through</c>, or <c>translating</c>.</summary>
    public const string OutgoingModeName = "outgoing-mode";

    public static Intent SwitchOutgoing(OutgoingMode mode) =>
        new(OutgoingModeName, new Dictionary<string, string> { ["mode"] = OutgoingModeNames.Name(mode) });
}

/// <summary>An intent accepted, or refused with a reason.</summary>
public sealed record IntentAnswer(bool Accepted, string? Reason)
{
    public static readonly IntentAnswer Yes = new(true, null);

    public static IntentAnswer No(string reason) => new(false, reason);
}

public static class OutgoingModeNames
{
    // The one table of the names intents use.
    private static readonly (OutgoingMode Value, string Name)[] Table =
    [
        (OutgoingMode.Off, "off"),
        (OutgoingMode.PassThrough, "pass-through"),
        (OutgoingMode.Translating, "translating"),
    ];

    public static string Name(OutgoingMode mode) =>
        Table.FirstOrDefault(entry => entry.Value == mode).Name
        ?? throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a known value.");

    public static bool TryParse(string? name, out OutgoingMode mode)
    {
        foreach (var entry in Table)
        {
            if (entry.Name == name)
            {
                mode = entry.Value;
                return true;
            }
        }

        mode = default;
        return false;
    }
}

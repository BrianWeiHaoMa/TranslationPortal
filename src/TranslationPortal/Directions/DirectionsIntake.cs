namespace TranslationPortal.Directions;

/// <summary>What the page asks of the app: a name with arguments.</summary>
public sealed record Intent(string Name, IReadOnlyDictionary<string, string> Arguments)
{
    /// <summary>Switch the outgoing direction to the mode named by the <c>mode</c> argument: <c>off</c>, <c>pass-through</c>, or <c>translating</c>.</summary>
    public const string OutgoingModeName = "outgoing-mode";

    /// <summary>Switch the incoming direction on or off: <c>mode</c> argument is <c>on</c> or <c>off</c>.</summary>
    public const string IncomingModeName = "incoming-mode";

    /// <summary>Cancel as the cancel hotkey does (G12): no arguments.</summary>
    public const string CancelName = "cancel";

    /// <summary>Play the test sound on the chosen headphones (G33): no arguments.</summary>
    public const string PlayHeadphoneTestName = "play-headphone-test";

    /// <summary>Turn the headphone test on (G29), with no arguments.</summary>
    public const string StartHeadphoneTestName = "start-headphone-test";

    /// <summary>Turn the headphone test off (G29), with no arguments.</summary>
    public const string StopHeadphoneTestName = "stop-headphone-test";

    internal const string EmptyConversationName = "empty-conversation";

    /// <summary>Remove one utterance from the recent conversation (G24) by its entry's <c>number</c>, leaving its transcript entry.</summary>
    internal const string ForgetConversationEntryName = "forget-conversation-entry";

    internal const string ForgetConversationEntryNumber = "number";

    /// <summary>Replay entry <c>number</c> in the headphones from its start (G18), or with <c>stop</c> <c>"true"</c> stop it if it is replaying.</summary>
    internal const string ReplayEntryName = "replay-entry";

    internal const string ReplayEntryNumber = "number";

    internal const string ReplayEntryStop = "stop";

    /// <summary>
    /// Clear the transcript's finished entries (G18), with no arguments, or with <c>emptyConversation</c> <c>"true"</c>
    /// to empty the recent conversation in the same act (G24).
    /// </summary>
    internal const string ClearTranscriptName = "clear-transcript";

    /// <summary>Play one cue on the headphones at the saved cue volume (G30), with no arguments.</summary>
    internal const string PreviewCueVolumeName = "preview-cue-volume";

    /// <summary>Speak the one line of <c>text</c> the user typed as an outgoing utterance (G7, G29).</summary>
    internal const string SayTextName = "say-text";

    internal const string SayTextText = "text";

    /// <summary>Present as <c>"true"</c> when the page sent the line from a headphone test, which never reaches a call.</summary>
    internal const string SayTextTest = "test";

    /// <summary>Play a sample of the voice named by <c>voice</c>, of the <c>engine</c> the page lists, for <c>language</c> (G29).</summary>
    public const string SampleVoiceName = "sample-voice";

    public static Intent SwitchOutgoing(OutgoingMode mode) =>
        new(OutgoingModeName, new Dictionary<string, string> { ["mode"] = OutgoingModeNames.Name(mode) });

    public static Intent SwitchIncoming(bool on) =>
        new(IncomingModeName, new Dictionary<string, string> { ["mode"] = on ? "on" : "off" });

    public static Intent Cancel() => new(CancelName, new Dictionary<string, string>());
}

/// <summary>An intent accepted, or refused with a reason.</summary>
public sealed record IntentAnswer(bool Accepted, string? Reason)
{
    public static readonly IntentAnswer Yes = new(true, null);

    internal bool CoveredBySetback { get; init; }

    // A stale pick concerns the control's current visit. A failed settings write stays until a successful save.
    internal bool VisitOnly { get; init; }

    /// <summary>The selection an accepted save confirms, for joining its confirmation to what it caused.</summary>
    internal string? Subject { get; init; }

    public static IntentAnswer No(string reason) => new(false, reason);

    internal static IntentAnswer WithSetback(string reason) => new(false, reason) { CoveredBySetback = true };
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

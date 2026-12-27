using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// Outstanding settings failures, retained across page loads until the same operation succeeds. A confirmation is told
/// once, to the page that made the save, and never kept: a reloaded page shows none for a save made before it.
/// </summary>
internal sealed class SaveFeedback
{
    private readonly Dictionary<string, (string Reason, string Occurrence)> refusals = new(StringComparer.Ordinal);
    private long nextOccurrence;

    /// <summary>The confirmation of an accepted save whose answer carries no words of its own.</summary>
    public const string ChangeSaved = "Change saved.";

    public bool HasRefusals => refusals.Count != 0;

    public void Remember(string operation, IntentAnswer answer)
    {
        if (answer.Accepted)
        {
            refusals.Remove(operation);
            // Either individual choice retires the one-shot shortcut, which requires both choices to be empty.
            if (operation is SettingsIntents.ChooseMicrophoneName or SettingsIntents.ChooseHeadphonesName)
            {
                refusals.Remove(SettingsIntents.UseDefaultsName);
            }
            else if (operation == SettingsIntents.UseDefaultsName)
            {
                refusals.Remove(SettingsIntents.ChooseMicrophoneName);
                refusals.Remove(SettingsIntents.ChooseHeadphonesName);
            }
        }
        else if (!answer.VisitOnly)
        {
            refusals[operation] = (answer.Reason!, $"save-{++nextOccurrence}");
        }
    }

    /// <summary>The standing refusals, with <paramref name="confirmation"/> only on the message that answers that save.</summary>
    public string Message(CallAppView? callApp, string? confirmation = null, string? confirmationSubject = null, long? refusedRequest = null)
    {
        IEnumerable<(string Reason, string Occurrence)> active = refusals.Values;
        if (callApp?.RelocationSaveFailure is { } reason)
        {
            active = active.Append((reason, $"relocation-{callApp.RelocationFailureOccurrence}"));
        }

        return WindowMessages.SaveFeedback(active, confirmation, confirmationSubject, refusedRequest);
    }
}

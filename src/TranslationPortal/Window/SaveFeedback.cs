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
    private (string Operation, IntentAnswer Answer)? shownByPage;

    /// <summary>The confirmation of an accepted save whose answer carries no words of its own.</summary>
    public const string ChangeSaved = "Change saved.";

    public bool HasRefusals => refusals.Count != 0;

    /// <summary>
    /// A failed save the page that asked shows beside its own control: it stands here only once that page is gone, so it
    /// is told in one place. Whether the standing refusals changed.
    /// </summary>
    public bool RememberShown(string operation, IntentAnswer answer)
    {
        if (!answer.Accepted && answer.VisitOnly)
        {
            return false;
        }

        shownByPage = answer.Accepted ? null : (operation, answer);
        return refusals.Remove(operation);
    }

    /// <summary>A page has loaded: what only the earlier one showed stands from now on.</summary>
    public void PageLoaded()
    {
        if (shownByPage is var (operation, answer))
        {
            shownByPage = null;
            Remember(operation, answer);
        }
    }

    public void Remember(string operation, IntentAnswer answer)
    {
        if (answer.Accepted)
        {
            refusals.Remove(operation);
            if (operation == SettingsIntents.OutgoingVoiceVolumeName)
            {
                // The user has since chosen the level Match my volume could not save.
                refusals.Remove(VolumeMatchIntents.Name);
                shownByPage = null;
            }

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

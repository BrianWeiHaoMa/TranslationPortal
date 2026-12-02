using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>Outstanding settings failures, retained across page loads until the same operation succeeds.</summary>
internal sealed class SaveFeedback
{
    private readonly Dictionary<string, (string Reason, string Occurrence)> refusals = new(StringComparer.Ordinal);
    private long nextOccurrence;
    private string? confirmation;

    public bool HasFeedback => refusals.Count != 0 || confirmation is not null;

    public void Remember(string operation, IntentAnswer answer)
    {
        confirmation = answer.Accepted ? answer.Reason : null;
        if (answer.Accepted)
        {
            refusals.Remove(operation);
        }
        else
        {
            refusals[operation] = (answer.Reason!, $"save-{++nextOccurrence}");
        }
    }

    public string Message(CallAppView? callApp)
    {
        IEnumerable<(string Reason, string Occurrence)> active = refusals.Values;
        if (callApp?.RelocationSaveFailure is { } reason)
        {
            active = active.Append((reason, $"relocation-{callApp.RelocationFailureOccurrence}"));
        }

        return WindowMessages.SaveFeedback(active, confirmation);
    }
}

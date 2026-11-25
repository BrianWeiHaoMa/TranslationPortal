using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>Choices in force at a press, including a keyboard report handed in after the choices changed.</summary>
internal sealed class OutgoingStamps
{
    private readonly List<(Instant Since, UtteranceStamp? Stamp)> history = [];

    public void Reset() => history.Clear();

    public void Remember(Instant since, UtteranceStamp? stamp)
    {
        if (history.Count == 0 || history[^1].Stamp != stamp)
        {
            history.Add((since, stamp));
        }
    }

    public UtteranceStamp? AtPress(Instant press)
    {
        var index = history.FindLastIndex(choice => choice.Since <= press);
        if (index < 0)
        {
            return null;
        }

        // Hotkeys hands reports in order, so an earlier snapshot cannot govern a later press.
        var stamp = history[index].Stamp;
        history.RemoveRange(0, index);
        return stamp;
    }
}

public sealed partial class DirectionsPart
{
    private void RememberOutgoingStamp(Instant at)
    {
        if (mode != OutgoingMode.Translating && headphoneTestArmedAt is null)
        {
            return;
        }

        var facts = Facts();
        var stamp = facts is { Engine: { } engine, Profile: { } profile } && engine.Languages.Contains(profile.CallLanguage)
            ? UtteranceStamp.Take(document!, engine, profile, failedPreparation)
            : null;
        // Readiness controls the live route. Even missing choices end the preceding stamp's interval.
        stamps.Remember(at, stamp);
    }
}

using System.Runtime.ExceptionServices;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Ordered cleanup that attempts every step even when the check or an earlier step failed, and loses no failure: the
/// check's own comes first, then each step's.
/// </summary>
internal static class Cleanup
{
    /// <summary>Runs every step in order; throws as <see cref="After"/> does.</summary>
    public static void All(params Action[] steps) => After(() => { }, steps);

    /// <summary>
    /// Runs <paramref name="body"/>, then every step in order whatever failed before it. A single failure is rethrown as
    /// it was; several become one <see cref="AggregateException"/>, the body's first.
    /// </summary>
    public static void After(Action body, params Action[] steps)
    {
        var failures = new List<ExceptionDispatchInfo>();
        foreach (var step in (Action[])[body, .. steps])
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                failures.Add(ExceptionDispatchInfo.Capture(e));
            }
        }

        if (failures.Count == 1)
        {
            failures[0].Throw();
        }

        if (failures.Count > 1)
        {
            throw new AggregateException("A check failed and so did its cleanup, or several cleanup steps failed.", failures.Select(f => f.SourceException));
        }
    }
}

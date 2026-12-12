using System.Diagnostics;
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

    /// <summary>As <see cref="After(Action, Action[])"/>, returning what <paramref name="body"/> returned when nothing failed.</summary>
    public static T After<T>(Func<T> body, params Action[] steps)
    {
        T result = default!;
        After(() => { result = body(); }, steps);
        return result;
    }

    /// <summary>As <see cref="After(Action, Action[])"/>, for a body that waits.</summary>
    public static async Task AfterAsync(Func<Task> body, params Action[] steps)
    {
        ExceptionDispatchInfo? failure = null;
        try
        {
            await body();
        }
        catch (Exception e)
        {
            failure = ExceptionDispatchInfo.Capture(e);
        }

        After(() => failure?.Throw(), steps);
    }
}

/// <summary>
/// The cleanup of what a rig or check has acquired so far, each step registered as its resource is acquired and run
/// last first, so a constructor failing midway undoes exactly what it had done.
/// </summary>
internal sealed class CleanupSteps
{
    private readonly Lock steps = new();
    private readonly List<Action> registered = [];

    /// <summary>Registers <paramref name="step"/> to run before every step registered earlier.</summary>
    public void Add(Action step)
    {
        lock (steps)
        {
            registered.Add(step);
        }
    }

    /// <summary>Registers disposing <paramref name="resource"/> and returns it.</summary>
    public T Own<T>(T resource)
        where T : IDisposable
    {
        Add(resource.Dispose);
        return resource;
    }

    /// <summary>Runs every registered step once, last registered first; throws as <see cref="Cleanup.All"/> does.</summary>
    public void Run()
    {
        Action[] due;
        lock (steps)
        {
            due = [.. Enumerable.Reverse(registered)];
            registered.Clear();
        }

        Cleanup.All(due);
    }

    /// <summary>For a constructor that failed with <paramref name="failure"/>: runs every step, then throws that failure first.</summary>
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    public void RollBack(Exception failure)
    {
        Cleanup.After(() => ExceptionDispatchInfo.Throw(failure), Run);
        throw new UnreachableException();
    }
}

using System.Collections.Immutable;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

internal sealed record CallAppEvaluation(
    CallAppState State,
    ImmutableArray<ProcessIdentity> Roots,
    string? RelocationPath);

internal sealed record CallAppListing(ImmutableArray<CallAppChoice> Selectable, ImmutableArray<CallAppChoice> Unverified, bool VerificationFailed)
{
    public static readonly CallAppListing Empty = new([], [], false);
}

/// <summary>One snapshot judges each executable identity as a whole, for both pickers and capture (G13, G14, G21).</summary>
internal sealed class CallAppProcesses
{
    private readonly Dictionary<int, RunningProcess> byId;
    private readonly HashSet<int> selfAncestors = [];
    private readonly bool selfVerified;
    private readonly IReadOnlyList<RunningProcess> processes;
    private readonly HashSet<string> conflictingPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Path, string Product, string Company), List<RunningProcess>> matches = [];

    public CallAppProcesses(IReadOnlyList<RunningProcess>? snapshot, int currentProcessId)
    {
        processes = snapshot ?? [];
        byId = IndexById(processes);
        selfVerified = byId.TryGetValue(currentProcessId, out var self)
            && TryCollectAncestors(byId, self, out selfAncestors);
        var selfDescendants = FindDescendants(processes, byId, currentProcessId);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in processes)
        {
            if (process.ProcessId == currentProcessId
                || selfDescendants.Contains(process.ProcessId)
                || process.ExecutablePath is not { Length: > 0 } path
                || IsSamePath(path, self?.ExecutablePath))
            {
                continue;
            }

            var key = (path.ToUpperInvariant(), process.ProductName, process.CompanyName);
            if (!matches.TryGetValue(key, out var group))
            {
                matches.Add(key, group = []);
                // Windows reads version names from the file at this path. Conflicting reads cannot identify it.
                if (!paths.Add(path))
                {
                    conflictingPaths.Add(path);
                }
            }

            group.Add(process);
        }
    }

    public CallAppListing Listing()
    {
        var selectable = new List<CallAppChoice>();
        var unverified = new List<CallAppChoice>();
        foreach (var group in matches.Values)
        {
            var choice = Choice(group[0]);
            var state = Verify(group, choice, roots: null);
            if (state == CallAppState.Unverified)
            {
                unverified.Add(choice);
            }
            else if (state == CallAppState.Present)
            {
                selectable.Add(choice);
            }
        }

        selectable.Sort(Compare);
        unverified.Sort(Compare);
        return new([.. selectable], [.. unverified], !selfVerified);

        static int Compare(CallAppChoice a, CallAppChoice b)
        {
            var byName = StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
            return byName != 0 ? byName : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        }
    }

    public CallAppEvaluation Evaluate(CallAppChoice chosen)
    {
        if (matches.TryGetValue((chosen.Path.ToUpperInvariant(), chosen.ProductName, chosen.CompanyName), out var group))
        {
            var roots = new List<ProcessIdentity>();
            var state = Verify(group, chosen, roots);
            return state == CallAppState.Present
                ? new(state, [.. roots.OrderBy(root => root.ProcessId).ThenBy(root => root.CreatedAtTicks)], null)
                : new(state, [], null);
        }

        if (!selfVerified)
        {
            return new(CallAppState.Unverified, [], null);
        }

        if (!string.IsNullOrWhiteSpace(chosen.ProductName) && !string.IsNullOrWhiteSpace(chosen.CompanyName)
            && !processes.Any(process => IsSamePath(process.ExecutablePath, chosen.Path)))
        {
            // Count even unverifiable paths before deciding whether an update moved the app (G13).
            var file = Path.GetFileName(chosen.Path);
            var candidates = matches.Values.Where(entries => entries[0].ProductName == chosen.ProductName
                && entries[0].CompanyName == chosen.CompanyName
                && IsSamePath(Path.GetFileName(entries[0].ExecutablePath), file)).Take(2).ToArray();
            if (candidates.Length == 1)
            {
                var moved = Choice(candidates[0][0]);
                var state = Verify(candidates[0], moved, roots: null);
                return state == CallAppState.Present
                    ? new(CallAppState.NotRunning, [], moved.Path)
                    : new(state, [], null);
            }
        }

        return new(CallAppState.NotRunning, [], null);
    }

    private static CallAppChoice Choice(RunningProcess process) =>
        new(process.ExecutablePath!, process.ProductName, process.CompanyName);

    private CallAppState Verify(List<RunningProcess> group, CallAppChoice choice, List<ProcessIdentity>? roots)
    {
        if (group.Any(process => selfAncestors.Contains(process.ProcessId)))
        {
            return CallAppState.StartedTranslationPortal;
        }

        foreach (var process in group)
        {
            if (!selfVerified || conflictingPaths.Contains(choice.Path) || !TryCollectAncestors(byId, process, out var ancestors))
            {
                // A verified sibling cannot establish that this tree is safe to capture.
                return CallAppState.Unverified;
            }

            if (roots is not null && !ancestors.Any(id => MatchesExact(byId[id], choice)))
            {
                roots.Add(new ProcessIdentity(process.ProcessId, process.CreatedAtTicks!.Value));
            }
        }

        return CallAppState.Present;
    }

    private static Dictionary<int, RunningProcess> IndexById(IReadOnlyList<RunningProcess> processes)
    {
        var byId = new Dictionary<int, RunningProcess>(processes.Count);
        foreach (var process in processes)
        {
            byId.TryAdd(process.ProcessId, process);
        }

        return byId;
    }

    private static bool TryCollectAncestors(
        Dictionary<int, RunningProcess> byId,
        RunningProcess start,
        out HashSet<int> ancestors)
    {
        ancestors = [];
        if (!start.AncestryKnown || start.CreatedAtTicks is null)
        {
            return false;
        }

        var seen = new HashSet<int> { start.ProcessId };
        for (var at = start; byId.TryGetValue(at.ParentProcessId, out var parent) && seen.Add(parent.ProcessId); at = parent)
        {
            if (parent.ProcessId is 0 or 4)
            {
                break;
            }

            if (!parent.AncestryKnown || parent.CreatedAtTicks is null)
            {
                return false;
            }

            if (parent.CreatedAtTicks.Value > at.CreatedAtTicks!.Value)
            {
                // Parent PID was reused by a younger process; the real parent already exited.
                break;
            }

            ancestors.Add(parent.ProcessId);
        }

        return true;
    }

    private static HashSet<int> FindDescendants(
        IReadOnlyList<RunningProcess> processes,
        Dictionary<int, RunningProcess> byId,
        int rootId)
    {
        var descendants = new HashSet<int>();
        foreach (var process in processes)
        {
            if (process.ProcessId == rootId)
            {
                continue;
            }

            var seen = new HashSet<int> { process.ProcessId };
            for (var at = process; byId.TryGetValue(at.ParentProcessId, out var parent) && seen.Add(parent.ProcessId); at = parent)
            {
                if (parent.CreatedAtTicks is { } pt && at.CreatedAtTicks is { } ct && pt > ct)
                {
                    break;
                }

                if (parent.ProcessId == rootId)
                {
                    descendants.Add(process.ProcessId);
                    break;
                }
            }
        }

        return descendants;
    }

    private static bool MatchesExact(RunningProcess process, CallAppChoice chosen) =>
        IsSamePath(process.ExecutablePath, chosen.Path)
        && string.Equals(process.ProductName, chosen.ProductName, StringComparison.Ordinal)
        && string.Equals(process.CompanyName, chosen.CompanyName, StringComparison.Ordinal);

    private static bool IsSamePath(string? a, string? b) =>
        a is not null && b is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

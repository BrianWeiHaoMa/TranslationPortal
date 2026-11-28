using System.Collections.Immutable;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

internal sealed record CallAppEvaluation(
    CallAppState State,
    ImmutableArray<ProcessIdentity> Roots,
    string? RelocationPath);

/// <summary>
/// Pure process-tree analysis for call-app selection, ancestor exclusion, root identification, and relocation
/// candidates (Composition Audio, G13, G14, G21, P2).
/// </summary>
internal static class CallAppProcesses
{
    public static ImmutableArray<CallAppChoice> Selectable(IReadOnlyList<RunningProcess>? processes, int currentProcessId)
    {
        if (processes is null || processes.Count == 0)
        {
            return [];
        }

        var byId = IndexById(processes);
        byId.TryGetValue(currentProcessId, out var self);
        var selfDescendants = FindDescendants(processes, byId, currentProcessId);

        var seen = new HashSet<(string Path, string Product, string Company)>();
        var list = new List<CallAppChoice>();
        foreach (var process in processes)
        {
            if (process.ProcessId == currentProcessId
                || selfDescendants.Contains(process.ProcessId)
                || process.ExecutablePath is not { Length: > 0 } path
                || !process.AncestryKnown
                || process.CreatedAtTicks is null
                || IsSamePath(path, self?.ExecutablePath))
            {
                continue;
            }

            var key = (path.ToUpperInvariant(), process.ProductName, process.CompanyName);
            if (seen.Add(key))
            {
                list.Add(new CallAppChoice(path, process.ProductName, process.CompanyName));
            }
        }

        list.Sort((a, b) =>
        {
            var byName = StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
            return byName != 0 ? byName : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
        });
        return [.. list];
    }

    public static CallAppEvaluation Evaluate(IReadOnlyList<RunningProcess>? processes, int currentProcessId, CallAppChoice chosen)
    {
        if (processes is null || processes.Count == 0)
        {
            return new CallAppEvaluation(CallAppState.NotRunning, [], null);
        }

        var byId = IndexById(processes);
        if (!byId.TryGetValue(currentProcessId, out var self)
            || !TryCollectAncestors(byId, self, out var selfAncestors))
        {
            // Whatever Audio cannot determine counts as missing (G21).
            return new CallAppEvaluation(CallAppState.NotRunning, [], null);
        }

        foreach (var ancestorId in selfAncestors)
        {
            if (byId.TryGetValue(ancestorId, out var ancestor) && MatchesExact(ancestor, chosen))
            {
                return new CallAppEvaluation(CallAppState.StartedTranslationPortal, [], null);
            }
        }

        var selfDescendants = FindDescendants(processes, byId, currentProcessId);
        var roots = new List<ProcessIdentity>();
        var anyAtStoredPath = false;
        foreach (var process in processes)
        {
            if (IsSamePath(process.ExecutablePath, chosen.Path))
            {
                anyAtStoredPath = true;
            }

            if (process.ProcessId == currentProcessId
                || selfDescendants.Contains(process.ProcessId)
                || IsSamePath(process.ExecutablePath, self.ExecutablePath)
                || !MatchesExact(process, chosen))
            {
                continue;
            }

            if (!TryCollectAncestors(byId, process, out var ancestors))
            {
                continue;
            }

            var hasMatchingAncestor = ancestors.Any(id => byId.TryGetValue(id, out var ancestor) && MatchesExact(ancestor, chosen));
            if (!hasMatchingAncestor)
            {
                roots.Add(new ProcessIdentity(process.ProcessId, process.CreatedAtTicks!.Value));
            }
        }

        if (roots.Count > 0)
        {
            roots.Sort((a, b) =>
            {
                var byPid = a.ProcessId.CompareTo(b.ProcessId);
                return byPid != 0 ? byPid : a.CreatedAtTicks.CompareTo(b.CreatedAtTicks);
            });
            return new CallAppEvaluation(CallAppState.Present, [.. roots], null);
        }

        string? relocationPath = null;
        if (!anyAtStoredPath
            && !string.IsNullOrWhiteSpace(chosen.ProductName)
            && !string.IsNullOrWhiteSpace(chosen.CompanyName))
        {
            relocationPath = FindRelocationPath(processes, self, selfAncestors, selfDescendants, chosen);
        }

        return new CallAppEvaluation(CallAppState.NotRunning, [], relocationPath);
    }

    private static string? FindRelocationPath(
        IReadOnlyList<RunningProcess> processes,
        RunningProcess self,
        HashSet<int> selfAncestors,
        HashSet<int> selfDescendants,
        CallAppChoice chosen)
    {
        var fileName = Path.GetFileName(chosen.Path);
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        string? candidatePath = null;
        var hasVerifiedMatch = false;
        foreach (var process in processes)
        {
            if (process.ProcessId == self.ProcessId
                || selfDescendants.Contains(process.ProcessId)
                || process.ExecutablePath is not { Length: > 0 } path
                || IsSamePath(path, self.ExecutablePath))
            {
                continue;
            }

            if (!string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(process.ProductName, chosen.ProductName, StringComparison.Ordinal)
                || !string.Equals(process.CompanyName, chosen.CompanyName, StringComparison.Ordinal))
            {
                continue;
            }

            if (selfAncestors.Contains(process.ProcessId))
            {
                return null;
            }

            // Check path uniqueness across every running name match before requiring verified identity, so an
            // unverified match at a second path never hides ambiguity (G13).
            if (candidatePath is null)
            {
                candidatePath = path;
            }
            else if (!string.Equals(candidatePath, path, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (process.AncestryKnown && process.CreatedAtTicks is not null)
            {
                hasVerifiedMatch = true;
            }
        }

        return hasVerifiedMatch ? candidatePath : null;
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

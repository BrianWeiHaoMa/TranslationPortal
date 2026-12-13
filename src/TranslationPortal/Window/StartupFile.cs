using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>What the user chose for this PC alone: never in the saved settings or an export (G23, State: Startup on this PC).</summary>
internal sealed record StartupChoices
{
    public static readonly StartupChoices Defaults = new();

    /// <summary>Whether the notice that a closed window keeps TranslationPortal running was already shown on this PC.</summary>
    public bool CloseToTrayNoticeShown { get; init; }

    /// <summary>Whether a run starts in pass-through when everything pass-through needs is present (G6); off when not chosen.</summary>
    public bool StartInPassThrough { get; init; }

    /// <summary>The id of the local model set chosen for this PC (G1, P3); null when none was chosen, so the start decides.</summary>
    public string? LocalModelSet { get; init; }

    /// <summary>Whether local recognition and translation are Processor only on this PC (G2); Automatic when not chosen.</summary>
    public bool LocalProcessorOnly { get; init; }
}

/// <summary>
/// <c>startup.json</c>, the startup file: one instance per run. It is read once when made, and every update reads the file
/// again, changes only the choices this build knows, keeps every other field as it was, and replaces the whole file
/// (<see cref="FileReplacement"/>, S4); with every choice at its default no file is left. A file that cannot be
/// read counts as the defaults and is never written over, so nothing in it is lost to a read that failed.
/// </summary>
internal sealed class StartupFile
{
    // Four choices fit many times over; a larger file is no startup file this build wrote.
    private const long LargestFile = 64 * 1024;
    private const string CloseToTrayNoticeShownName = "closeToTrayNoticeShown";
    private const string StartInPassThroughName = "startInPassThrough";
    private const string LocalModelSetName = "localModelSet";
    private const string LocalProcessorOnlyName = "localProcessorOnly";
    private static readonly string[] BooleanNames = [CloseToTrayNoticeShownName, StartInPassThroughName, LocalProcessorOnlyName];

    private readonly object gate = new();
    private readonly string path;
    private readonly string replacement;
    private StartupChoices current;

    public StartupFile(string folder)
    {
        path = Path.Combine(folder, StartupFileNames.FileName);
        replacement = Path.Combine(folder, StartupFileNames.Replacement);
        current = TryRead(out var fields) ? ChoicesIn(fields) : StartupChoices.Defaults;
    }

    /// <summary>The choices as last read or written by this run.</summary>
    public StartupChoices Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    /// <summary>
    /// Applies <paramref name="change"/> to the choices the file holds now and commits the result; false when the file
    /// could not be read or replaced, which leaves it and <see cref="Current"/> as they were. A model set this build does
    /// not offer is refused with <see cref="ArgumentException"/>, before anything is written.
    /// </summary>
    public bool Update(Func<StartupChoices, StartupChoices> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (gate)
        {
            if (!TryRead(out var fields))
            {
                return false;
            }

            var next = change(ChoicesIn(fields));
            if (next.LocalModelSet is { } set && LocalModelPresets.Named(set) is null)
            {
                throw new ArgumentException($"No local model set is called '{set}'.", nameof(change));
            }

            Set(fields, CloseToTrayNoticeShownName, next.CloseToTrayNoticeShown);
            Set(fields, StartInPassThroughName, next.StartInPassThrough);
            Set(fields, LocalProcessorOnlyName, next.LocalProcessorOnly);
            if (next.LocalModelSet is { } chosen)
            {
                fields[LocalModelSetName] = chosen;
            }
            else
            {
                fields.Remove(LocalModelSetName);
            }
            if (!TryCommit(fields))
            {
                return false;
            }

            current = next;
            return true;
        }
    }

    private static StartupChoices ChoicesIn(JsonObject fields) => new()
    {
        CloseToTrayNoticeShown = fields[CloseToTrayNoticeShownName]?.GetValue<bool>() ?? false,
        StartInPassThrough = fields[StartInPassThroughName]?.GetValue<bool>() ?? false,
        LocalModelSet = fields[LocalModelSetName]?.GetValue<string>(),
        LocalProcessorOnly = fields[LocalProcessorOnlyName]?.GetValue<bool>() ?? false,
    };

    // A choice at its default is no field at all, so a file holding only defaults is no file.
    private static void Set(JsonObject fields, string name, bool value)
    {
        if (value)
        {
            fields[name] = true;
        }
        else
        {
            fields.Remove(name);
        }
    }

    // An absent file is an empty one; anything else that is not a JSON object whose known choices have their types is unreadable.
    private bool TryRead(out JsonObject fields)
    {
        fields = [];
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > LargestFile)
            {
                return false;
            }

            // A known choice present with any other type or value, null included, is not one this build can keep.
            if (JsonNode.Parse(stream) is not JsonObject read
                || BooleanNames.Any(name => read.TryGetPropertyValue(name, out var choice)
                    && choice?.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False))
                || (read.TryGetPropertyValue(LocalModelSetName, out var set)
                    && (set?.GetValueKind() is not JsonValueKind.String || LocalModelPresets.Named(set.GetValue<string>()) is null)))
            {
                return false;
            }

            fields = read;
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private bool TryCommit(JsonObject fields)
    {
        try
        {
            if (fields.Count > 0)
            {
                return FileReplacement.TryReplace(path, replacement, Encoding.UTF8.GetBytes(fields.ToJsonString()));
            }

            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            // No folder, so no file to remove.
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

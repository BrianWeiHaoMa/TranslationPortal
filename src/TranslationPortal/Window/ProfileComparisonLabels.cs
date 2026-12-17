using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// One ID-consistent label table per import comparison (G31): saved profiles keep their saved-order numbers regardless
/// of what the file adds or reorders, while unique and different-language-pair profiles keep their own names unless a
/// pair-unchanged edit shares a name across multiple language pairs.
/// </summary>
internal sealed class ProfileComparisonLabels
{
    private readonly Dictionary<(CollisionKey Key, string Id), string> labels = [];
    private readonly HashSet<string> multiPairNames = new(StringComparer.Ordinal);

    public ProfileComparisonLabels(SettingsDocument saved, SettingsDocument file)
    {
        var groups = new Dictionary<CollisionKey, List<(string Id, string RawName, bool InSaved)>>();
        var pairsByName = new Dictionary<string, HashSet<(Language, Language)>>(StringComparer.Ordinal);
        var savedUsedNames = new HashSet<string>(StringComparer.Ordinal);

        void Record(Profile profile, bool inSaved)
        {
            var normalized = NormalizeHtmlWhitespace(profile.Name);
            if (inSaved)
            {
                savedUsedNames.Add(normalized);
            }

            if (!pairsByName.TryGetValue(normalized, out var pairs))
            {
                pairsByName[normalized] = pairs = [];
            }

            pairs.Add((profile.UserLanguage, profile.CallLanguage));

            var key = new CollisionKey(normalized, profile.UserLanguage, profile.CallLanguage);
            if (!groups.TryGetValue(key, out var list))
            {
                groups[key] = list = [];
            }

            if (!list.Any(entry => entry.Id == profile.Id))
            {
                list.Add((profile.Id, profile.Name, inSaved));
            }
        }

        foreach (var profile in saved.Profiles)
        {
            Record(profile, inSaved: true);
        }

        foreach (var profile in file.Profiles)
        {
            Record(profile, inSaved: false);
        }

        foreach (var (name, pairs) in pairsByName)
        {
            if (pairs.Count > 1)
            {
                multiPairNames.Add(name);
            }
        }

        // Pass 1: assign numbers to saved profiles against saved names only so an import never shifts a saved number.
        var allUsedNames = new HashSet<string>(savedUsedNames, StringComparer.Ordinal);
        foreach (var (key, entries) in groups)
        {
            if (entries.Count == 1)
            {
                continue;
            }

            var number = 1;
            foreach (var (id, rawName, inSaved) in entries)
            {
                if (!inSaved)
                {
                    continue;
                }

                var baseName = rawName.Trim();
                while (savedUsedNames.Contains(NormalizeHtmlWhitespace($"{baseName} #{number}")))
                {
                    number++;
                }

                var label = $"{baseName} #{number}";
                labels[(key, id)] = label;
                savedUsedNames.Add(NormalizeHtmlWhitespace(label));
                allUsedNames.Add(NormalizeHtmlWhitespace(label));
                number++;
            }
        }

        // Pass 2: label file-only entries against all saved names/labels and other file entries.
        foreach (var profile in file.Profiles)
        {
            var normalized = NormalizeHtmlWhitespace(profile.Name);
            if (!allUsedNames.Contains(normalized))
            {
                allUsedNames.Add(normalized);
            }
        }

        foreach (var (key, entries) in groups)
        {
            if (entries.Count == 1)
            {
                var only = entries[0];
                if (!only.InSaved && savedUsedNames.Contains(key.NormalizedName))
                {
                    labels[(key, only.Id)] = UniqueFileLabel(only.RawName.Trim(), allUsedNames);
                }

                continue;
            }

            var number = 1;
            foreach (var (id, rawName, inSaved) in entries)
            {
                if (inSaved)
                {
                    continue;
                }

                var baseName = rawName.Trim();
                while (allUsedNames.Contains(NormalizeHtmlWhitespace($"{baseName} #{number}")))
                {
                    number++;
                }

                var label = $"{baseName} #{number}";
                labels[(key, id)] = label;
                allUsedNames.Add(NormalizeHtmlWhitespace(label));
                number++;
            }
        }
    }

    public string LabelOf(Profile profile)
    {
        var key = new CollisionKey(NormalizeHtmlWhitespace(profile.Name), profile.UserLanguage, profile.CallLanguage);
        return labels.TryGetValue((key, profile.Id), out var label) ? label : profile.Name;
    }

    public string EditLabelOf(Profile profile, bool pairUnchanged, string languagePair)
    {
        var label = LabelOf(profile);
        return pairUnchanged && multiPairNames.Contains(NormalizeHtmlWhitespace(profile.Name))
            ? $"{label} ({languagePair})"
            : label;
    }

    internal static string NormalizeHtmlWhitespace(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string UniqueFileLabel(string baseName, HashSet<string> usedNames)
    {
        var candidate = $"{baseName} (from file)";
        var number = 2;
        while (!usedNames.Add(NormalizeHtmlWhitespace(candidate)))
        {
            candidate = $"{baseName} (from file #{number++})";
        }

        return candidate;
    }

    private sealed record CollisionKey(string NormalizedName, Language UserLanguage, Language CallLanguage);
}

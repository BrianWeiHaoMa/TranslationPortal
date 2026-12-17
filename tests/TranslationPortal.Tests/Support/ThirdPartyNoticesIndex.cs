using System.Text.Json;
using System.Text.RegularExpressions;

namespace TranslationPortal.Tests.Support;

/// <summary>One third-party component the notices index names: its packages, the texts it cites and the files it covers.</summary>
public sealed record NoticedComponent(
    string Name, string Licence, IReadOnlyList<(string Name, string Version)> Packages, IReadOnlyList<string> Texts,
    IReadOnlyList<string> Files, IReadOnlyList<string> ListedIn);

/// <summary>
/// One model the notices index names: its licence, any credit the sources it was trained on ask for, and each address it
/// is downloaded from.
/// </summary>
public sealed record NoticedModel(string Name, string Licence, string? Credit, IReadOnlyList<string> Addresses);

/// <summary>
/// An app folder's notices index, <see cref="FileName"/>, read as its entries, and the accounting of any folder against it:
/// the build output, a published folder, or an extracted archive.
/// </summary>
public sealed partial class ThirdPartyNoticesIndex
{
    public const string FileName = "THIRD-PARTY-NOTICES.txt";

    // The files compiled or written in this repository, beside the page's files: the index, the text for the user,
    // TranslationPortal's own licence and the terms for Microsoft's and NVIDIA's files. The two executables are also .NET's
    // application host, which the index names.
    private static readonly string[] OwnFiles =
    [
        "TranslationPortal.exe", "TranslationPortal.dll", "TranslationPortal.pdb", "TranslationPortal.deps.json", "TranslationPortal.runtimeconfig.json",
        "TranslationPortal.EngineHost.exe", "TranslationPortal.EngineHost.dll", "TranslationPortal.EngineHost.pdb", "TranslationPortal.EngineHost.deps.json",
        "TranslationPortal.EngineHost.runtimeconfig.json", FileName, "README.txt", "LICENSE.txt", "MICROSOFT-AND-NVIDIA-TERMS.txt",
    ];

    private ThirdPartyNoticesIndex(IReadOnlyList<NoticedComponent> components, IReadOnlyList<NoticedModel> models)
    {
        Components = components;
        Models = models;
    }

    public IReadOnlyList<NoticedComponent> Components { get; }

    public IReadOnlyList<NoticedModel> Models { get; }

    /// <summary>Whether a file's name says it holds a licence or notices.</summary>
    public static bool IsNoticeFile(string relativePath) => NoticeName().IsMatch(Path.GetFileName(relativePath));

    public static ThirdPartyNoticesIndex Read(string folder)
    {
        List<NoticedComponent> components = [];
        List<NoticedModel> models = [];
        var blocks = File.ReadAllText(Path.Combine(folder, FileName)).ReplaceLineEndings("\n").Split("\n\n");
        // The entries follow the index's opening paragraphs.
        foreach (var block in blocks.Select(block => block.Trim()).SkipWhile(block => !block.StartsWith("Component: ", StringComparison.Ordinal)).Where(block => block.Length > 0))
        {
            var fields = block.Split('\n').Select(line => line.Split(": ", 2)).ToDictionary(field => field[0], field => field[1]);
            string[] List(string field) => fields.TryGetValue(field, out var value) ? value.Split(", ") : [];
            if (fields.TryGetValue("Component", out var component))
            {
                Assert.True(fields.ContainsKey("What") && fields.ContainsKey("Licence"), $"{component} does not say what it is and its licence.");
                Assert.True(fields.ContainsKey("Version") ^ fields.ContainsKey("Package"), $"{component} gives neither or both a version and packages.");
                var files = List("Files");
                components.Add(new(
                    component, fields["Licence"],
                    [.. List("Package").Select(package => package.Split(' ') is [var name, var version] ? (name, version) : throw new FormatException(package))],
                    List("Text"), [.. files.Where(file => !file.StartsWith("those ", StringComparison.Ordinal))],
                    [.. files.Where(file => file.StartsWith("those ", StringComparison.Ordinal)).SelectMany(file => DepsFileName().Matches(file).Select(match => match.Value))]));
            }
            else
            {
                Assert.True(fields.ContainsKey("Model") && fields.ContainsKey("What"), $"An entry of the index is neither a component nor a model: {block}");
                models.Add(new(fields["Model"], fields["Licence"], fields.GetValueOrDefault("Credit"), [.. List("Files").Select(file => fields["From"] + file)]));
            }
        }

        return new(components, models);
    }

    /// <summary>
    /// Every way the folder and the index disagree: a file neither this repository's own nor covered by a component, a text
    /// cited and absent or empty, a pattern covering nothing, and a licence or notices file no component cites.
    /// </summary>
    public IReadOnlyList<string> Account(string folder)
    {
        var files = FilesOf(folder);
        List<string> problems = [];
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in Components)
        {
            foreach (var text in component.Texts)
            {
                var path = Path.Combine(folder, text);
                if (Path.IsPathRooted(text) || text.Split('/', '\\').Contains(".."))
                {
                    problems.Add($"{component.Name} cites {text}, which is outside the folder.");
                }
                else if (!File.Exists(path) || string.IsNullOrWhiteSpace(File.ReadAllText(path)))
                {
                    problems.Add($"{component.Name} cites {text}, which is not in the folder with text.");
                }

                covered.Add(text.Replace('\\', '/'));
            }

            foreach (var pattern in component.Files)
            {
                var matched = Matching(files, pattern);
                if (matched.Count == 0)
                {
                    problems.Add($"{component.Name} names {pattern}, which matches no file in the folder.");
                }

                covered.UnionWith(matched);
            }

            var listed = component.ListedIn.SelectMany(deps => ListedFiles(folder, deps, component.Packages)).ToList();
            if (component.ListedIn.Count > 0 && listed.Count == 0)
            {
                problems.Add($"{component.Name}'s packages are listed in none of {string.Join(", ", component.ListedIn)}.");
            }

            problems.AddRange(listed.Where(file => !files.Contains(file, StringComparer.OrdinalIgnoreCase)).Select(file => $"{component.Name} names {file}, which is not in the folder."));
            covered.UnionWith(listed);
        }

        var pageSource = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");
        bool IsOwn(string file) =>
            OwnFiles.Contains(file, StringComparer.OrdinalIgnoreCase)
            || (file.StartsWith("Page/", StringComparison.Ordinal) && File.Exists(Path.Combine(pageSource, file["Page/".Length..])));
        problems.AddRange(files.Where(file => !covered.Contains(file) && !IsOwn(file)).Select(file => $"{file} belongs to no component the index names."));
        problems.AddRange(files.Where(file => IsNoticeFile(file) && !IsOwn(file) && !Components.Any(component => component.Texts.Contains(file, StringComparer.OrdinalIgnoreCase)))
            .Select(file => $"{file} holds a licence or notices that no component cites."));
        return problems;
    }

    /// <summary>The files of the folder that the component's patterns and listed packages cover, by their paths from it.</summary>
    public static IReadOnlyList<string> FilesCoveredBy(NoticedComponent component, string folder)
    {
        var files = FilesOf(folder);
        return
        [
            .. component.Files.SelectMany(pattern => Matching(files, pattern))
                .Concat(component.ListedIn.SelectMany(deps => ListedFiles(folder, deps, component.Packages)).Where(file => files.Contains(file, StringComparer.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// Every file of the folder by its path from it, with forward slashes. A Release publish inside the Release build output,
    /// known by its own index, is a folder of its own.
    /// </summary>
    public static IReadOnlyList<string> FilesOf(string folder)
    {
        var nestedPublish = File.Exists(Path.Combine(folder, "publish", FileName));
        return
        [
            .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
                .Where(file => !(nestedPublish && file.StartsWith("publish/", StringComparison.OrdinalIgnoreCase))),
        ];
    }

    // The files a deps.json lists for these packages, by their paths in the folder: a runtime pack's at their names.
    private static IEnumerable<string> ListedFiles(string folder, string deps, IReadOnlyList<(string Name, string Version)> packages)
    {
        var path = Path.Combine(folder, deps);
        if (!File.Exists(path))
        {
            yield break;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var target in document.RootElement.GetProperty("targets").EnumerateObject())
        {
            foreach (var library in target.Value.EnumerateObject()
                .Where(library => packages.Any(package => library.Name == $"runtimepack.{package.Name}/{package.Version}")))
            {
                foreach (var kind in new[] { "runtime", "native" })
                {
                    if (library.Value.TryGetProperty(kind, out var assets))
                    {
                        foreach (var asset in assets.EnumerateObject())
                        {
                            yield return asset.Name;
                        }
                    }
                }
            }
        }
    }

    private static List<string> Matching(IReadOnlyList<string> files, string pattern) => [.. files.Where(file => Glob(pattern).IsMatch(file))];

    private static Regex Glob(string pattern) => new(
        "^" + string.Join("/", pattern.Split('/').Select(segment => segment == "**" ? "\u0000" : Regex.Escape(segment).Replace(@"\*", "[^/]*", StringComparison.Ordinal)))
            .Replace("\u0000/", "(?:[^/]+/)*", StringComparison.Ordinal) + "$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"LICEN[CS]E|NOTICE|(^|\.)SOURCES\.", RegexOptions.IgnoreCase)]
    private static partial Regex NoticeName();

    [GeneratedRegex(@"[\w.]+\.deps\.json")]
    private static partial Regex DepsFileName();
}

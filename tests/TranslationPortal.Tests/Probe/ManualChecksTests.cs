using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Probe;

/// <summary>
/// The list of checks only a person on a PC with devices or a desktop can make: each entry says what it needs, what to
/// do, what a pass and a failure show, and what it settles, and the file stands alone in the public repository.
/// </summary>
public sealed class ManualChecksTests
{
    private static readonly string List = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "MANUAL_CHECKS.md")).ReplaceLineEndings("\n");

    [Theory]
    [InlineData("T3, first half: the call app's capture carries the call's sound")]
    [InlineData("T3, second half: opening the devices lowers no other program's sound")]
    [InlineData("The audio edge: a microphone captured contiguously")]
    [InlineData("The audio edge: a tone played to VB-CABLE, with its reported start")]
    [InlineData("The audio edge: VB-CABLE recognised, and devices that come and go")]
    [InlineData("A hotkey acting while a full-screen game has focus")]
    [InlineData("The app's window, a second start, and closing")]
    [InlineData("Minimum window size and scaling across two monitors")]
    [InlineData("Restoring window placement after closing or disconnecting a monitor")]
    [InlineData("Themed title bar, flash-free paint, and window icon")]
    [InlineData("The page's process ended, and the transcript coming back")]
    [InlineData("Device choices, microphone level, and headphone test sound")]
    [InlineData("Pass-through, off, and warning sounds during a call")]
    [InlineData("Translating cue, failure sound, and the Session microphone level")]
    [InlineData("Monitoring the translated voice on real headphones")]
    [InlineData("A spoken test in headphones while outgoing is off")]
    [InlineData("Fresh setup, Gemini translation in a call, and provider failure")]
    [InlineData("Gemini key storage under the signed-in Windows account")]
    [InlineData("When the local models load and leave graphics memory (T2)")]
    [InlineData("The theme follows Windows until chosen (product check 13)")]
    [InlineData("Copying the transcript and one entry into another program")]
    [InlineData("The archive's first start on a fresh Windows 11 PC")]
    [InlineData("Assigning hotkeys on a real keyboard")]
    [InlineData("Incoming translation beside unchanged call-app and other-program sound (product check 2)")]
    [InlineData("Separate profile for the incoming direction (product check 9)")]
    [InlineData("A same-language profile re-voices and never translates")]
    [InlineData("The local engine's Spanish voices to a native listener")]
    [InlineData("The real local engine's separate check on a PC with the models")]
    public void The_list_holds_the_check(string title)
    {
        Assert.Contains($"\n## {title}\n", List, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Product check 1", false)]
    [InlineData("Product check 2", false)]
    [InlineData("Product check 3", false)]
    [InlineData("Product check 4", false)]
    [InlineData("Product check 5", false)]
    [InlineData("Product check 6", false)]
    [InlineData("Product check 7", false)]
    [InlineData("Product check 8", false)]
    [InlineData("Product check 9", false)]
    [InlineData("Product check 10", false)]
    [InlineData("Product check 11", false)]
    [InlineData("Product check 12", false)]
    [InlineData("Product check 13", false)]
    [InlineData("T1", false)]
    [InlineData("T2", false)]
    [InlineData("T3, first half", false)]
    [InlineData("T3, second half", false)]
    [InlineData("The real local engine's check", false)]
    [InlineData("The local engine's Spanish voices", false)]
    [InlineData("The archive on a PC that never had TranslationPortal", false)]
    public void Near_its_top_the_list_says_where_each_check_is_held_by_titles_it_holds_or_what_it_waits_on(string check, bool waits)
    {
        var top = List[..List.IndexOf("\n## ", StringComparison.Ordinal)];
        var line = Assert.Single(top.Split('\n'), line => line.StartsWith($"- {check}: ", StringComparison.Ordinal));
        var titles = Regex.Matches(line, @"\*([^*]+)\*").Select(match => match.Groups[1].Value).ToList();

        Assert.All(titles, title => Assert.Contains($"\n## {title}\n", List, StringComparison.Ordinal));
        // A check no entry holds whole names what it waits on, and only such a check does.
        Assert.Equal(waits, Regex.IsMatch(line, @"\bwaits? on the incoming direction and listening\b"));
        Assert.True(titles.Count > 0 || waits, $"\"{check}\" names no entry and nothing it waits on.");
    }

    [Fact]
    public void No_entry_has_a_waiting_line()
    {
        Assert.DoesNotContain("**Waiting:**", List, StringComparison.Ordinal);
        Assert.DoesNotContain("waits on the incoming direction", List, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_check_says_what_it_needs_what_to_do_what_passes_what_fails_and_what_it_settles()
    {
        var entries = Regex.Split(List, @"^## ", RegexOptions.Multiline).Skip(1).Where(entry => !entry.StartsWith("Before any check", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(entries);
        foreach (var entry in entries)
        {
            foreach (var part in new[] { "- **Needs:**", "- **Do:**", "- **Pass:**", "- **Failure:**", "- **Settles:**" })
            {
                Assert.True(entry.Contains(part, StringComparison.Ordinal), $"\"{entry.Split('\n')[0]}\" lacks {part}");
            }
        }
    }

    [Fact]
    public void Steps_name_Outgoing_open_mic_fields_and_the_key_removal_as_the_interface_labels_them()
    {
        var page = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page", "index.html"));
        Assert.Contains(">Open mic pause length<", page, StringComparison.Ordinal);
        Assert.Contains(">Open mic maximum utterance length<", page, StringComparison.Ordinal);
        // Each provider's key controls are built from one template, named by the engine's stored name.
        var keyCard = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page", "cloud-key-card.js"));
        Assert.Contains("id=\"remove-${name}-key\" hidden disabled><i class=\"icon i-trash\" aria-hidden=\"true\"></i>Remove</button>", keyCard, StringComparison.Ordinal);
        foreach (var line in List.Split('\n').Where(line => line.Contains("Settings → Outgoing", StringComparison.Ordinal)))
        {
            Assert.DoesNotMatch(@"\*\*(Pause length|Maximum utterance length)\*\*", line);
        }

        Assert.DoesNotContain("**Remove key**", List, StringComparison.Ordinal);
    }

    [Fact]
    public void Fresh_setup_checks_automatic_selection_and_both_spoken_test_labels()
    {
        var entries = Regex.Split(List, @"^## ", RegexOptions.Multiline);
        var setup = entries.Single(entry => entry.StartsWith("Fresh setup, Gemini translation", StringComparison.Ordinal));
        Assert.Contains("Saving the key automatically selects Gemini", setup, StringComparison.Ordinal);
        Assert.Contains("first profile is selected automatically", setup, StringComparison.Ordinal);
        Assert.Contains("**Not downloaded**", setup, StringComparison.Ordinal);
        Assert.Contains("**No key**", setup, StringComparison.Ordinal);
        var spoken = entries.Single(entry => entry.StartsWith("A spoken test in headphones", StringComparison.Ordinal));
        Assert.Contains("transcript empty, choose **Test in headphones** beside **Start call**", spoken, StringComparison.Ordinal);
        Assert.Contains("**Test in headphones** switch in the transcript's head", spoken, StringComparison.Ordinal);
    }

    [Fact]
    public void The_signed_in_gemini_key_check_filters_only_gemini_tests_and_never_matches_the_opt_in_real_engine_check()
    {
        var section = Regex.Split(List, @"^## ", RegexOptions.Multiline)
            .Single(entry => entry.StartsWith("Gemini key storage under the signed-in Windows account\n", StringComparison.Ordinal));
        var filters = Regex.Matches(section, @"--filter\s+""?FullyQualifiedName([~=])([^""\s`]+)""?")
            .Select(match => (Exact: match.Groups[1].Value == "=", Value: match.Groups[2].Value))
            .ToList();
        bool Matches(Type type) => filters.Any(filter => filter.Exact
            ? string.Equals(type.FullName, filter.Value, StringComparison.Ordinal)
            : type.FullName!.Contains(filter.Value, StringComparison.Ordinal));

        Assert.NotEmpty(filters);
        Assert.False(Matches(typeof(TranslationPortal.Tests.Engines.RealEngineCheck)));
        Assert.True(Matches(typeof(TranslationPortal.Tests.Engines.GeminiKeysTests)));
        Assert.True(Matches(typeof(TranslationPortal.Tests.Engines.GeminiKeyFileTests)));
        Assert.True(Matches(typeof(TranslationPortal.Tests.Engines.GeminiKeyCheckTests)));
        Assert.True(Matches(typeof(TranslationPortal.Tests.Engines.GeminiEngineTests)));
    }

    [Theory]
    [InlineData(".pipeline")]
    [InlineData("design/")]
    [InlineData("AGENTS.md")]
    [InlineData("OUTCOME")]
    [InlineData("BRIEF")]
    [InlineData("STAGE.md")]
    [InlineData("INTENT.md")]
    [InlineData("pipeline")]
    [InlineData("deliverable")]
    public void The_list_names_nothing_outside_the_public_repository(string name)
    {
        Assert.DoesNotContain(name, List, StringComparison.OrdinalIgnoreCase);
    }
}

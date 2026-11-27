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
    public void The_list_holds_the_check(string title)
    {
        Assert.Contains($"\n## {title}\n", List, StringComparison.Ordinal);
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

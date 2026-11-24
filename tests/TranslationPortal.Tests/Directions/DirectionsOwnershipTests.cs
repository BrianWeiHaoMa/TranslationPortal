using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>Only Directions changes the mode or sets the microphone's gain, and only on its own thread (R1, Composition Directions).</summary>
public sealed class DirectionsOwnershipTests
{
    [Fact]
    public void No_product_source_outside_directions_sets_or_confirms_the_microphone_gain()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var allowed = new[] { Path.Combine(product, "Directions"), Path.Combine(product, "Audio") }
            .Select(folder => folder + Path.DirectorySeparatorChar)
            .ToList();

        var callers = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !allowed.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            .Where(path => File.ReadAllText(path) is var text
                && (text.Contains("SetMicrophoneGain", StringComparison.Ordinal) || text.Contains("ConfirmMicrophoneGainThrough", StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(RepositoryRoot.Path, path))
            .ToList();
        var audioCallers = Directory.EnumerateFiles(Path.Combine(product, "Audio"), "*.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains(".SetMicrophoneGain(", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(callers);
        Assert.Empty(audioCallers);
        Assert.Contains("SetMicrophoneGain", File.ReadAllText(Path.Combine(product, "Directions", "DirectionsPart.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void Directions_and_engines_write_no_file_and_log_nothing()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        string[] writers = ["System.IO", "File.", "FileStream", "StreamWriter", "Console.", "Debug.", "Trace.", "ILogger", "EventLog"];

        var offending = new[] { "Directions", "Engines" }
            .SelectMany(part => Directory.EnumerateFiles(Path.Combine(product, part), "*.cs", SearchOption.AllDirectories))
            .SelectMany(path => writers
                .Where(writer => File.ReadAllText(path).Contains(writer, StringComparison.Ordinal))
                .Select(writer => $"{Path.GetFileName(path)}: {writer}"))
            .ToList();

        Assert.Empty(offending);
    }

    [Fact]
    public async Task Events_handed_from_several_threads_are_handled_one_at_a_time_on_directions_own_thread()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var senders = new List<int>();
        var answers = new List<Task<IntentAnswer>>();

        var threads = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            lock (senders)
            {
                senders.Add(Environment.CurrentManagedThreadId);
            }

            for (var press = 0; press < 25; press++)
            {
                rig.Directions.HandKey(HotkeyAction.PassThrough, KeyMotion.Press, rig.Clock.Now);
                var answer = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off));
                lock (answers)
                {
                    answers.Add(answer);
                }
            }
        })).ToList();
        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());
        rig.Settle();

        Assert.Equal(100, answers.Count);
        Assert.All(await Task.WhenAll(answers), answer => Assert.True(answer.Accepted));
        Assert.Single(rig.ViewThreads.Distinct());
        Assert.DoesNotContain(rig.ViewThreads[0], senders);
        Assert.NotEqual(Environment.CurrentManagedThreadId, rig.ViewThreads[0]);
        Assert.True(rig.Views.Count > 20, "The presses were not handled.");
    }
}

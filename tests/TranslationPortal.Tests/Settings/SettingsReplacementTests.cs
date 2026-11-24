using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>settings.json is only ever replaced whole, and a failed write or move changes nothing (G23, S4, State).</summary>
public sealed class SettingsReplacementTests : IDisposable
{
    private const string ReplacementFileName = "settings.json.new";

    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task A_reader_always_finds_one_of_two_documents_saved_in_turn_whole()
    {
        var settings = SettingsStore.Open(folder.Path);
        // A large document widens the window in which a file written in place would be seen half-written.
        for (var i = 0; i < 20; i++)
        {
            Assert.True(settings.CreateProfile($"Profile {i}", Language.Japanese, Language.English, new string('x', 2000)).IsSaved);
        }

        Assert.True(settings.SetOutgoingVoiceVolume(0.25).IsSaved);
        var first = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        Assert.True(settings.SetOutgoingVoiceVolume(0.75).IsSaved);
        var second = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        Assert.NotEqual(first, second);

        var reads = 0;
        var wrong = new List<int>();
        using var stop = new CancellationTokenSource();
        var reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                // Sharing everything, so the reader never stands in the way of the move.
                using var stream = new FileStream(
                    folder.File(SettingsStore.FileName), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                var bytes = copy.ToArray();
                Interlocked.Increment(ref reads);
                if (!bytes.AsSpan().SequenceEqual(first) && !bytes.AsSpan().SequenceEqual(second))
                {
                    wrong.Add(bytes.Length);
                }
            }
        });

        var saved = 0;
        // Saves go on until the reader has had its turns too, however the scheduler runs them.
        for (var i = 0; i < 400 || (Volatile.Read(ref reads) < 200 && i < 100_000); i++)
        {
            if (settings.SetOutgoingVoiceVolume(i % 2 == 0 ? 0.25 : 0.75).IsSaved)
            {
                saved++;
            }
        }

        stop.Cancel();
        await reader;

        Assert.Empty(wrong);
        Assert.True(reads >= 200, $"only {reads} reads");
        // Windows refuses to replace a file another handle holds open, so some saves are reported not saved.
        Assert.True(saved > 0, "no save succeeded");
    }

    [Fact]
    public void A_move_that_fails_leaves_the_file_the_document_and_the_subscribers_as_they_were()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var documentBefore = settings.Current;
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);
        handed.Clear();

        SettingsResult result;
        // Another handle on settings.json that does not share deletion: Windows refuses to replace the file.
        using (new FileStream(folder.File(SettingsStore.FileName), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = settings.SetOutgoingVoiceVolume(0.9);
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.False(string.IsNullOrEmpty(result.Reason));
        Assert.Equal(before, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Empty(handed);
        Assert.Same(documentBefore, settings.Current);
        Assert.Equal(0.5, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);

        Assert.True(settings.SetOutgoingVoiceVolume(0.9).IsSaved);
        Assert.Equal(0.9, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);
    }

    [Fact]
    public void A_write_that_fails_leaves_the_file_the_document_and_the_subscribers_as_they_were()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var documentBefore = settings.Current;
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);
        handed.Clear();

        SettingsResult result;
        // The file system refuses this user the creation of any file in the folder, so writing the replacement fails.
        using (folder.DenyCreatingFiles())
        {
            result = settings.SetOutgoingVoiceVolume(0.9);
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.Equal(before, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Empty(handed);
        Assert.Same(documentBefore, settings.Current);
        Assert.Equal(0.5, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);
    }

    [Fact]
    public void A_first_save_that_fails_leaves_no_settings_file_and_the_defaults()
    {
        var settings = SettingsStore.Open(folder.Path);
        Directory.CreateDirectory(folder.File(ReplacementFileName));

        var result = settings.CreateProfile("Apex", Language.Japanese, Language.English, "");

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.Null(result.ProfileId);
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
        Assert.Empty(settings.Current.Profiles);
    }

    [Fact]
    public void A_replacement_file_left_by_a_kill_is_never_read_and_does_not_block_the_next_save()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingVoiceVolume(0.5).IsSaved);

        // What a kill between writing and moving leaves: another whole document, and a half-written one.
        var other = SettingsStore.Open(folder.Path);
        File.WriteAllText(folder.File(ReplacementFileName), "{\"version\": \"0.1.0\", \"outgoingVoiceVolume\": 0.2}");
        Assert.Equal(0.5, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);
        File.WriteAllText(folder.File(ReplacementFileName), "{\"version\": \"0.1");
        Assert.Equal(0.5, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);

        Assert.True(other.SetOutgoingVoiceVolume(0.8).IsSaved);
        Assert.Equal(0.8, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);
        Assert.False(File.Exists(folder.File(ReplacementFileName)));
    }

    [Fact]
    public void The_first_save_makes_the_settings_folder()
    {
        var path = Path.Combine(folder.Path, "TranslationPortal");
        var settings = SettingsStore.Open(path);
        Assert.False(Directory.Exists(path));

        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);

        Assert.Equal(0.5, SettingsStore.Open(path).Current.OutgoingOriginalVolume);
    }
}

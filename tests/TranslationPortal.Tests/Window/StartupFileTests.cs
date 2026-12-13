using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The startup file, what the user chose for this PC alone (State: Startup on this PC, S4): no file while every choice is
/// at its default, a whole replacement otherwise, nothing it does not know lost, and a file it cannot read never written over.
/// </summary>
public sealed class StartupFileTests : IDisposable
{
    private readonly ScratchFolder data = new();

    private string Committed => data.File("startup.json");

    public void Dispose() => data.Dispose();

    [Fact]
    public void Without_a_file_every_choice_is_its_default_and_no_file_is_written()
    {
        var startup = new StartupFile(data.Path);

        Assert.Equal(StartupChoices.Defaults, startup.Current);
        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = false }));
        Assert.False(File.Exists(Committed));
        Assert.False(File.Exists(Committed + ".new"));
    }

    [Fact]
    public void A_choice_is_committed_read_by_the_next_run_and_the_file_removed_when_back_at_the_defaults()
    {
        var startup = new StartupFile(data.Path);

        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = true }));

        Assert.True(startup.Current.CloseToTrayNoticeShown);
        Assert.True(JsonNode.Parse(File.ReadAllText(Committed))!["closeToTrayNoticeShown"]!.GetValue<bool>());
        Assert.False(File.Exists(Committed + ".new"));
        Assert.True(new StartupFile(data.Path).Current.CloseToTrayNoticeShown);

        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = false }));
        Assert.False(File.Exists(Committed));
    }

    [Fact]
    public void Fields_this_build_does_not_know_survive_every_update_and_keep_the_file_at_the_defaults()
    {
        File.WriteAllText(Committed, """{"laterChoice":{"kept":[1,2]},"closeToTrayNoticeShown":true}""");
        var startup = new StartupFile(data.Path);
        Assert.True(startup.Current.CloseToTrayNoticeShown);

        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = false }));

        var left = JsonNode.Parse(File.ReadAllText(Committed))!.AsObject();
        Assert.Equal("""{"kept":[1,2]}""", left["laterChoice"]!.ToJsonString());
        Assert.False(left.ContainsKey("closeToTrayNoticeShown"));
    }

    [Fact]
    public void An_update_starts_from_the_file_as_it_is_now_keeping_what_was_written_since_this_run_read_it()
    {
        var startup = new StartupFile(data.Path);
        File.WriteAllText(Committed, """{"laterChoice":"written since"}""");

        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = true }));

        var left = JsonNode.Parse(File.ReadAllText(Committed))!.AsObject();
        Assert.Equal("written since", (string?)left["laterChoice"]);
        Assert.True(left["closeToTrayNoticeShown"]!.GetValue<bool>());
    }

    [Fact]
    public void Each_choice_is_kept_when_the_other_changes_and_both_off_leave_no_file()
    {
        var startup = new StartupFile(data.Path);
        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = true }));

        Assert.True(new StartupFile(data.Path).Update(choices => choices with { StartInPassThrough = true }));
        var both = new StartupFile(data.Path).Current;
        Assert.True(both.CloseToTrayNoticeShown);
        Assert.True(both.StartInPassThrough);

        Assert.True(startup.Update(choices => choices with { CloseToTrayNoticeShown = false }));
        Assert.True(new StartupFile(data.Path).Current.StartInPassThrough);
        Assert.True(startup.Update(choices => choices with { StartInPassThrough = false }));
        Assert.False(File.Exists(Committed));
    }

    [Fact]
    public void Updates_of_the_two_choices_from_many_threads_at_once_keep_both()
    {
        var startup = new StartupFile(data.Path);

        var results = new bool[16];
        Parallel.For(0, results.Length, index => results[index] = index % 2 == 0
            ? startup.Update(choices => choices with { CloseToTrayNoticeShown = true })
            : startup.Update(choices => choices with { StartInPassThrough = true }));

        Assert.All(results, Assert.True);
        var left = new StartupFile(data.Path).Current;
        Assert.True(left.CloseToTrayNoticeShown);
        Assert.True(left.StartInPassThrough);
    }

    [Fact]
    public void Updates_from_many_threads_at_once_each_commit_and_leave_one_whole_file()
    {
        File.WriteAllText(Committed, """{"laterChoice":1}""");
        var startup = new StartupFile(data.Path);

        var results = new bool[16];
        Parallel.For(0, results.Length, index =>
            results[index] = startup.Update(choices => choices with { CloseToTrayNoticeShown = index % 2 == 0 || choices.CloseToTrayNoticeShown }));

        Assert.All(results, Assert.True);
        var left = JsonNode.Parse(File.ReadAllText(Committed))!.AsObject();
        Assert.Equal(1, (int)left["laterChoice"]!);
        Assert.True(left["closeToTrayNoticeShown"]!.GetValue<bool>());
        Assert.False(File.Exists(Committed + ".new"));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[true]")]
    [InlineData("""{"closeToTrayNoticeShown":"yes"}""")]
    [InlineData("""{"closeToTrayNoticeShown":null,"laterChoice":2}""")]
    [InlineData("""{"startInPassThrough":1}""")]
    [InlineData("""{"localModelSet":"ultra"}""")]
    [InlineData("""{"localModelSet":5}""")]
    [InlineData("""{"localModelSet":null}""")]
    [InlineData("""{"localModelSet":"Standard"}""")]
    [InlineData("""{"localProcessorOnly":"yes"}""")]
    [InlineData("""{"localProcessorOnly":null,"localModelSet":"standard"}""")]
    public void A_file_that_cannot_be_read_counts_as_the_defaults_and_is_never_written_over(string text)
    {
        File.WriteAllText(Committed, text);
        var startup = new StartupFile(data.Path);

        Assert.Equal(StartupChoices.Defaults, startup.Current);
        Assert.False(startup.Update(choices => choices with { CloseToTrayNoticeShown = true }));

        Assert.Equal(text, File.ReadAllText(Committed));
        Assert.False(startup.Current.CloseToTrayNoticeShown);
    }

    [Fact]
    public void A_file_held_unreadable_is_never_written_over()
    {
        File.WriteAllText(Committed, """{"laterChoice":3}""");
        var startup = new StartupFile(data.Path);

        using (File.Open(Committed, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(startup.Update(choices => choices with { CloseToTrayNoticeShown = true }));
        }

        Assert.Equal("""{"laterChoice":3}""", File.ReadAllText(Committed));
    }

    [Fact]
    public void A_write_that_fails_says_so_and_changes_nothing()
    {
        File.WriteAllText(Committed, """{"laterChoice":4}""");
        var startup = new StartupFile(data.Path);

        using (data.DenyCreatingFiles())
        {
            Assert.False(startup.Update(choices => choices with { CloseToTrayNoticeShown = true }));
        }

        Assert.False(startup.Current.CloseToTrayNoticeShown);
        Assert.Equal("""{"laterChoice":4}""", File.ReadAllText(Committed));
        Assert.False(File.Exists(Committed + ".new"));
    }

    [Fact]
    public void The_mark_never_reaches_settings_json_or_an_export()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetCloseToTray(true).IsSaved);
        Assert.True(new StartupFile(data.Path).Update(choices => choices with { CloseToTrayNoticeShown = true }));
        using var elsewhere = new ScratchFolder();
        var export = elsewhere.File("this-pc.tpsettings");

        Assert.True(settings.Export(export).IsSaved);

        Assert.DoesNotContain("Notice", File.ReadAllText(data.File(SettingsStore.FileName)), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Notice", File.ReadAllText(export), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("standard")]
    [InlineData("high-quality")]
    public void The_chosen_model_set_and_processor_only_are_committed_beside_the_other_choices_and_read_by_the_next_run(string set)
    {
        File.WriteAllText(Committed, """{"laterChoice":5,"startInPassThrough":true}""");
        var startup = new StartupFile(data.Path);
        Assert.Null(startup.Current.LocalModelSet);
        Assert.False(startup.Current.LocalProcessorOnly);

        Assert.True(startup.Update(choices => choices with { LocalModelSet = set, LocalProcessorOnly = true }));

        var written = JsonNode.Parse(File.ReadAllText(Committed))!.AsObject();
        Assert.Equal(set, (string?)written["localModelSet"]);
        Assert.True(written["localProcessorOnly"]!.GetValue<bool>());
        Assert.True(written["startInPassThrough"]!.GetValue<bool>());
        Assert.Equal(5, (int)written["laterChoice"]!);
        var next = new StartupFile(data.Path).Current;
        Assert.Equal(set, next.LocalModelSet);
        Assert.True(next.LocalProcessorOnly);
        Assert.True(next.StartInPassThrough);
        Assert.False(File.Exists(Committed + ".new"));
    }

    [Fact]
    public void Automatic_and_no_chosen_set_are_no_fields_so_every_choice_at_its_default_leaves_no_file()
    {
        var startup = new StartupFile(data.Path);
        Assert.True(startup.Update(choices => choices with { LocalModelSet = "high-quality" }));
        Assert.True(startup.Update(choices => choices with { LocalProcessorOnly = true }));

        Assert.True(startup.Update(choices => choices with { LocalProcessorOnly = false }));
        var left = JsonNode.Parse(File.ReadAllText(Committed))!.AsObject();
        Assert.False(left.ContainsKey("localProcessorOnly"));
        Assert.Equal("high-quality", (string?)left["localModelSet"]);

        Assert.True(startup.Update(choices => choices with { LocalModelSet = null }));
        Assert.False(File.Exists(Committed));
        Assert.Equal(StartupChoices.Defaults, new StartupFile(data.Path).Current);
    }

    [Fact]
    public void A_model_set_this_build_does_not_offer_is_refused_and_nothing_is_written()
    {
        var startup = new StartupFile(data.Path);

        Assert.Throws<ArgumentException>(() => startup.Update(choices => choices with { LocalModelSet = "ultra" }));

        Assert.False(File.Exists(Committed));
        Assert.Null(startup.Current.LocalModelSet);
    }

    [Fact]
    public void The_chosen_model_set_and_processor_only_never_reach_settings_json_or_an_export()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetCloseToTray(true).IsSaved);
        Assert.True(new StartupFile(data.Path).Update(choices => choices with { LocalModelSet = "high-quality", LocalProcessorOnly = true }));
        using var elsewhere = new ScratchFolder();
        var export = elsewhere.File("this-pc.tpsettings");

        Assert.True(settings.Export(export).IsSaved);

        foreach (var text in new[] { File.ReadAllText(data.File(SettingsStore.FileName)), File.ReadAllText(export) })
        {
            Assert.DoesNotContain("localModelSet", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("high-quality", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ProcessorOnly", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Importing_settings_leaves_this_pcs_model_set_and_processing_choice_as_they_were()
    {
        var settings = SettingsStore.Open(data.Path);
        using var elsewhere = new ScratchFolder();
        var export = elsewhere.File("other-pc.tpsettings");
        Assert.True(settings.Export(export).IsSaved);
        var startup = new StartupFile(data.Path);
        Assert.True(startup.Update(choices => choices with { LocalModelSet = "standard", LocalProcessorOnly = true }));
        var before = File.ReadAllText(Committed);

        var read = settings.ReadImport(export);
        Assert.NotNull(read.Import);
        Assert.True(settings.Import(read.Import!).IsSaved);

        Assert.Equal(before, File.ReadAllText(Committed));
        Assert.Equal("standard", new StartupFile(data.Path).Current.LocalModelSet);
    }
}

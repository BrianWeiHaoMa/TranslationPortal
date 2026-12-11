using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>Creating, editing, deleting, and selecting profiles (G16), and the context's limit (P6).</summary>
public sealed class ProfileTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void A_profile_is_created_edited_and_selected_keeping_its_identity()
    {
        var settings = SettingsStore.Open(folder.Path);
        var created = settings.CreateProfile("Apex", Language.Japanese, Language.English, "Apex Legends.");
        Assert.Equal(SettingsOutcome.Saved, created.Outcome);
        var id = created.ProfileId!;
        Assert.Equal(id, settings.Current.SelectedProfileId);
        Assert.Equal(id, SettingsStore.Open(folder.Path).Current.SelectedProfileId);

        Assert.True(settings.EditProfile(id, "Apex – Mandarin", Language.MandarinChinese, Language.English, "Still Apex.").IsSaved);
        Assert.True(settings.SelectProfile(id).IsSaved);

        Assert.Equal(new Profile(id, "Apex – Mandarin", Language.MandarinChinese, Language.English, "Still Apex."), settings.Current.SelectedProfile);
        Assert.Single(settings.Current.Profiles);
    }

    [Fact]
    public void Deleting_the_selected_profile_leaves_none_selected()
    {
        var settings = SettingsStore.Open(folder.Path);
        var first = settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        var second = settings.CreateProfile("Second", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.Equal(first, settings.Current.SelectedProfileId);
        Assert.True(settings.SelectProfile(second).IsSaved);

        Assert.True(settings.DeleteProfile(second).IsSaved);

        Assert.Null(settings.Current.SelectedProfileId);
        Assert.Equal([first], settings.Current.Profiles.Select(profile => profile.Id));
        Assert.True(settings.CreateProfile("Third", Language.English, Language.Japanese, "").IsSaved);
        Assert.Null(settings.Current.SelectedProfileId);
        Assert.Null(SettingsStore.Open(folder.Path).Current.SelectedProfileId);
    }

    [Fact]
    public void Creating_after_deleting_the_last_profile_selects_only_on_a_successful_save()
    {
        var settings = SettingsStore.Open(folder.Path);
        var first = settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(settings.DeleteProfile(first).IsSaved);
        var empty = settings.Current;

        using (folder.DenyCreatingFiles())
        {
            Assert.Equal(SettingsOutcome.NotSaved, settings.CreateProfile("Refused", Language.English, Language.Japanese, "").Outcome);
        }

        Assert.Same(empty, settings.Current);
        var reopened = SettingsStore.Open(folder.Path);
        Assert.Empty(reopened.Current.Profiles);
        Assert.Null(reopened.Current.SelectedProfileId);
        var next = reopened.CreateProfile("Next", Language.English, Language.Japanese, "").ProfileId!;
        Assert.Equal(next, SettingsStore.Open(folder.Path).Current.SelectedProfileId);
    }

    [Fact]
    public void Deleting_another_profile_keeps_the_selection()
    {
        var settings = SettingsStore.Open(folder.Path);
        var first = settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        var second = settings.CreateProfile("Second", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(settings.SelectProfile(first).IsSaved);

        Assert.True(settings.DeleteProfile(second).IsSaved);

        Assert.Equal(first, settings.Current.SelectedProfileId);
    }

    [Fact]
    public void A_profile_that_does_not_exist_cannot_be_edited_deleted_or_selected()
    {
        var settings = SettingsStore.Open(folder.Path);
        var before = settings.Current;

        Assert.Equal(SettingsOutcome.Refused, settings.EditProfile("missing", "X", Language.Japanese, Language.English, "").Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.DeleteProfile("missing").Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SelectProfile("missing").Outcome);

        Assert.Same(before, settings.Current);
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void A_language_outside_those_translationportal_offers_is_refused()
    {
        var settings = SettingsStore.Open(folder.Path);

        var result = settings.CreateProfile("Odd", (Language)99, Language.English, "");

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.Empty(settings.Current.Profiles);
    }

    [Fact]
    public void A_profile_needs_a_name_and_profiles_are_told_apart_by_identity_not_name()
    {
        var settings = SettingsStore.Open(folder.Path);
        var first = settings.CreateProfile("Friends", Language.Japanese, Language.English, "").ProfileId!;
        var second = settings.CreateProfile("Friends", Language.MandarinChinese, Language.English, "").ProfileId!;

        Assert.Equal(SettingsOutcome.Refused, settings.CreateProfile("  ", Language.Japanese, Language.English, "").Outcome);
        Assert.True(settings.SelectProfile(second).IsSaved);

        Assert.NotEqual(first, second);
        Assert.Equal(Language.MandarinChinese, SettingsStore.Open(folder.Path).Current.SelectedProfile!.UserLanguage);
    }

    [Fact]
    public void Text_holding_half_a_character_is_refused_rather_than_saved_as_other_text()
    {
        var settings = SettingsStore.Open(folder.Path);
        var halfEmoji = "Cut at the limit " + "\uD83D";

        Assert.Equal(SettingsOutcome.Refused, settings.CreateProfile("Apex", Language.Japanese, Language.English, halfEmoji).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.CreateProfile("\uDE00Apex", Language.Japanese, Language.English, "").Outcome);
        Assert.True(settings.CreateProfile("Apex 😀", Language.Japanese, Language.English, "😀").IsSaved);

        Assert.Equal(["Apex 😀"], SettingsStore.Open(folder.Path).Current.Profiles.Select(profile => profile.Name));
    }

    [Fact]
    public void A_context_of_two_thousand_code_units_is_saved_whole()
    {
        var settings = SettingsStore.Open(folder.Path);
        var context = string.Concat(Enumerable.Repeat("ミカ is Captain M. ", 200))[..2000];

        var id = settings.CreateProfile("Long", Language.Japanese, Language.English, context).ProfileId!;

        Assert.Equal(context, SettingsStore.Open(folder.Path).Current.FindProfile(id)!.Context);
    }

    [Fact]
    public void A_context_of_two_thousand_and_one_code_units_is_refused_and_nothing_changes()
    {
        var settings = SettingsStore.Open(folder.Path);
        var id = settings.CreateProfile("Short", Language.Japanese, Language.English, "short").ProfileId!;
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));

        var created = settings.CreateProfile("Long", Language.Japanese, Language.English, new string('a', 2001));
        var edited = settings.EditProfile(id, "Short", Language.Japanese, Language.English, new string('a', 2001));

        Assert.Equal(SettingsOutcome.Refused, created.Outcome);
        Assert.Equal(SettingsOutcome.Refused, edited.Outcome);
        Assert.Null(created.ProfileId);
        Assert.Equal("short", settings.Current.FindProfile(id)!.Context);
        Assert.Single(settings.Current.Profiles);
        Assert.Equal(before, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void The_context_limit_counts_utf16_code_units_so_a_thousand_emoji_fit_and_a_thousand_and_one_do_not()
    {
        var settings = SettingsStore.Open(folder.Path);
        var thousand = string.Concat(Enumerable.Repeat("😀", 1000));

        var fits = settings.CreateProfile("Emoji", Language.Japanese, Language.English, thousand);
        var tooLong = settings.CreateProfile("More emoji", Language.Japanese, Language.English, thousand + "😀");

        Assert.Equal(SettingsOutcome.Saved, fits.Outcome);
        Assert.Equal(thousand, SettingsStore.Open(folder.Path).Current.FindProfile(fits.ProfileId!)!.Context);
        Assert.Equal(SettingsOutcome.Refused, tooLong.Outcome);
        Assert.Single(settings.Current.Profiles);
    }
}

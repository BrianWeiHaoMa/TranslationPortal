using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>A duplicated profile is saved right after its source, and stays there at the next start (G16, G23).</summary>
public sealed class ProfileDuplicateTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void A_copy_lands_right_after_its_source_and_keeps_that_place_after_a_restart()
    {
        var settings = SettingsStore.Open(folder.Path);
        var first = settings.CreateProfile("First", Language.Japanese, Language.English, "Apex.").ProfileId!;
        settings.CreateProfile("Second", Language.MandarinChinese, Language.English, "");
        settings.CreateProfile("Third", Language.English, Language.Japanese, "");

        var copy = settings.CreateProfile("First (copy)", Language.Japanese, Language.English, "Apex.", afterId: first);

        Assert.True(copy.IsSaved);
        string[] expected = ["First", "First (copy)", "Second", "Third"];
        Assert.Equal(expected, settings.Current.Profiles.Select(profile => profile.Name));
        Assert.Equal(expected, SettingsStore.Open(folder.Path).Current.Profiles.Select(profile => profile.Name));
        Assert.Equal(first, settings.Current.SelectedProfileId);
    }

    [Fact]
    public void A_copy_of_the_last_profile_or_of_one_deleted_meanwhile_goes_last()
    {
        var settings = SettingsStore.Open(folder.Path);
        settings.CreateProfile("First", Language.Japanese, Language.English, "");
        var second = settings.CreateProfile("Second", Language.MandarinChinese, Language.English, "").ProfileId!;
        var gone = settings.CreateProfile("Gone", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(settings.DeleteProfile(gone).IsSaved);

        Assert.True(settings.CreateProfile("Second (copy)", Language.MandarinChinese, Language.English, "", afterId: second).IsSaved);
        Assert.True(settings.CreateProfile("Gone (copy)", Language.English, Language.Japanese, "", afterId: gone).IsSaved);

        Assert.Equal(["First", "Second", "Second (copy)", "Gone (copy)"], SettingsStore.Open(folder.Path).Current.Profiles.Select(profile => profile.Name));
    }
}

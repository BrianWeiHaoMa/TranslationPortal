using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>Subscribers are handed the whole document: the current one at once, then each one saved (Composition Settings).</summary>
public sealed class SettingsChangeTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void A_subscriber_gets_the_current_document_at_once_then_each_saved_document_whole()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        var handed = new List<SettingsDocument>();

        using var subscription = settings.Subscribe(handed.Add);
        var id = settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
        var second = settings.CreateProfile("Second", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(settings.SelectProfile(second).IsSaved);

        Assert.Equal(4, handed.Count);
        Assert.Equal(0.5, handed[0].OutgoingOriginalVolume);
        Assert.Empty(handed[0].Profiles);
        Assert.Equal(0.5, handed[1].OutgoingOriginalVolume);
        Assert.Single(handed[1].Profiles);
        Assert.Equal(id, handed[1].SelectedProfileId);
        Assert.Equal([id, second], handed[2].Profiles.Select(profile => profile.Id));
        Assert.Equal(id, handed[2].SelectedProfileId);
        Assert.Equal(second, handed[3].SelectedProfileId);
        Assert.Same(settings.Current, handed[3]);
    }

    [Fact]
    public void A_refused_change_hands_nothing_to_subscribers()
    {
        var settings = SettingsStore.Open(folder.Path);
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);
        handed.Clear();

        Assert.Equal(SettingsOutcome.Refused, settings.SetOutgoingVoiceVolume(0).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SelectProfile("missing").Outcome);

        Assert.Empty(handed);
    }

    [Fact]
    public void A_subscriber_that_unsubscribed_gets_nothing_more()
    {
        var settings = SettingsStore.Open(folder.Path);
        var handed = new List<SettingsDocument>();
        var subscription = settings.Subscribe(handed.Add);
        subscription.Dispose();

        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);

        Assert.Single(handed);
    }

    [Fact]
    public void A_subscriber_that_throws_does_not_keep_the_document_from_the_others()
    {
        var settings = SettingsStore.Open(folder.Path);
        var failing = false;
        using var first = settings.Subscribe(_ =>
        {
            if (failing)
            {
                throw new InvalidOperationException("subscriber failed");
            }
        });
        var handed = new List<SettingsDocument>();
        using var second = settings.Subscribe(handed.Add);
        failing = true;

        Assert.Throws<AggregateException>(() => settings.SetOutgoingOriginalVolume(0.5));

        Assert.Equal(0.5, handed[^1].OutgoingOriginalVolume);
        Assert.Equal(0.5, settings.Current.OutgoingOriginalVolume);
    }

    [Fact]
    public void A_subscriber_that_fails_on_the_first_document_is_not_kept()
    {
        var settings = SettingsStore.Open(folder.Path);
        var calls = 0;

        Assert.Throws<AggregateException>(() => settings.Subscribe(_ =>
        {
            calls++;
            throw new InvalidOperationException("subscriber failed");
        }));
        var result = settings.CreateProfile("Apex", Language.Japanese, Language.English, "");

        Assert.Equal(1, calls);
        Assert.NotNull(result.ProfileId);
    }

    [Fact]
    public void A_subscriber_cannot_change_settings_while_it_is_handed_a_document()
    {
        var settings = SettingsStore.Open(folder.Path);
        var nested = new List<SettingsResult>();
        using var meddler = settings.Subscribe(document =>
        {
            if (document.OutgoingOriginalVolume == 0.5)
            {
                nested.Add(settings.SetOutgoingOriginalVolume(0.0));
            }
        });
        var handed = new List<SettingsDocument>();
        using var later = settings.Subscribe(handed.Add);

        Assert.Throws<AggregateException>(() => settings.SetOutgoingOriginalVolume(0.5));

        Assert.Empty(nested);
        Assert.Equal(0.5, handed[^1].OutgoingOriginalVolume);
        Assert.Equal(0.5, SettingsStore.Open(folder.Path).Current.OutgoingOriginalVolume);
    }

    [Fact]
    public void A_document_handed_out_never_changes_afterwards()
    {
        var settings = SettingsStore.Open(folder.Path);
        var first = settings.Current;

        Assert.True(settings.CreateProfile("Apex", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);

        Assert.Empty(first.Profiles);
        Assert.Equal(0.0, first.OutgoingOriginalVolume);
    }
}

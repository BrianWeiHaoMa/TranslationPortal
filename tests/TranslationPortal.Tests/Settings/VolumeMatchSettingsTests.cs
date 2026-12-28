using TranslationPortal.Directions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

public sealed class VolumeMatchSettingsTests
{
    [Fact]
    public void A_broken_subscriber_cannot_strand_a_committed_apply_or_prevent_undo()
    {
        using var run = new VolumeMatchRig();
        var offer = run.Offer();
        using (run.Settings.Subscribe(document =>
        {
            if (document.OutgoingVoiceVolume == offer.Suggested)
            {
                throw new InvalidOperationException("Subscriber failed.");
            }
        }))
        {
            Assert.Throws<AggregateException>(() => run.Act("apply", offer.Token));
        }

        Assert.Equal(offer.Suggested, run.Settings.Current.OutgoingVoiceVolume);
        var undo = Assert.IsType<VolumeMatchOffer>(run.Match.Offer);
        Assert.True(run.Act("undo", undo.Token).Accepted);
    }

    [Fact]
    public async Task A_cancel_while_apply_waits_for_settings_prevents_the_write()
    {
        using var run = new VolumeMatchRig();
        var offer = run.Offer();
        var rig = run.Rig;
        Assert.True(run.Act("preview", offer.Token).Accepted);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var subscription = run.Settings.Subscribe(document =>
        {
            if (document.MonitorVolume == 0.3)
            {
                entered.Set();
                release.Wait();
            }
        });
        var other = Task.Run(() => run.Settings.SetMonitorVolume(0.3));
        Task<IntentAnswer> apply;
        try
        {
            Assert.True(entered.Wait(EventWait.Limit));
            apply = rig.Directions.HandVolumeMatch("apply", offer.Token);
            await rig.Directions.Drained().WaitAsync(EventWait.Limit);
            Assert.False(apply.IsCompleted);
            var duplicate = rig.Directions.HandVolumeMatch("apply", offer.Token);
            Assert.False(DirectionsRig.AnswerTo(duplicate).Accepted);
            rig.Cancel();
        }
        finally
        {
            release.Set();
            await other.WaitAsync(EventWait.Limit);
        }

        Assert.False((await apply.WaitAsync(EventWait.Limit)).Accepted);
        Assert.Null(run.Match.Offer);
        Assert.Equal(0.4, run.Settings.Current.OutgoingVoiceVolume);
    }

    [Fact]
    public async Task A_held_match_save_does_not_block_a_call_switch_or_resurrect_the_offer_after_it()
    {
        using var run = new VolumeMatchRig();
        var offer = run.Offer();
        var rig = run.Rig;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var subscription = run.Settings.Subscribe(document =>
        {
            if (document.OutgoingVoiceVolume == offer.Suggested)
            {
                entered.Set();
                release.Wait();
            }
        });
        var save = rig.Directions.HandVolumeMatch("apply", offer.Token);
        try
        {
            Assert.True(entered.Wait(EventWait.Limit));
            var call = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough));
            Assert.True((await call.WaitAsync(EventWait.Limit)).Accepted);
            await rig.Directions.Drained().WaitAsync(EventWait.Limit);
            Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
            Assert.False(save.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        Assert.True((await save.WaitAsync(EventWait.Limit)).Accepted);
        Assert.Null(run.Match.Offer);
    }

    [Fact]
    public void Apply_and_undo_survive_failed_moves_and_round_trip_only_the_voice_gain()
    {
        using var run = new VolumeMatchRig(original: 0.5);
        var rig = run.Rig;
        var offer = run.Offer();
        var before = run.Settings.Current;
        CheckAction("apply", offer, 0.25);
        var undo = Assert.IsType<VolumeMatchOffer>(run.Match.Offer);
        Assert.True(undo.Applied);
        Assert.NotEqual(offer.Token, undo.Token);
        Assert.False(run.Act("apply", undo.Token).Accepted);
        CheckAction("undo", undo, 0.4);
        Assert.Null(run.Match.Offer);

        void CheckAction(string action, VolumeMatchOffer choice, double expected)
        {
            var unchanged = run.Settings.Current;
            var path = Path.Combine(rig.Folder, SettingsStore.FileName);
            var bytes = File.ReadAllBytes(path);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var failed = run.Act(action, choice.Token);
                Assert.False(failed.Accepted);
                Assert.False(string.IsNullOrWhiteSpace(failed.Reason));
                Assert.Same(unchanged, run.Settings.Current);
                Assert.Equal(bytes, File.ReadAllBytes(path));
                Assert.Equal(choice, run.Match.Offer);
            }

            Assert.True(run.Act(action, choice.Token).Accepted);
            Assert.False(run.Act(action, choice.Token).Accepted);
            Assert.Equal(before with { OutgoingVoiceVolume = expected }, run.Settings.Current);
            Assert.Equal(expected, rig.View.OutgoingSettings!.VoiceVolume);
            Assert.Equal(expected, SettingsStore.Open(rig.Folder).Current.OutgoingVoiceVolume);
            using var external = new ScratchFolder();
            var export = external.File("match.tpsettings");
            Assert.True(run.Settings.Export(export).IsSaved);
            var document = run.Settings.ReadImport(export).Import!.Document;
            Assert.Equal((expected, 0.5, 0.6), (document.OutgoingVoiceVolume, document.OutgoingOriginalVolume, document.MonitorVolume));
        }
    }

    [Theory]
    [InlineData("edit", false)]
    [InlineData("edit", true)]
    [InlineData("back", false)]
    [InlineData("back", true)]
    [InlineData("import", false)]
    [InlineData("import", true)]
    public void Committed_edits_win_even_when_their_document_is_queued_behind_the_action(string change, bool undo)
    {
        using var run = new VolumeMatchRig();
        var offer = run.Offer();
        if (undo)
        {
            Assert.True(run.Act("apply", offer.Token).Accepted);
            offer = run.Match.Offer!;
        }

        var rig = run.Rig;
        var settings = run.Settings;
        var prior = settings.Current.OutgoingVoiceVolume;
        using var external = new ScratchFolder();
        Task<IntentAnswer>? pending = null;
        rig.AfterView = _ =>
        {
            rig.AfterView = null;
            pending = rig.Directions.HandVolumeMatch(undo ? "undo" : "apply", offer.Token);
            if (change == "import")
            {
                var path = external.File("same.tpsettings");
                Assert.True(settings.Export(path).IsSaved);
                Assert.True(settings.Import(settings.ReadImport(path).Import!).IsSaved);
            }
            else
            {
                Assert.True(settings.SetOutgoingVoiceVolume(0.7).IsSaved);
                if (change == "back")
                {
                    Assert.True(settings.SetOutgoingVoiceVolume(prior).IsSaved);
                }
            }
        };
        Assert.True(settings.SetMonitorVolume(0.3).IsSaved);
        rig.Settle();
        Assert.False(DirectionsRig.AnswerTo(pending!).Accepted);
        rig.Settle();
        Assert.Null(run.Match.Offer);
        Assert.Equal(change == "edit" ? 0.7 : prior, SettingsStore.Open(rig.Folder).Current.OutgoingVoiceVolume);
    }

    [Fact]
    public void The_matched_gain_reaches_the_call_without_changing_the_mic_or_headphone_mix()
    {
        using var run = new VolumeMatchRig(original: 0.5);
        var rig = run.Rig;
        var offer = run.Offer();
        Assert.True(run.Act("apply", offer.Token).Accepted);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.AcknowledgeEachEntry = true;
        var before = run.Phones.Handed.Length;
        run.Mic.Sound = _ => 0.125f;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(400));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        // Read inside each plateau, away from the 16/24 kHz to 48 kHz resampler's step response.
        var cable = rig.Cable!;
        Assert.Equal(0.0625f, cable.Handed[^24_000], 5);
        var voiceStart = cable.Handed.Length;
        rig.EndRecognize("Test");
        rig.EndTranslate("Test.");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromMilliseconds(300)));
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.0625f, cable.Handed[voiceStart + 14_400], 5);
        Assert.Equal(0.15f, Assert.Single(Signals.NonSilent(run.Phones.Handed[before..]).Distinct()));
    }
}

using TranslationPortal.Audio;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// The headphones (Composition Audio): the chosen playback endpoint, never VB-CABLE's, with its presence at every change;
/// clips and the product's sounds mixed on it, each clip with its start, its end, and a stop by its identifier; nothing
/// of it while the headphones are missing (G30), and nothing of it on the virtual microphone (R2).
/// </summary>
public sealed class HeadphonesTests
{
    private const int Rate = 48_000;
    private const string CablePlaybackName = "CABLE Input (VB-Audio Virtual Cable)";

    private static readonly DeviceChoice Chosen = new("headphones-1", "Headphones (USB Audio)");

    [Fact]
    public void Chosen_headphones_open_as_a_second_stream_and_are_reported_present()
    {
        var rig = new AudioRig();

        var headphones = rig.ChooseHeadphones();

        Assert.True(headphones.Stream!.IsRunning);
        Assert.True(rig.Cable!.Stream!.IsRunning);
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, Chosen, true, Chosen.Id), rig.Presence.Last());
    }

    [Theory]
    [InlineData("cable-playback", CablePlaybackName)]
    [InlineData("an-identifier-gone", CablePlaybackName)]
    public void A_choice_naming_the_cables_playback_endpoint_is_missing_and_nothing_handed_to_the_headphones_reaches_the_cable(string id, string name)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var choice = new DeviceChoice(id, name);

        rig.Router.ChooseHeadphones(choice);
        var tookSound = rig.Router.PlaySound(ProductSound.HeadphonesTest, gain: 1);
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(["cable-playback"], rig.Edge.Opened);
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, choice, false), rig.Presence.Last());
        Assert.False(tookSound);
        Assert.Equal([new ClipEvent(1, null, ClipEnd.LostWithEndpoint)], rig.ClipEvents);
        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void A_choice_whose_identifier_is_gone_and_whose_name_two_playback_endpoints_share_is_missing()
    {
        var rig = new AudioRig();
        rig.Edge.AddHeadphones("headphones-a", "Headphones");
        rig.Edge.AddHeadphones("headphones-b", "Headphones");
        var choice = new DeviceChoice("headphones-gone", "Headphones");

        rig.Router.ChooseHeadphones(choice);

        Assert.Equal(["cable-playback"], rig.Edge.Opened);
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, choice, false), rig.Presence.Last());
    }

    [Fact]
    public void A_choice_whose_identifier_is_gone_finds_the_only_playback_endpoint_with_its_name_beside_the_cable()
    {
        var rig = new AudioRig();
        rig.Edge.AddHeadphones("headphones-new", "Headphones (USB Audio)");

        rig.Router.ChooseHeadphones(new DeviceChoice("headphones-gone", "Headphones (USB Audio)"));

        Assert.Equal(["cable-playback", "headphones-new"], rig.Edge.Opened);
        Assert.True(rig.Presence.Last().IsPresent);
    }

    [Fact]
    public void A_sound_handed_while_a_clip_plays_starts_at_once_and_the_clip_plays_on_whole()
    {
        var clip = new Clip(1, Signals.Constant(0.25f, TimeSpan.FromSeconds(1), Rate), Rate, 1);
        var alone = new AudioRig();
        var aloneHeadphones = alone.ChooseHeadphones();
        alone.Router.PlayOnHeadphones(clip);
        alone.Edge.Advance(TimeSpan.FromSeconds(2));
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        rig.Router.PlayOnHeadphones(clip);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        var handedAtSound = headphones.FramesHanded;
        Assert.True(rig.Router.PlaySound(ProductSound.Warning, gain: 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(1_700));

        // What the sound added is the difference from the clip played alone: it begins with the next fill.
        var added = headphones.Handed.Zip(aloneHeadphones.Handed, (mixed, clipAlone) => mixed - clipAlone).ToArray();
        Assert.Equal(-1, Signals.FirstAbove(added.AsSpan(0, handedAtSound), 0));
        Assert.InRange(Signals.FirstAbove(added, 0.001f), handedAtSound, handedAtSound + (Rate / 100));
        Assert.Equal(
            [new ClipEvent(1, null, ClipEnd.PlayedWhole)],
            rig.ClipEvents.Where(clipEvent => clipEvent.End is not null));
        Assert.Equal(alone.ClipEvents, rig.ClipEvents);
    }

    [Fact]
    public void Two_clips_handed_together_both_play_each_with_its_own_start_and_end()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();

        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.25f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Router.PlayOnHeadphones(new Clip(2, Signals.Constant(0.125f, TimeSpan.FromMilliseconds(500), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromSeconds(2));

        var handed = headphones.Handed;
        Assert.Equal(Rate / 2, handed.Count(sample => sample == 0.375f));
        Assert.Equal(Rate / 2, handed.Count(sample => sample == 0.25f));
        var events = rig.ClipEvents.ToList();
        Assert.Equal(4, events.Count);
        Assert.Equal(events.Single(e => e.ClipId == 1 && e.StartedAt is not null).StartedAt, events.Single(e => e.ClipId == 2 && e.StartedAt is not null).StartedAt);
        Assert.Equal([new ClipEvent(2, null, ClipEnd.PlayedWhole), new ClipEvent(1, null, ClipEnd.PlayedWhole)], events.Where(e => e.End is not null));
        Assert.True(rig.ArrivalOf(events[^1]) >= headphones.InstantOfFrame(Signals.LastAbove(handed, 0) + 1), "The end was reported before the last sample played.");
    }

    [Fact]
    public void Of_two_clips_playing_the_one_stopped_ends_stopped_and_the_other_plays_whole()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.25f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Router.PlayOnHeadphones(new Clip(2, Signals.Constant(0.125f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        var handedAtStop = headphones.FramesHanded;
        rig.Router.StopOnHeadphones(2);
        rig.Edge.Advance(TimeSpan.FromSeconds(2));

        var handed = headphones.Handed;
        Assert.DoesNotContain(0.375f, handed[handedAtStop..]);
        Assert.Equal(Rate, handed.Count(sample => sample >= 0.25f));
        var ends = rig.ClipEvents.Where(e => e.End is not null).ToList();
        Assert.Equal([new ClipEvent(2, null, ClipEnd.Stopped), new ClipEvent(1, null, ClipEnd.PlayedWhole)], ends);
    }

    [Fact]
    public void A_clips_start_is_the_instant_its_first_sample_began_to_play_at_the_headphones()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        rig.Edge.Advance(TimeSpan.FromMilliseconds(35));

        rig.Router.PlayOnHeadphones(new Clip(7, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(200), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        var started = rig.ClipEvents.First();
        var firstPlayed = headphones.InstantOfFrame(Signals.FirstAbove(headphones.Handed, 0));
        Assert.Equal(7, started.ClipId);
        Assert.InRange((started.StartedAt!.Value - firstPlayed).Ticks, -1, 1);
        Assert.True(rig.ArrivalOf(started) >= firstPlayed, "The start was reported before the clip began to play.");
    }

    [Fact]
    public void Handed_while_the_headphones_are_missing_a_sound_never_plays_and_a_clip_ends_lost_even_once_they_return()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        headphones.Remove();

        var tookSound = rig.Router.PlaySound(ProductSound.Warning, gain: 1);
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        headphones.Return();
        rig.Edge.Advance(TimeSpan.FromSeconds(2));

        Assert.False(tookSound);
        Assert.Equal([new ClipEvent(1, null, ClipEnd.LostWithEndpoint)], rig.ClipEvents);
        Assert.True(headphones.Stream!.IsRunning);
        Assert.All(headphones.Handed, sample => Assert.Equal(0f, sample));
        Assert.True(rig.Presence.Last().IsPresent);
    }

    [Fact]
    public void Unplugged_while_a_clip_plays_they_are_reported_missing_and_the_clip_ends_once_lost_and_plugged_in_again_the_next_clip_plays()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        headphones.Remove();
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, Chosen, false), rig.Presence.Last());
        Assert.Single(rig.ClipEvents, e => e.End is not null);
        Assert.Equal(new ClipEvent(1, null, ClipEnd.LostWithEndpoint), rig.ClipEvents.Last());

        headphones.Return();
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, Chosen, true, Chosen.Id), rig.Presence.Last());
        rig.Router.PlayOnHeadphones(new Clip(2, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(200), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(Rate / 5, headphones.Handed.Count(sample => sample == 0.5f));
        Assert.Equal(new ClipEvent(2, null, ClipEnd.PlayedWhole), rig.ClipEvents.Last());
        Assert.Single(rig.ClipEvents, e => e.ClipId == 1 && e.End is not null);
    }

    [Fact]
    public void With_the_headphones_present_nothing_handed_to_them_arrives_at_the_virtual_microphone()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones();

        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(300), Rate), Rate, 1));
        foreach (var sound in Enum.GetValues<ProductSound>())
        {
            Assert.True(rig.Router.PlaySound(sound, gain: 1));
        }

        rig.Edge.Advance(TimeSpan.FromSeconds(2));

        Assert.Contains(0.5f, headphones.Handed);
        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void A_clip_on_each_endpoint_reports_under_its_own_identifier_and_one_identifier_is_never_playing_on_both()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones();
        rig.Router.Play(new Clip(1, Signals.Constant(0.25f, TimeSpan.FromSeconds(1), Rate), Rate, 1));

        Assert.Throws<InvalidOperationException>(() => rig.Router.PlayOnHeadphones(new Clip(1, [0.5f], Rate, 1)));
        rig.Router.PlayOnHeadphones(new Clip(2, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        Assert.Throws<InvalidOperationException>(() => rig.Router.Play(new Clip(2, [0.5f], Rate, 1)));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));
        rig.Router.StopOnHeadphones(1);
        rig.Router.Stop(2);
        rig.Edge.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(Rate, rig.Cable!.Handed.Count(sample => sample == 0.25f));
        Assert.Equal(Rate, headphones.Handed.Count(sample => sample == 0.5f));
        Assert.Equal(
            [new ClipEvent(1, null, ClipEnd.PlayedWhole), new ClipEvent(2, null, ClipEnd.PlayedWhole)],
            rig.ClipEvents.Where(e => e.End is not null).OrderBy(e => e.ClipId));
        Assert.Equal(2, rig.ClipEvents.Count(e => e.StartedAt is not null));
    }

    [Fact]
    public void Each_of_the_eight_sounds_is_short_and_not_silent_and_no_two_have_the_same_samples()
    {
        var heard = new List<float[]>();
        foreach (var sound in Enum.GetValues<ProductSound>())
        {
            var rig = new AudioRig();
            var headphones = rig.ChooseHeadphones();
            Assert.True(rig.Router.PlaySound(sound, gain: 1));
            rig.Edge.Advance(TimeSpan.FromSeconds(2));
            var handed = headphones.Handed;
            var first = Signals.FirstAbove(handed, 0);
            var last = Signals.LastAbove(handed, 0);
            Assert.True(first >= 0, $"{sound} is silent.");
            Assert.True(handed.Max(Math.Abs) > 0.1f, $"{sound} is too quiet to hear.");
            Assert.True(last - first < Rate, $"{sound} lasts a second or more.");
            heard.Add(handed[first..(last + 1)]);
        }

        Assert.Equal(9, heard.Count);
        for (var one = 0; one < heard.Count; one++)
        {
            for (var other = one + 1; other < heard.Count; other++)
            {
                Assert.False(heard[one].SequenceEqual(heard[other]), $"Sounds {one} and {other} share their samples.");
            }
        }
    }

    [Fact]
    public void Shutdown_closes_the_headphones_stream_and_a_clip_playing_there_ends_lost()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        rig.Router.Shutdown();

        Assert.True(headphones.Stream!.IsDisposed);
        Assert.Equal(new ClipEvent(1, null, ClipEnd.LostWithEndpoint), rig.ClipEvents.Last());
        Assert.False(rig.Router.PlaySound(ProductSound.Warning, gain: 1));
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(60, false)]
    public void A_headphone_clip_with_a_latest_start_plays_at_equality_and_expires_when_render_ahead_passes_it(int aheadMs, bool plays)
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.FromMilliseconds(aheadMs));
        var deadline = rig.Clock.Now + TimeSpan.FromMilliseconds(20);
        var voice = Signals.Constant(0.5f, TimeSpan.FromMilliseconds(150), Rate);
        rig.Router.PlayOnHeadphones(new Clip(1, voice, Rate, 1) { LatestStart = deadline });

        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.True(rig.Clock.Now < deadline);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(350));

        if (plays)
        {
            var first = Signals.FirstAbove(headphones.Handed, 0);
            Assert.Equal(deadline, headphones.InstantOfFrame(first));
            Assert.Equal(voice, Signals.NonSilent(headphones.Handed));
            Assert.Equal([new ClipEvent(1, deadline, null), new ClipEvent(1, null, ClipEnd.PlayedWhole)], rig.ClipEvents);
        }
        else
        {
            Assert.Empty(Signals.NonSilent(headphones.Handed));
            Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], rig.ClipEvents);
        }
    }

    [Fact]
    public void An_expiring_headphone_clip_leaves_concurrent_clips_and_sounds_uninterrupted_and_a_started_clip_finishes_past_its_latest_start()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.FromMilliseconds(60));
        var started = Signals.Constant(0.25f, TimeSpan.FromMilliseconds(300), Rate);
        var expired = Signals.Constant(0.5f, TimeSpan.FromMilliseconds(150), Rate);

        // Clip 1 starts within its deadline (60 ms == 60 ms) even though its tail plays 300 ms later, well past LatestStart.
        rig.Router.PlayOnHeadphones(new Clip(1, started, Rate, 1) { LatestStart = rig.Clock.Now + TimeSpan.FromMilliseconds(60) });
        rig.Edge.Advance(TimeSpan.FromMilliseconds(40));
        Assert.True(rig.Router.PlaySound(ProductSound.IncomingTurnedOn, gain: 1));

        // Clip 2's LatestStart is already passed by the 60 ms render-ahead at fill time, while Clip 1 and the sound play on.
        rig.Router.PlayOnHeadphones(new Clip(2, expired, Rate, 1) { LatestStart = rig.Clock.Now + TimeSpan.FromMilliseconds(20) });
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        var ends = rig.ClipEvents.Where(e => e.End is not null).ToList();
        Assert.Equal([new ClipEvent(2, null, ClipEnd.Expired), new ClipEvent(1, null, ClipEnd.PlayedWhole)], ends);
        Assert.DoesNotContain(rig.ClipEvents, e => e.ClipId == 2 && e.StartedAt is not null);
        Assert.Single(rig.ClipEvents, e => e.ClipId == 1 && e.StartedAt is not null);
        Assert.DoesNotContain(headphones.Handed, sample => sample >= 0.70f);
        Assert.Contains(headphones.Handed, sample => sample == 0.25f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stopping_or_losing_a_timed_headphone_clip_before_fill_keeps_that_end_reason(bool removeHeadphones)
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones();
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(150), Rate), Rate, 1) { LatestStart = rig.Clock.Now });

        if (removeHeadphones)
        {
            headphones.Remove();
        }
        else
        {
            rig.Router.StopOnHeadphones(1);
        }

        rig.Edge.Advance(TimeSpan.FromMilliseconds(350));

        var expected = removeHeadphones ? ClipEnd.LostWithEndpoint : ClipEnd.Stopped;
        Assert.Equal([new ClipEvent(1, null, expected)], rig.ClipEvents);
        Assert.Empty(Signals.NonSilent(headphones.Handed));
    }

    [Fact]
    public void A_headphone_buffer_that_has_already_run_dry_cannot_promise_a_past_frame()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.Zero);
        var deadline = rig.Clock.Now + StandInAudioEdge.Period;
        rig.Router.PlayOnHeadphones(new Clip(1, [0.5f, 0.5f], Rate, 1) { LatestStart = deadline });

        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.Empty(Signals.NonSilent(headphones.Handed));
        Assert.Empty(rig.ClipEvents);

        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], rig.ClipEvents);
    }

    [Fact]
    public void Stopping_another_headphone_clip_during_an_expiry_callback_hands_nothing_more_of_it_in_that_fill()
    {
        var rig = new AudioRig();
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.FromMilliseconds(60));
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.25f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(20));
        var handedBeforeExpiry = headphones.FramesHanded;
        rig.Answer = heard =>
        {
            if (heard is ClipEvent { ClipId: 2, End: ClipEnd.Expired })
            {
                rig.Router.StopOnHeadphones(1);
            }
        };

        rig.Router.PlayOnHeadphones(new Clip(2, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(100), Rate), Rate, 1)
        {
            LatestStart = rig.Clock.Now + TimeSpan.FromMilliseconds(20),
        });
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.All(headphones.Handed[handedBeforeExpiry..], sample => Assert.Equal(0f, sample));
        Assert.Contains(new ClipEvent(1, null, ClipEnd.Stopped), rig.ClipEvents);
        Assert.Contains(new ClipEvent(2, null, ClipEnd.Expired), rig.ClipEvents);
    }
}

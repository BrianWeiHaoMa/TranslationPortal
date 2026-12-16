using System.Collections.Concurrent;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Audio with its edge calling back on one thread (captured sound, fills, played reports, endpoint changes) while its
/// caller sets and confirms the microphone gain, plays and stops clips, and chooses the microphone on another, as once a
/// real audio thread drives the edge (Composition Audio and Directions; G6). Both threads pass a barrier at each round of
/// one edge period, so every round races the two, and only what holds under any schedule is asserted.
/// </summary>
public sealed class ConcurrencyTests
{
    private const int Rounds = 6_000;

    /// <summary>A clip's level, the microphone's sound while its gain is 1, and while it is 0: any sum tells them apart.</summary>
    private const float ClipLevel = 0.25f;
    private const float HeardLevel = 0.0625f;
    private const float UnheardLevel = 1f;

    private static readonly TimeSpan Period = StandInAudioEdge.Period;

    [Fact]
    public void Clips_end_once_one_at_a_time_and_no_sound_at_a_gain_of_0_passes_while_the_edge_and_the_caller_race()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var start = rig.Clock.Now;
        var choices = new[] { new DeviceChoice("mic-1", "Headset Microphone"), new DeviceChoice("mic-2", "USB Microphone") };
        var first = rig.ChooseMicrophone(id: choices[0].Id, name: choices[0].Name);
        var second = rig.Edge.AddMicrophone(choices[1].Id, choices[1].Name);
        first.Sound = second.Sound = at => IsHeard(PeriodOf(at, start)) ? HeardLevel : UnheardLevel;

        var accepted = new ConcurrentQueue<long>();
        var refused = new ConcurrentQueue<long>();
        var failures = new ConcurrentQueue<Exception>();
        long nextId = 0;
        long lastAccepted = 0;
        void TryPlay()
        {
            var id = Interlocked.Increment(ref nextId);
            try
            {
                rig.Router.Play(new Clip(id, Signals.Constant(ClipLevel, ClipLength(id), 48_000), 48_000, 1));
                accepted.Enqueue(id);
                Interlocked.Exchange(ref lastAccepted, id);
            }
            catch (InvalidOperationException)
            {
                refused.Enqueue(id);
            }
        }

        // A listener calling back into Audio from its reports, on whichever thread reports, so two threads play at once.
        // It plays at each block and after a clip played whole, never after a loss: while the virtual microphone is
        // missing, Audio ends each clip at once, and answering each end with a clip would never stop.
        rig.Answer = heard =>
        {
            if (heard is ClipEvent { End: ClipEnd.PlayedWhole } or CapturedBlock)
            {
                TryPlay();
            }
            else if (heard is ClipEvent { StartedAt: not null } started && started.ClipId % 5 == 0)
            {
                rig.Router.Stop(started.ClipId);
            }
        };

        using var barrier = new Barrier(2);
        var edgeRounds = 0;
        void Run(Action<int> round)
        {
            try
            {
                for (var index = 0; index < Rounds; index++)
                {
                    barrier.SignalAndWait();
                    round(index);
                }
            }
            catch (Exception exception)
            {
                failures.Enqueue(exception);
                barrier.RemoveParticipant();
            }
        }

        var edge = new Thread(() => Run(round =>
        {
            rig.Edge.Advance(Period);
            Volatile.Write(ref edgeRounds, round + 1);
            switch (round % 97)
            {
                case 40: rig.Cable!.Remove(); break;
                case 43: rig.Cable!.Return(); break;
            }

            switch (round % 89)
            {
                case 60: first.Remove(); break;
                case 62: first.Return(); break;
            }
        }))
        { IsBackground = true };

        var caller = new Thread(() => Run(round =>
        {
            // A period's gain is set, then confirmed, a round after the edge captures it: until then its frames wait under
            // the gain of the period before, which differs at every change.
            var settled = round - 1;
            if (settled >= 0)
            {
                if (settled == 0 || IsHeard(settled) != IsHeard(settled - 1))
                {
                    rig.Router.SetMicrophoneGain(IsHeard(settled) ? 1 : 0, start + (Period * settled));
                }

                rig.Router.ConfirmMicrophoneGainThrough(start + (Period * (settled + 1)) - TimeSpan.FromTicks(1));
            }

            // Clips are given for as long as the edge is busy with its round, within a bound, so some land inside its
            // callbacks; most are refused.
            for (var attempt = 0; attempt < 4 || (attempt < 64 && Volatile.Read(ref edgeRounds) <= round); attempt++)
            {
                TryPlay();
            }

            if (round % 7 == 3)
            {
                rig.Router.Stop(Interlocked.Read(ref lastAccepted));
            }

            if (round % 50 == 25)
            {
                rig.Router.ChooseMicrophone(choices[round / 50 % 2]);
            }
        }))
        { IsBackground = true };

        edge.Start();
        caller.Start();
        Assert.True(edge.Join(TimeSpan.FromSeconds(30)) && caller.Join(TimeSpan.FromSeconds(30)), "A thread never finished: deadlock.");
        Assert.Empty(failures);
        Assert.False(rig.HeardTwoAtOnce, "The listener was called from two threads at once.");

        // The last clip given may still be playing: with no more answers, let it play out.
        rig.Answer = null;
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        AssertOneClipAtATimeEachEndingOnce(rig.ClipEvents.ToList(), accepted.ToHashSet(), refused.ToHashSet());

        // Gains are exactly 1 or 0, so anything but silence, the heard sound, a clip, or both is a fault: any trace of the
        // unheard sound, or two clips summed.
        var handed = rig.Cable!.HandedToEveryStream;
        float[] allowed = [0, HeardLevel, ClipLevel, HeardLevel + ClipLevel];
        var stray = handed.Where(sample => !allowed.Contains(sample)).Distinct().Take(5).ToList();
        Assert.True(stray.Count == 0, $"The virtual microphone carried {string.Join(", ", stray)}: sound captured at a gain of 0, or two clips.");
        Assert.Contains(handed, sample => sample is HeardLevel or HeardLevel + ClipLevel);
        Assert.Contains(handed, sample => sample is ClipLevel or HeardLevel + ClipLevel);

        // Every report of the virtual microphone is a change, one missing for each removal; the rounds end with both
        // endpoints returned, so the last report of each device says it is there.
        var presence = rig.Presence.ToList();
        var cable = presence.Where(report => report.Device == AudioDevice.VirtualMicrophone).Select(report => report.IsPresent).ToList();
        Assert.True(cable[0]);
        Assert.All(cable.Zip(cable.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.Equal(Enumerable.Range(0, Rounds).Count(round => round % 97 == 40), cable.Count(present => !present));
        Assert.True(cable[^1]);
        var lastChoosing = (Rounds - 1 - 25) / 50 * 50 + 25;
        var lastChosen = choices[lastChoosing / 50 % 2];
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, lastChosen, true, lastChosen.Id), presence.Last(report => report.Device == AudioDevice.Microphone));
    }

    [Fact]
    public void Retry_wakes_racing_endpoint_changes_headphone_choices_and_shutdown_leave_zero_open_streams()
    {
        for (var iteration = 0; iteration < 25; iteration++)
        {
            var rig = new AudioRig(StandInAudioEdge.Mono48k);
            var first = rig.Edge.AddHeadphones("hp-1", "First Headphones", StandInAudioEdge.Mono48k);
            var second = rig.Edge.AddHeadphones("hp-2", "Second Headphones", StandInAudioEdge.Mono48k);
            rig.Edge.SetDefault(EndpointFlow.Render, first, notify: false);
            first.RefusesToStart = true;
            rig.Cable!.RefusesToStart = true;
            rig.Cable.FailStream();

            var choices = new DeviceChoice?[]
            {
                new("hp-1", "First Headphones"),
                new("hp-2", "Second Headphones"),
                DeviceChoice.WindowsDefault,
                null,
            };
            rig.Router.ChooseHeadphones(choices[0]);

            var failures = new ConcurrentQueue<Exception>();
            using var barrier = new Barrier(2);
            const int raceRounds = 60;

            void Run(Action<int> step)
            {
                try
                {
                    for (var round = 0; round < raceRounds; round++)
                    {
                        barrier.SignalAndWait();
                        step(round);
                    }
                }
                catch (Exception exception)
                {
                    failures.Enqueue(exception);
                    barrier.RemoveParticipant();
                }
            }

            var timerThread = new Thread(() => Run(round =>
            {
                rig.Clock.Advance(TimeSpan.FromSeconds(2));
                if (round % 5 == 0)
                {
                    first.RefusesToStart = !first.RefusesToStart;
                    rig.Cable.RefusesToStart = !rig.Cable.RefusesToStart;
                }

                if (round % 7 == 3)
                {
                    first.FailStream();
                }

                if (round % 11 == 4)
                {
                    rig.Cable.FailStream();
                }
            }))
            { IsBackground = true };

            var callerThread = new Thread(() => Run(round =>
            {
                rig.Router.ChooseHeadphones(choices[round % choices.Length]);
                if (round % 6 == 2)
                {
                    rig.Edge.SetDefault(EndpointFlow.Render, round % 12 == 2 ? second : first);
                }

                if (round % 9 == 1)
                {
                    first.Remove();
                    first.Return();
                }

                if (round == raceRounds - 1)
                {
                    rig.Router.Shutdown();
                }
            }))
            { IsBackground = true };

            try
            {
                timerThread.Start();
                callerThread.Start();
                var timerJoined = timerThread.Join(TimeSpan.FromSeconds(20));
                var callerJoined = callerThread.Join(TimeSpan.FromSeconds(20));
                Assert.True(timerJoined && callerJoined, "Retry race deadlocked.");
                Assert.Empty(failures);
                Assert.False(rig.HeardTwoAtOnce, "The listener was called from two threads at once.");
            }
            finally
            {
                rig.Router.Shutdown();
            }

            // After Shutdown, every opened stream is disposed and advancing Clock opens nothing new.
            var openedAtShutdown = rig.Edge.Opened.Count;
            first.RefusesToStart = false;
            rig.Cable.RefusesToStart = false;
            rig.Clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(openedAtShutdown, rig.Edge.Opened.Count);
            Assert.All(first.Streams, stream => Assert.True(stream.IsDisposed));
            Assert.All(second.Streams, stream => Assert.True(stream.IsDisposed));
            Assert.All(rig.Cable.Streams, stream => Assert.True(stream.IsDisposed));
        }
    }

    /// <summary>Three periods of six take the microphone at gain 1, the other three at 0; before the first, 0.</summary>
    private static bool IsHeard(long period) => period >= 0 && period % 6 < 3;

    private static long PeriodOf(Instant at, Instant start) => at < start ? -1 : (at - start).Ticks / Period.Ticks;

    /// <summary>Empty or from 5 to 35 ms, so some clips span rounds and some end inside the call that plays them.</summary>
    private static TimeSpan ClipLength(long id) => TimeSpan.FromMilliseconds(id % 3 == 0 ? 0 : 5 + (id % 4 * 10));

    private static void AssertOneClipAtATimeEachEndingOnce(List<ClipEvent> events, HashSet<long> accepted, HashSet<long> refused)
    {
        Assert.NotEmpty(accepted);
        Assert.NotEmpty(refused);
        Assert.Contains(events, clipEvent => clipEvent.End == ClipEnd.PlayedWhole);
        Assert.Contains(events, clipEvent => clipEvent.End == ClipEnd.Stopped);
        Assert.Contains(events, clipEvent => clipEvent.End == ClipEnd.LostWithEndpoint);

        long? playing = null;
        var ended = new HashSet<long>();
        var started = new HashSet<long>();
        foreach (var clipEvent in events)
        {
            var id = clipEvent.ClipId;
            Assert.True(accepted.Contains(id), $"Clip {id} was refused or never given, yet reported.");
            Assert.False(ended.Contains(id), $"Clip {id} was reported after its end.");
            Assert.True(playing is null || playing == id, $"Clip {id} was reported while clip {playing} had not ended.");
            playing = id;
            if (clipEvent.StartedAt is not null)
            {
                Assert.True(started.Add(id), $"Clip {id} started twice.");
            }
            else
            {
                ended.Add(id);
                playing = null;
            }
        }

        Assert.Equal(accepted.Order(), ended.Order());
        Assert.Empty(accepted.Intersect(refused));
    }
}

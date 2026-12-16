using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Incremental clip resampling on high-rate endpoints (96 kHz and 192 kHz): starting long 24 kHz clips does not
/// convert the whole clip synchronously on the caller's thread, keeps continuous microphone audio unlagged with zero
/// silent dropouts across incoming, outgoing, monitor, replay, and voice-sample clips, and preserves clip accuracy and
/// lifecycle invariants (G6, G7, G12–G15, G18, G26–G30, R2).
/// </summary>
public sealed class ClipResamplingTests
{
    private const int SourceRate = 24_000;
    private static readonly TimeSpan LongClipLength = TimeSpan.FromSeconds(8);

    [Theory]
    [InlineData(96_000)]
    [InlineData(192_000)]
    public void Starting_an_eight_second_24_kHz_clip_does_not_resample_the_whole_clip_on_the_callers_thread(int endpointRate)
    {
        var rig = new AudioRig(new AudioFormat(endpointRate, 2));
        try
        {
            var headphones = rig.ChooseHeadphones(format: new AudioFormat(endpointRate, 2));
            var eightSeconds = Signals.Tone(1_000, 0.5, LongClipLength, SourceRate);
            var fullResampledBytes = Resampler.FramesAtRate(eightSeconds.Length, SourceRate, endpointRate) * sizeof(float);

            // Warm up JIT on a tiny clip so allocation checks measure Play / PlayOnHeadphones work only.
            rig.Router.Play(new Clip(1, [0.1f], SourceRate, 1));
            rig.Router.Stop(1);
            rig.Router.PlayOnHeadphones(new Clip(2, [0.1f], SourceRate, 1));
            rig.Router.StopOnHeadphones(2);

            var cableBefore = GC.GetAllocatedBytesForCurrentThread();
            rig.Router.Play(new Clip(10, eightSeconds, SourceRate, 0.8), monitorId: 11);
            var cableAllocated = GC.GetAllocatedBytesForCurrentThread() - cableBefore;
            rig.Router.Stop(10);
            rig.Router.StopOnHeadphones(11);

            var headphonesBefore = GC.GetAllocatedBytesForCurrentThread();
            rig.Router.PlayOnHeadphones(new Clip(12, eightSeconds, SourceRate, 0.8));
            var headphonesAllocated = GC.GetAllocatedBytesForCurrentThread() - headphonesBefore;
            rig.Router.StopOnHeadphones(12);

            // Whole-clip resampling at 96/192 kHz allocates > 4x the input clip size (>= 12 MB / 24 MB with List growth),
            // whereas snapshotting the mono 24 kHz input allocates only ~768 KB (<= 1/4 of fullResampledBytes).
            Assert.True(cableAllocated < fullResampledBytes / 2, $"Play allocated {cableAllocated} bytes (full buffer is {fullResampledBytes}).");
            Assert.True(headphonesAllocated < fullResampledBytes / 2, $"PlayOnHeadphones allocated {headphonesAllocated} bytes (full buffer is {fullResampledBytes}).");

            // Stopping before the first fill ends Stopped with no ClipStarted and zero frames handed.
            rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
            Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
            Assert.All(headphones.Handed, sample => Assert.Equal(0f, sample));
            Assert.Contains(new ClipEvent(10, null, ClipEnd.Stopped), rig.ClipEvents);
            Assert.Contains(new ClipEvent(12, null, ClipEnd.Stopped), rig.ClipEvents);
            Assert.DoesNotContain(rig.ClipEvents, e => e.ClipId is 10 or 12 && e.StartedAt is not null);
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Fact]
    public void Mutating_the_callers_sample_array_after_Play_or_PlayOnHeadphones_does_not_alter_what_plays()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        try
        {
            var headphones = rig.ChooseHeadphones(format: StandInAudioEdge.Mono48k);
            rig.Router.SetMonitorVolume(0.5);
            var cableSamples = Signals.Constant(0.4f, TimeSpan.FromMilliseconds(80), 48_000);
            var headphoneSamples = Signals.Constant(0.6f, TimeSpan.FromMilliseconds(80), 48_000);

            rig.Router.Play(new Clip(1, cableSamples, 48_000, 1), monitorId: 2);
            Array.Clear(cableSamples);
            rig.Edge.Advance(TimeSpan.FromMilliseconds(200));

            Assert.Equal(48_000 * 80 / 1000, rig.Cable!.Handed.Count(s => Math.Abs(s - 0.4f) < 0.001f));
            Assert.Equal(48_000 * 80 / 1000, headphones.Handed.Count(s => Math.Abs(s - 0.2f) < 0.001f));

            var start = headphones.FramesHanded;
            rig.Router.PlayOnHeadphones(new Clip(3, headphoneSamples, 48_000, 1));
            Array.Clear(headphoneSamples);
            rig.Edge.Advance(TimeSpan.FromMilliseconds(200));

            Assert.Equal(48_000 * 80 / 1000, headphones.Handed[start..].Count(s => Math.Abs(s - 0.6f) < 0.001f));
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Theory]
    [InlineData(96_000)]
    [InlineData(192_000)]
    public void Resampled_output_at_high_rates_matches_Resampler_ConvertWhole_on_both_endpoints_and_monitor(int endpointRate)
    {
        var rig = new AudioRig(new AudioFormat(endpointRate, 1));
        try
        {
            var headphones = rig.ChooseHeadphones(format: new AudioFormat(endpointRate, 1));
            var samples = Signals.Tone(750, 0.6, TimeSpan.FromMilliseconds(120), SourceRate);
            var expectedCable = Resampler.ConvertWhole(samples, SourceRate, endpointRate).Select(s => s * 0.5f).ToArray();
            var expectedHeadphones = Resampler.ConvertWhole(samples, SourceRate, endpointRate).Select(s => s * 0.75f).ToArray();
            var expectedMonitor = Resampler.ConvertWhole(samples, SourceRate, endpointRate).Select(s => s * 0.4f).ToArray();

            rig.Router.SetMonitorVolume(0.4);
            rig.Router.Play(new Clip(1, samples, SourceRate, 0.5), monitorId: 2);
            rig.Edge.Advance(TimeSpan.FromMilliseconds(350));

            var cableFirst = Signals.FirstAbove(rig.Cable!.Handed, 0.0001f);
            Assert.True(cableFirst >= 0);
            Assert.Equal(expectedCable, rig.Cable.Handed[cableFirst..(cableFirst + expectedCable.Length)]);

            var monitorFirst = Signals.FirstAbove(headphones.Handed, 0.0001f);
            Assert.True(monitorFirst >= 0);
            Assert.Equal(expectedMonitor, headphones.Handed[monitorFirst..(monitorFirst + expectedMonitor.Length)]);

            var headphoneStart = headphones.FramesHanded;
            rig.Router.PlayOnHeadphones(new Clip(3, samples, SourceRate, 0.75));
            rig.Edge.Advance(TimeSpan.FromMilliseconds(300));
            var afterHeadphone = headphones.Handed[headphoneStart..];
            var clipFirst = Signals.FirstAbove(afterHeadphone, 0.0001f);
            Assert.True(clipFirst >= 0);
            Assert.Equal(expectedHeadphones, afterHeadphone[clipFirst..(clipFirst + expectedHeadphones.Length)]);
            Assert.Equal(
                [ClipEnd.PlayedWhole, ClipEnd.PlayedWhole, ClipEnd.PlayedWhole],
                rig.ClipEvents.Where(e => e.End is not null).Select(e => e.End!.Value));
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Theory]
    [InlineData(96_000)]
    [InlineData(192_000)]
    public void High_rate_clip_invariants_hold_for_stop_expiry_endpoint_loss_and_id_reuse(int endpointRate)
    {
        var rig = new AudioRig(new AudioFormat(endpointRate, 1), cableRenderAhead: TimeSpan.FromMilliseconds(40));
        try
        {
            var headphones = rig.ChooseHeadphones(format: new AudioFormat(endpointRate, 1), renderAhead: TimeSpan.FromMilliseconds(40));
            var longClip = Signals.Constant(0.4f, LongClipLength, SourceRate);

            // Stop-after-handoff drains handed frames and hands nothing more.
            rig.Router.Play(new Clip(1, longClip, SourceRate, 1));
            rig.Edge.Advance(StandInAudioEdge.Period);
            var handedAtStop = rig.Cable!.FramesHanded;
            Assert.Contains(rig.Cable.Handed, sample => sample > 0.3f);
            rig.Router.Stop(1);
            rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
            Assert.All(rig.Cable.Handed[handedAtStop..], sample => Assert.Equal(0f, sample));
            var clip1Events = rig.ClipEvents.Where(e => e.ClipId == 1).ToList();
            Assert.Equal(2, clip1Events.Count);
            Assert.NotNull(clip1Events[0].StartedAt);
            Assert.Equal(ClipEnd.Stopped, clip1Events[1].End);

            // ID reuse succeeds once the previous clip ended.
            rig.Router.Play(new Clip(1, longClip, SourceRate, 1) { LatestStart = rig.Clock.Now + TimeSpan.FromMilliseconds(10) }, monitorId: 2);
            rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
            Assert.Equal(ClipEnd.Expired, rig.ClipEvents.Last(e => e.ClipId == 1).End);
            Assert.Equal(ClipEnd.Expired, rig.ClipEvents.Single(e => e.ClipId == 2).End);
            Assert.DoesNotContain(rig.ClipEvents, e => e.ClipId == 2 && e.StartedAt is not null);

            // Duplicate active ID and second concurrent cable clip are refused synchronously.
            rig.Router.Play(new Clip(3, longClip, SourceRate, 1));
            Assert.Throws<InvalidOperationException>(() => rig.Router.Play(new Clip(4, [0.5f], SourceRate, 1)));
            Assert.Throws<InvalidOperationException>(() => rig.Router.PlayOnHeadphones(new Clip(3, [0.5f], SourceRate, 1)));

            // Endpoint loss ends an active clip once with LostWithEndpoint, after which ID reuse works on return.
            rig.Router.PlayOnHeadphones(new Clip(5, longClip, SourceRate, 1));
            rig.Edge.Advance(TimeSpan.FromMilliseconds(30));
            headphones.Remove();
            rig.Edge.Advance(TimeSpan.FromMilliseconds(30));
            Assert.Single(rig.ClipEvents, e => e.ClipId == 5 && e.End == ClipEnd.LostWithEndpoint);

            headphones.Return();
            rig.Router.PlayOnHeadphones(new Clip(5, Signals.Constant(0.25f, TimeSpan.FromMilliseconds(40), SourceRate), SourceRate, 1));
            rig.Edge.Advance(TimeSpan.FromMilliseconds(150));
            Assert.Equal(ClipEnd.PlayedWhole, rig.ClipEvents.Last(e => e.ClipId == 5).End);
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Theory]
    [InlineData(96_000, false)]
    [InlineData(192_000, false)]
    [InlineData(96_000, true)]
    [InlineData(192_000, true)]
    public void Eight_second_24_kHz_clips_on_high_rate_endpoints_leave_continuous_microphone_routing_unbroken_and_unlagged(
        int endpointRate, bool translatingWithOriginalVolume)
    {
        var format = new AudioFormat(endpointRate, 2);
        using var app = new AppRig(withCable: false) { AcknowledgeEachEntry = true };
        var cable = app.Edge.AddVirtualCable(format);
        var microphone = app.MakeEverythingPresent(format);
        var headphones = app.Edge.AddHeadphones("hp-high", "High-Rate DAC", format);
        var discord = app.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.", format: AudioFormat.Mono16k);
        Assert.True(app.Settings.ChooseHeadphones(new DeviceChoice("hp-high", "High-Rate DAC")).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(new CallAppChoice(discord.Info.ExecutablePath!, "Discord", "Discord Inc.")).IsSaved);
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        Assert.True(app.Settings.SetOutgoingOriginalVolume(translatingWithOriginalVolume ? 0.5 : 0.0).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.5).IsSaved);
        app.PageLoaded();
        app.Settle();

        // Measure clip-free baseline microphone lag before any clip starts, then compare post-start step lag against it.
        var baselineMarkerAt = app.Clock.Now + TimeSpan.FromMilliseconds(120);
        var stepMarkerAt = app.Clock.Now + TimeSpan.FromMilliseconds(2_050);
        microphone.Sound = at => at < baselineMarkerAt ? 0.16f : at < stepMarkerAt ? 0.24f : 0.6f;

        Assert.True((bool)app.PageAsks(translatingWithOriginalVolume ? "translating" : "pass-through", 900)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 901)["accepted"]!);
        app.Advance(TimeSpan.FromMilliseconds(220));

        var steadyStart = cable.FramesHanded;
        var baselineSlice = Signals.Channel(cable.Handed, 2, 0);
        var baselineThreshold = translatingWithOriginalVolume ? 0.11f : 0.22f;
        var baselineFrame = Array.FindIndex(baselineSlice, sample => sample >= baselineThreshold);
        Assert.True(baselineFrame > 0, "The clip-free baseline microphone step never reached VB-CABLE.");
        var baselineLag = cable.InstantOfFrame(baselineFrame) - baselineMarkerAt;
        Assert.True(baselineLag >= TimeSpan.Zero);

        var eightSecondIncomingClip = new SynthesizedClip(Signals.Constant(0.125f, LongClipLength, SourceRate), SourceRate);
        var eightSecondSampleClip = new SynthesizedClip(Signals.Constant(0.5f, LongClipLength, SourceRate), SourceRate);
        var eightSecondOutgoingClip = new SynthesizedClip(Signals.Constant(-0.05f, LongClipLength, SourceRate), SourceRate);

        // 1. Incoming 8 s clip on high-rate headphones.
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[16_000]]);
        app.Advance(TimeSpan.FromMilliseconds(1_200));
        app.Steps.EndRecognize("Hello from the call");
        app.Steps.EndTranslate("こんにちは");
        app.Steps.EndSynthesize(eightSecondIncomingClip);
        app.Advance(TimeSpan.FromMilliseconds(150));
        Assert.Contains(Signals.Channel(headphones.Handed, 2, 0), s => Math.Abs(s) > 0.05f);

        // 2. Voice sample 8 s clip on high-rate headphones (distinct higher level proves it mixed onto headphones).
        var beforeSample = headphones.FramesHanded;
        Assert.True((bool)app.PageAsks(902, "sample-voice", new JsonObject
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-1",
        })["accepted"]!);
        app.Steps.EndSynthesize(eightSecondSampleClip);
        app.Advance(TimeSpan.FromMilliseconds(150));
        Assert.Contains(Signals.Channel(headphones.Handed, 2, 0)[beforeSample..], s => s > 0.3f);

        // 3. Outgoing + monitor 8 s clip on high-rate VB-CABLE and headphones.
        if (translatingWithOriginalVolume)
        {
            Assert.True((bool)app.PageAsks(903, "say-text", new JsonObject { ["text"] = "Testing outgoing" })["accepted"]!);
            app.Steps.EndTranslate("Outgoing line");
            app.Steps.EndSynthesize(eightSecondOutgoingClip);
            app.Advance(TimeSpan.FromMilliseconds(150));
        }

        // Advance well past stepMarkerAt so we inspect the continuous microphone signal before and after clip starts.
        app.Advance(TimeSpan.FromMilliseconds(500));

        var left = Signals.Channel(cable.Handed, 2, 0);
        var observed = left[steadyStart..];
        var minExpected = translatingWithOriginalVolume ? 0.08f : 0.22f;
        var highThreshold = translatingWithOriginalVolume ? 0.24f : 0.55f;

        // Zero silent dropout frames in VB-CABLE microphone output across all clip starts.
        Assert.DoesNotContain(observed, sample => sample < minExpected);

        // Step transition from low to high matches the clip-free baseline lag with zero added post-start lag.
        var firstHigh = Array.FindIndex(observed, sample => sample >= highThreshold);
        Assert.True(firstHigh > 0, "The microphone step marker never reached VB-CABLE.");
        var actualLag = cable.InstantOfFrame(steadyStart + firstHigh) - stepMarkerAt;
        Assert.True(actualLag >= TimeSpan.Zero, "The step arrived before it was captured.");
        Assert.True(actualLag <= baselineLag + TimeSpan.FromMilliseconds(1),
            $"Post-start microphone lag {actualLag.TotalMilliseconds:F2} ms exceeded clip-free baseline {baselineLag.TotalMilliseconds:F2} ms.");

        // In Pass-through, no headphone clip leaked to VB-CABLE (only exact 0.24f and 0.6f microphone levels appear).
        if (!translatingWithOriginalVolume)
        {
            Assert.All(observed, sample => Assert.True(Math.Abs(sample - 0.24f) < 0.01f || Math.Abs(sample - 0.6f) < 0.01f,
                $"Unexpected sample {sample} on VB-CABLE during Pass-through."));
        }

        // 4. Replay of an 8 s 24 kHz voiced clip on high-rate headphones leaves microphone routing unbroken and unlagged.
        Assert.True((bool)app.PageAsksIncoming("off", 904)["accepted"]!);
        if (translatingWithOriginalVolume)
        {
            Assert.True((bool)app.PageAsks(905, "cancel")["accepted"]!);
            app.Advance(TimeSpan.FromMilliseconds(100));
        }
        else
        {
            Assert.True((bool)app.PageAsks("translating", 905)["accepted"]!);
        }

        Assert.True((bool)app.PageAsks(906, "say-text", new JsonObject { ["text"] = "Eight second replay" })["accepted"]!);
        app.Steps.EndTranslate("Replay target");
        app.Steps.EndSynthesize(eightSecondIncomingClip);
        app.Advance(TimeSpan.FromMilliseconds(8_200));
        if (!translatingWithOriginalVolume)
        {
            Assert.True((bool)app.PageAsks("pass-through", 907)["accepted"]!);
            app.Advance(TimeSpan.FromMilliseconds(60));
        }

        var replayNumber = (int)app.EntriesSent.Last(e => (string?)e["outcome"] == "voiced")["number"]!;
        var beforeReplay = cable.FramesHanded;
        var replayHeadphoneStart = headphones.FramesHanded;
        Assert.True((bool)app.PageAsks(908, "replay-entry", new JsonObject { ["number"] = replayNumber.ToString() })["accepted"]!);
        app.Advance(TimeSpan.FromMilliseconds(150));

        var duringReplay = Signals.Channel(cable.Handed, 2, 0)[beforeReplay..];
        var replayMinExpected = translatingWithOriginalVolume ? 0.28f : 0.58f;
        Assert.DoesNotContain(duringReplay, sample => sample < replayMinExpected);
        Assert.Contains(Signals.Channel(headphones.Handed, 2, 0)[replayHeadphoneStart..], s => Math.Abs(s) > 0.02f);
    }
}

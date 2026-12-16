using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Growing-interval clock retries for active headphones (named and Windows default) and VB-CABLE playback endpoints
/// whose render stream fails to open, start, or keep running, plus immediate retry on explicit headphone re-selection
/// while unrelated settings saves leave backoff undisturbed (G6, G13, G21, G33, R7, S7).
/// </summary>
public sealed class AudioDeviceRetryTests
{
    private static readonly DeviceChoice NamedHeadphones = new("headphones-1", "Headphones (USB Audio)");

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Active_headphones_that_refuse_open_or_start_recover_on_growing_clock_intervals_without_endpoint_notices(
        bool refuseOpen, bool windowsDefault)
    {
        var rig = new AudioRig();
        try
        {
            var headphones = rig.Edge.AddHeadphones(NamedHeadphones.Id, NamedHeadphones.Name);
            if (windowsDefault)
            {
                rig.Edge.SetDefault(EndpointFlow.Render, headphones, notify: false);
            }

            SetRefusal(headphones, refuseOpen, true);
            var choice = windowsDefault ? DeviceChoice.WindowsDefault : NamedHeadphones;
            rig.Router.ChooseHeadphones(choice);
            Assert.False(rig.Presence.Last().IsPresent);
            var cableStream = rig.Cable!.Stream;

            // First retry at +2 s fails, scheduling the next retry at +4 s (total +6 s).
            rig.Clock.Advance(TimeSpan.FromSeconds(2));
            Assert.False(rig.Presence.Last().IsPresent);

            // Clearing the refusal before +6 s does not recover early; advancing to +6 s recovers with no EndpointsChanged.
            SetRefusal(headphones, refuseOpen, false);
            rig.Clock.Advance(TimeSpan.FromMilliseconds(3_900));
            Assert.False(rig.Presence.Last().IsPresent);

            rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
            Assert.True(headphones.Stream!.IsRunning);
            Assert.Equal(new PresenceReport(AudioDevice.Headphones, choice, true, headphones.Endpoint.Id), rig.Presence.Last());
            Assert.Same(cableStream, rig.Cable.Stream);
            Assert.True(cableStream!.IsRunning);

            // Once running, future clock advances open no further streams and leave the stream undisturbed.
            var openedAfterRecovery = rig.Edge.Opened.Count;
            var recoveredStream = headphones.Stream;
            rig.Clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(openedAfterRecovery, rig.Edge.Opened.Count);
            Assert.Same(recoveredStream, headphones.Stream);
            Assert.True(recoveredStream.IsRunning);
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Active_virtual_cable_that_refuses_open_or_start_recovers_on_growing_clock_intervals_without_endpoint_notices(bool refuseOpen)
    {
        var clock = new StandInClock();
        var edge = new StandInAudioEdge(clock);
        var cable = edge.AddVirtualCable();
        SetRefusal(cable, refuseOpen, true);
        var listener = new RecordingListener();
        var router = AudioRouter.Start(edge, listener);
        try
        {
            Assert.Equal([new PresenceReport(AudioDevice.VirtualMicrophone, null, false)], listener.Presence);

            // Step 0 (+2 s) fails -> step 1 (+4 s) fails -> step 2 (+8 s) succeeds once refusal clears.
            clock.Advance(TimeSpan.FromSeconds(2));
            clock.Advance(TimeSpan.FromSeconds(4));
            Assert.False(listener.Presence.Last().IsPresent);

            SetRefusal(cable, refuseOpen, false);
            clock.Advance(TimeSpan.FromMilliseconds(7_900));
            Assert.False(listener.Presence.Last().IsPresent);

            clock.Advance(TimeSpan.FromMilliseconds(100));
            Assert.True(cable.Stream!.IsRunning);
            Assert.Equal(new PresenceReport(AudioDevice.VirtualMicrophone, null, true), listener.Presence.Last());

            var opened = edge.Opened.Count;
            var running = cable.Stream;
            clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(opened, edge.Opened.Count);
            Assert.Same(running, cable.Stream);
            Assert.True(running.IsRunning);
        }
        finally
        {
            router.Shutdown();
        }
    }

    [Fact]
    public void Retry_intervals_grow_strictly_across_consecutive_start_failures_and_stay_bounded()
    {
        var rig = new AudioRig();
        try
        {
            var headphones = rig.Edge.AddHeadphones(NamedHeadphones.Id, NamedHeadphones.Name);
            headphones.RefusesToStart = true;

            rig.Router.ChooseHeadphones(NamedHeadphones);
            var expectedIntervals = new[] { 2, 4, 8, 16, 30, 30 };
            foreach (var seconds in expectedIntervals)
            {
                var before = rig.Edge.Opened.Count(id => id == NamedHeadphones.Id);
                rig.Clock.Advance(TimeSpan.FromSeconds(seconds) - TimeSpan.FromMilliseconds(10));
                Assert.Equal(before, rig.Edge.Opened.Count(id => id == NamedHeadphones.Id));

                rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
                Assert.Equal(before + 1, rig.Edge.Opened.Count(id => id == NamedHeadphones.Id));
            }
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_asynchronous_render_stream_failure_while_active_recovers_after_the_first_retry_interval(bool testCable)
    {
        var rig = new AudioRig();
        try
        {
            var headphones = rig.ChooseHeadphones();
            var target = testCable ? rig.Cable! : headphones;
            var device = testCable ? AudioDevice.VirtualMicrophone : AudioDevice.Headphones;

            target.FailStream();
            Assert.False(rig.Presence.Last(report => report.Device == device).IsPresent);

            // Still missing at +1 s (matching the virtual-microphone session poll window).
            rig.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.False(rig.Presence.Last(report => report.Device == device).IsPresent);

            // Recovers at +2 s without EndpointsChanged.
            rig.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True(target.Stream!.IsRunning);
            Assert.True(rig.Presence.Last(report => report.Device == device).IsPresent);
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    [Fact]
    public void Removing_the_endpoint_changing_choice_or_shutting_down_cancels_scheduled_retries()
    {
        // Removal cancels retry.
        var removedRig = new AudioRig();
        try
        {
            var removed = removedRig.Edge.AddHeadphones("hp-remove", "Removable Headphones");
            removed.RefusesToStart = true;
            removedRig.Router.ChooseHeadphones(new DeviceChoice("hp-remove", "Removable Headphones"));
            var openedAfterChoose = removedRig.Edge.Opened.Count;
            removed.Remove();
            removedRig.Clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(openedAfterChoose, removedRig.Edge.Opened.Count);
        }
        finally
        {
            removedRig.Router.Shutdown();
        }

        // Choice change cancels retry for the replaced endpoint.
        var replacedRig = new AudioRig();
        try
        {
            var first = replacedRig.Edge.AddHeadphones("hp-first", "First Headphones");
            var second = replacedRig.Edge.AddHeadphones("hp-second", "Second Headphones");
            first.RefusesToStart = true;
            replacedRig.Router.ChooseHeadphones(new DeviceChoice("hp-first", "First Headphones"));
            var firstOpens = replacedRig.Edge.Opened.Count(id => id == "hp-first");
            first.RefusesToStart = false;
            replacedRig.Router.ChooseHeadphones(new DeviceChoice("hp-second", "Second Headphones"));
            replacedRig.Clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(firstOpens, replacedRig.Edge.Opened.Count(id => id == "hp-first"));
            Assert.True(second.Stream!.IsRunning);
        }
        finally
        {
            replacedRig.Router.Shutdown();
        }

        // Shutdown cancels retries for both headphones and VB-CABLE.
        var clock = new StandInClock();
        var edge = new StandInAudioEdge(clock);
        var cable = edge.AddVirtualCable();
        var hp = edge.AddHeadphones("hp-shut", "Shutdown Headphones");
        cable.RefusesToStart = true;
        hp.RefusesToStart = true;
        var router = AudioRouter.Start(edge, new RecordingListener());
        try
        {
            router.ChooseHeadphones(new DeviceChoice("hp-shut", "Shutdown Headphones"));
            var opensBeforeShutdown = edge.Opened.Count;
            cable.RefusesToStart = false;
            hp.RefusesToStart = false;

            router.Shutdown();
            clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(opensBeforeShutdown, edge.Opened.Count);
        }
        finally
        {
            router.Shutdown();
        }
    }

    [Fact]
    public void Automatic_recovery_keeps_outgoing_and_incoming_modes_off_until_the_user_switches()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
        Assert.True(app.Settings.ChooseCallApp(new CallAppChoice(discord.Info.ExecutablePath!, "Discord", "Discord Inc.")).IsSaved);
        app.PageLoaded();
        app.Settle();

        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 901)["accepted"]!);
        Assert.Equal("translating", app.Mode);
        Assert.True((bool)app.View["incoming"]!["on"]!);

        // Both streams fail while active; both directions turn Off (G6, G13, G21).
        app.Cable!.FailStream();
        headphones.FailStream();
        app.Settle();
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.False((bool)app.View["virtualMicrophone"]!["present"]!);
        Assert.False((bool)app.View["headphones"]!["present"]!);

        // Advancing clock recovers both endpoints automatically without re-enabling either direction.
        app.Clock.Advance(TimeSpan.FromSeconds(2));
        app.Settle();
        Assert.True((bool)app.View["virtualMicrophone"]!["present"]!);
        Assert.True((bool)app.View["headphones"]!["present"]!);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);

        // Explicit user switches succeed once recovered.
        Assert.True((bool)app.PageAsks("translating", 902)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 903)["accepted"]!);
        Assert.Equal("translating", app.Mode);
        Assert.True((bool)app.View["incoming"]!["on"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unrelated_settings_saves_leave_backoff_undisturbed_while_explicit_rechoice_retries_immediately(bool windowsDefault)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.Edge.AddHeadphones("hp-1", "USB Headphones");
        if (windowsDefault)
        {
            app.Edge.SetDefault(EndpointFlow.Render, headphones, notify: false);
        }

        headphones.RefusesToStart = true;
        var choice = windowsDefault ? DeviceChoice.WindowsDefault : new DeviceChoice("hp-1", "USB Headphones");
        Assert.True(app.Settings.ChooseHeadphones(choice).IsSaved);
        app.PageLoaded();
        app.Settle();
        Assert.False((bool)app.View["headphones"]!["present"]!);

        // First retry at +2 s fails, moving backoff to +4 s (due at +6 s).
        app.Clock.Advance(TimeSpan.FromSeconds(2));
        app.Settle();
        var opensAfterFirstRetry = app.Edge.Opened.Count(id => id == "hp-1");

        // Unrelated saves at +3 s trigger zero retries and leave the +6 s wake intact.
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.75).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.25).IsSaved);
        Assert.True(app.Settings.SetCueVolume(0.6).IsSaved);
        app.Settle();
        Assert.Equal(opensAfterFirstRetry, app.Edge.Opened.Count(id => id == "hp-1"));

        app.Clock.Advance(TimeSpan.FromMilliseconds(2_900));
        app.Settle();
        Assert.Equal(opensAfterFirstRetry, app.Edge.Opened.Count(id => id == "hp-1"));

        app.Clock.Advance(TimeSpan.FromMilliseconds(100));
        app.Settle();
        Assert.Equal(opensAfterFirstRetry + 1, app.Edge.Opened.Count(id => id == "hp-1"));

        // Backoff is now +8 s; clearing refusal and explicitly re-choosing headphones retries immediately.
        headphones.RefusesToStart = false;
        Assert.True(app.Settings.ChooseHeadphones(choice).IsSaved);
        app.Settle();
        Assert.True((bool)app.View["headphones"]!["present"]!);
        Assert.True(headphones.Stream!.IsRunning);

        // Re-choosing already healthy headphones does not reopen or disturb the running stream.
        var healthyStream = headphones.Stream;
        var opensWhenHealthy = app.Edge.Opened.Count(id => id == "hp-1");
        Assert.True(app.Settings.ChooseHeadphones(choice).IsSaved);
        app.Settle();
        Assert.Equal(opensWhenHealthy, app.Edge.Opened.Count(id => id == "hp-1"));
        Assert.Same(healthyStream, headphones.Stream);
    }

    [Fact]
    public void Importing_an_equal_missing_headphones_choice_retries_immediately_like_choosing_by_hand()
    {
        using var exportFolder = new ScratchFolder();
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.Edge.AddHeadphones("hp-1", "USB Headphones");
        var choice = new DeviceChoice("hp-1", "USB Headphones");
        headphones.RefusesToStart = true;
        Assert.True(app.Settings.ChooseHeadphones(choice).IsSaved);
        app.PageLoaded();
        app.Settle();
        Assert.False((bool)app.View["headphones"]!["present"]!);

        var exportPath = exportFolder.File("same-headphones.tpsettings");
        Assert.True(app.Settings.Export(exportPath).IsSaved);

        // Advance past the first retry so backoff grows to +4 s, then clear refusal and import the exported file.
        app.Clock.Advance(TimeSpan.FromSeconds(2));
        app.Settle();
        headphones.RefusesToStart = false;
        var reading = app.Settings.ReadImport(exportPath);
        Assert.NotNull(reading.Import);
        Assert.True(app.Settings.Import(reading.Import!).IsSaved);
        app.Settle();

        Assert.True((bool)app.View["headphones"]!["present"]!);
        Assert.True(headphones.Stream!.IsRunning);
    }

    private static void SetRefusal(StandInEndpoint endpoint, bool refuseOpen, bool refuse)
    {
        if (refuseOpen)
        {
            endpoint.RefusesToOpen = refuse;
        }
        else
        {
            endpoint.RefusesToStart = refuse;
        }
    }

    private sealed class RecordingListener : IAudioListener
    {
        public List<PresenceReport> Presence { get; } = [];

        public void PresenceChanged(PresenceReport report, long? microphoneStream) => Presence.Add(report);

        public void MicrophoneCaptured(CapturedBlock block) { }

        public void MicrophoneLevelMeasured(MicrophoneReading reading) { }

        public void DeviceOptionsChanged(AudioDeviceOptions options) { }

        public void VirtualCableListed(VirtualCableListing listing) { }

        public void ClipStarted(long clipId, Instant at) { }

        public void ClipEnded(long clipId, ClipEnd end) { }
    }
}

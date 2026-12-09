using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>The app's composition: a key at the keyboard reaches Directions and the page (G11, G6), every part on one clock (R7), and its shutdown and failed start ending every part.</summary>
public sealed class RunningPartsTests
{
    [Fact]
    public void The_pass_through_key_at_the_keyboard_switches_the_mode_and_the_page_is_sent_it()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.Equal("off", rig.Mode);

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
    }

    [Fact]
    public void A_key_switch_that_lacks_something_is_refused_and_the_page_is_sent_the_setback_with_the_mode_still_off()
    {
        using var rig = new AppRig(withCable: false);

        rig.Tap(KeyboardKey.F9);

        Assert.Equal("off", rig.Mode);
        var setback = rig.View["outgoing"]!["setback"]!;
        Assert.True((bool)setback["refused"]!);
        Assert.Equal("translating", (string)setback["mode"]!);
        Assert.Contains("virtual-microphone", setback["lacked"]!.AsArray().Select(lack => (string)lack!));
    }

    [Fact]
    public void Shutdown_closes_every_stream_releases_the_keyboard_and_ends_directions()
    {
        var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Tap(KeyboardKey.F9);
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
        Assert.True(microphone.Stream!.IsRunning);
        Assert.True(rig.Cable!.Stream!.IsRunning);
        var sentBefore = rig.Sent.Count;

        rig.Parts.Shutdown();
        rig.Keyboard.Down(KeyboardKey.F9);
        rig.WindowThread.Drain();

        Assert.True(microphone.Stream!.IsDisposed);
        Assert.True(rig.Cable.Stream!.IsDisposed);
        Assert.True(rig.Keyboard.Disposed);
        Assert.Equal(sentBefore, rig.Sent.Count);
        Assert.Throws<ObjectDisposedException>(() => rig.Directions.Drained().GetAwaiter().GetResult());
        rig.Dispose();
    }

    [Fact]
    public async Task Shutdown_stops_the_cable_while_a_committed_engine_save_finishes()
    {
        var limit = EventWait.Limit;
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        microphone.Sound = _ => 0.25f;
        // Only a ready engine can be chosen from the page.
        rig.Gemini.SetReady(true);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("pass-through", 71)["accepted"]!);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        var output = rig.Cable!.Stream!;
        Assert.True(output.IsRunning);
        Assert.NotEmpty(rig.ClipFrames());

        using var committed = new ManualResetEventSlim();
        using var finishSave = new ManualResetEventSlim();
        using var subscription = rig.Settings.Subscribe(document =>
        {
            if (document.Engine == EngineName.Gemini)
            {
                committed.Set();
                finishSave.Wait();
            }
        });

        Task? shutdown = null;
        try
        {
            rig.WindowThread.Run(() => rig.Host.Receive("""
                {"type":"intent","id":72,"name":"choose-engine","arguments":{"engine":"gemini"}}
                """));
            Assert.True(committed.Wait(limit));
            rig.WindowThread.Run(rig.Host.DisconnectPage);
            shutdown = Task.Run(rig.Parts.Shutdown);
            Assert.True(SpinWait.SpinUntil(() => !output.IsRunning, limit), "Pass-through still ran while the app waited for the engine save.");
            Assert.Equal(EngineName.Gemini, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
        }
        finally
        {
            finishSave.Set();
            if (shutdown is not null)
            {
                await shutdown.WaitAsync(limit);
            }
        }
    }

    [Fact]
    public void A_headphones_choice_saved_through_settings_opens_that_endpoint_and_one_not_listed_opens_nothing_until_it_is()
    {
        using var rig = new AppRig();
        var headphones = rig.Edge.AddHeadphones("headphones-1", "Headphones (USB Audio)");
        rig.Settle();
        Assert.Null(headphones.Stream);

        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice("headphones-1", "Headphones (USB Audio)")).IsSaved);
        rig.Settle();
        Assert.True(headphones.Stream!.IsRunning);

        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice("headphones-2", "Speakers (Bluetooth)")).IsSaved);
        rig.Settle();
        Assert.True(headphones.Stream.IsDisposed);
        Assert.DoesNotContain("headphones-2", rig.Edge.Opened);

        var later = rig.Edge.AddHeadphones("headphones-2", "Speakers (Bluetooth)");
        rig.Settle();
        Assert.True(later.Stream!.IsRunning);
    }

    [Fact]
    public void Shutdown_closes_the_headphones_stream_with_the_others()
    {
        var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones("headphones-1", "Headphones (USB Audio)");
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice("headphones-1", "Headphones (USB Audio)")).IsSaved);
        rig.Settle();
        Assert.True(headphones.Stream!.IsRunning);

        rig.Parts.Shutdown();

        Assert.True(headphones.Stream.IsDisposed);
        Assert.True(rig.Cable!.Stream!.IsDisposed);
        rig.Dispose();
    }

    [Fact]
    public void A_part_failing_to_start_ends_every_part_already_started()
    {
        StandInEndpoint? microphone = null;
        StandInEndpoint? cable = null;
        var failure = Assert.Throws<InvalidOperationException>(() => new AppRig(
            beforeStart: rig =>
            {
                microphone = rig.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName);
                Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
                cable = rig.Cable;
            },
            startHotkeys: (_, _, _) => throw new InvalidOperationException("The keyboard registration was refused.")));

        Assert.Equal("The keyboard registration was refused.", failure.Message);
        // A run resting in off opens no microphone stream at all.
        Assert.Empty(microphone!.Streams);
        Assert.True(cable!.Stream!.IsDisposed, "The virtual microphone's stream was left open.");
    }

    [Fact]
    public void Only_the_start_makes_the_clock_every_part_reads()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var makers = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains("new SystemClock(", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(product, path))
            .ToList();

        Assert.Equal([Path.Combine("Start", "Program.cs")], makers);
    }
}

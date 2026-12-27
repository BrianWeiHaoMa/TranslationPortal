using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Call-app listing, presence, ancestor exclusion, relocation candidates, and live root-tree process-loopback capture
/// (Composition Audio, G13, G14, G21, G25, P2, S1, S14, R2, R7).
/// </summary>
public sealed class CallAppTests
{
    private const int Rate = 48_000;
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\app-1.0\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice Zoom = new(@"C:\Apps\Zoom\Zoom.exe", "Zoom Workplace", "Zoom Communications");

    [Fact]
    public void Display_name_uses_trimmed_product_name_or_falls_back_to_file_name()
    {
        Assert.Equal("Discord", new CallAppChoice(@"C:\Apps\Discord.exe", "  Discord  ", "Discord Inc.").DisplayName);
        Assert.Equal("Discord.exe", new CallAppChoice(@"C:\Apps\Discord.exe", "   ", "Discord Inc.").DisplayName);
        Assert.Equal("Discord.exe", new CallAppChoice(@"C:\Apps\Discord.exe", string.Empty, string.Empty).DisplayName);
    }

    [Fact]
    public void Running_program_list_excludes_TranslationPortal_and_its_children_deduplicates_and_publishes_refreshes()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(10, 1, 200, @"C:\TranslationPortal\TranslationPortal.EngineHost.exe", "TranslationPortal", "TranslationPortal");
        rig.Edge.AddProcess(11, 0, 201, @"C:\TranslationPortal\TranslationPortal.exe", "TranslationPortal", "TranslationPortal");
        var d1 = rig.Edge.AddProcess(20, 0, 210, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Edge.AddProcess(21, 20, 211, Discord.Path, Discord.ProductName, Discord.CompanyName);

        Assert.Equal<CallAppChoice>([Discord], rig.CallAppOptions.Last());

        // Choosing Discord and starting/stopping another app refreshes options even though Discord's presence is unchanged.
        rig.Router.ChooseCallApp(Discord);
        var presenceCount = rig.CallAppPresence.Count;
        var optionsCount = rig.CallAppOptions.Count;

        var zoom = rig.Edge.AddProcess(30, 0, 220, Zoom.Path, Zoom.ProductName, Zoom.CompanyName);
        Assert.Equal(optionsCount + 1, rig.CallAppOptions.Count);
        Assert.Equal<CallAppChoice>([Discord, Zoom], rig.CallAppOptions.Last());
        Assert.Equal(presenceCount, rig.CallAppPresence.Count);

        rig.Edge.RemoveProcess(zoom);
        Assert.Equal<CallAppChoice>([Discord], rig.CallAppOptions.Last());
        Assert.Equal(presenceCount, rig.CallAppPresence.Count);

        // Removing the second Discord process still leaves Discord listed once; removing the last clears it.
        rig.Edge.RemoveProcess(d1);
        Assert.Equal<CallAppChoice>([Discord], rig.CallAppOptions.Last());
    }

    [Fact]
    public void Choosing_a_running_call_app_tracks_presence_across_starts_and_exits_without_opening_loopback()
    {
        var rig = new AudioRig();
        var proc = rig.Edge.AddProcess(20, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);

        rig.Router.ChooseCallApp(Discord);

        Assert.Equal((new CallAppPresenceReport(Discord, CallAppState.Present), (long?)null), rig.CallAppPresence.Last());
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);

        // Exit detected via clock polling even without an explicit ProcessesChanged push.
        rig.Edge.RemoveProcess(proc, notify: false);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(600));
        Assert.Equal((new CallAppPresenceReport(Discord, CallAppState.NotRunning), (long?)null), rig.CallAppPresence.Last());
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);

        // Restart detected and reported present, still with zero loopback streams opened.
        rig.Edge.AddProcess(25, 0, 300, Discord.Path, Discord.ProductName, Discord.CompanyName, notify: false);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(600));
        Assert.Equal((new CallAppPresenceReport(Discord, CallAppState.Present), (long?)null), rig.CallAppPresence.Last());
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
    }

    [Fact]
    public void A_call_app_that_started_TranslationPortal_directly_or_indirectly_is_reported_missing_with_that_reason_and_refuses_capture()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(50, 0, 50, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Edge.AddProcess(51, 50, 60, @"C:\Windows\System32\cmd.exe", "Windows", "Microsoft");
        rig.Edge.SetSelfProcess(pid: 1, parentPid: 51, createdAtTicks: 100);

        rig.Router.ChooseCallApp(Discord);
        var capture = rig.Router.OpenCallAppCapture();

        Assert.Null(capture);
        Assert.Equal((new CallAppPresenceReport(Discord, CallAppState.StartedTranslationPortal), (long?)null), rig.CallAppPresence.Last());
        Assert.DoesNotContain(Discord, rig.CallAppOptions.Last());
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
    }

    [Fact]
    public void A_younger_process_reusing_TranslationPortals_parent_pid_is_not_treated_as_an_ancestor()
    {
        var rig = new AudioRig();
        rig.Edge.SetSelfProcess(pid: 1, parentPid: 50, createdAtTicks: 100);
        rig.Edge.AddProcess(50, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);

        rig.Router.ChooseCallApp(Discord);

        Assert.Equal((new CallAppPresenceReport(Discord, CallAppState.Present), (long?)null), rig.CallAppPresence.Last());
    }

    [Fact]
    public void A_single_new_path_is_not_a_move_until_all_matching_trees_can_be_verified()
    {
        var rig = new AudioRig();
        const string moved = @"C:\Apps\Discord\app-1.1\Discord.exe";
        rig.Edge.AddProcess(20, 0, 200, moved, Discord.ProductName, Discord.CompanyName);
        var parent = rig.Edge.AddProcess(21, 0, null, null, ancestryKnown: false);
        rig.Edge.AddProcess(22, 21, 220, moved, Discord.ProductName, Discord.CompanyName);
        rig.Router.ChooseCallApp(Discord);

        Assert.Empty(rig.CallAppRelocations);
        Assert.Equal(CallAppState.Unverified, rig.CallAppPresence.Last().Report.State);
        Assert.DoesNotContain(Discord with { Path = moved }, rig.CallAppOptions.Last());
        rig.Edge.RemoveProcess(parent);
        Assert.Equal((Discord, moved), Assert.Single(rig.CallAppRelocations));
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
    }

    [Fact]
    public void Relocation_candidate_fires_only_when_old_path_is_vacant_names_are_non_empty_and_single_new_path_matches_without_retargeting()
    {
        var rig = new AudioRig();
        const string newPath = @"C:\Apps\Discord\app-1.1\Discord.exe";
        var oldProc = rig.Edge.AddProcess(20, 0, 200, Discord.Path, "OtherProduct", "OtherCompany");
        var newProc = rig.Edge.AddProcess(21, 0, 210, newPath, Discord.ProductName, Discord.CompanyName);

        // Any process at stored.Path suppresses relocation (G13: "While no program runs from the chosen call app's place").
        rig.Router.ChooseCallApp(Discord);
        Assert.Equal(CallAppState.NotRunning, rig.CallAppPresence.Last().Report.State);
        Assert.Empty(rig.CallAppRelocations);

        // Two distinct new paths also suppress relocation even once stored.Path is vacant.
        var multiPath = rig.Edge.AddProcess(23, 0, 230, @"C:\Apps\Discord\app-1.2\Discord.exe", Discord.ProductName, Discord.CompanyName, notify: false);
        rig.Edge.RemoveProcess(oldProc);
        Assert.Empty(rig.CallAppRelocations);

        // Once only one new path matches and stored.Path is vacant, relocation candidate fires, while stored stays missing!
        rig.Edge.RemoveProcess(multiPath);
        Assert.Equal([(Discord, newPath)], rig.CallAppRelocations);
        Assert.Equal(new CallAppPresenceReport(Discord, CallAppState.NotRunning), rig.CallAppPresence.Last().Report);
        Assert.Null(rig.Router.OpenCallAppCapture());

        // Committed replacement through ChooseCallApp switches presence to present at the new path.
        var relocated = Discord with { Path = newPath };
        rig.Router.ChooseCallApp(relocated);
        Assert.Equal((new CallAppPresenceReport(relocated, CallAppState.Present), (long?)null), rig.CallAppPresence.Last());
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);

        // Empty product or company name never suggests relocation.
        rig.CallAppRelocations.Clear();
        var nameless = new CallAppChoice(@"C:\Old\App.exe", "", "Maker");
        rig.Edge.AddProcess(40, 0, 240, @"C:\New\App.exe", "", "Maker");
        rig.Router.ChooseCallApp(nameless);
        Assert.Empty(rig.CallAppRelocations);
        Assert.NotNull(newProc);
    }

    [Fact]
    public void Parent_and_child_sharing_the_executable_open_loopback_only_on_the_root_without_doubling_audio()
    {
        var rig = new AudioRig();
        var root = rig.Edge.AddProcess(20, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        var child = rig.Edge.AddProcess(21, 20, 210, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);

        rig.Router.ChooseCallApp(Discord);
        using var capture = rig.Router.OpenCallAppCapture();

        Assert.NotNull(capture);
        Assert.Equal([new ProcessIdentity(20, 200)], rig.Edge.OpenedProcessLoopbacks);
        Assert.Null(child.LatestStream);

        root.Feed(Signals.Constant(0.4f, TimeSpan.FromMilliseconds(100), Rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(120));

        Assert.NotEmpty(rig.CallAppBlocks);
        Assert.All(rig.CallAppBlocks, block => Assert.Equal(capture.Stream, block.CallAppStream));
        AssertContiguous(rig.CallAppBlocks);
        Assert.All(rig.CallAppBlocks.SelectMany(b => b.Samples).Skip(16).Take(1_500), sample => Assert.InRange(sample, 0.35f, 0.45f));
        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Multiple_independent_roots_mix_time_aligned_on_the_clock_and_adapt_to_mid_lease_root_starts_and_exits()
    {
        var rig = new AudioRig();
        var root1 = rig.Edge.AddProcess(20, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        var root2 = rig.Edge.AddProcess(30, 0, 205, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);

        rig.Router.ChooseCallApp(Discord);
        using var capture = rig.Router.OpenCallAppCapture();

        Assert.NotNull(capture);
        Assert.Equal([new ProcessIdentity(20, 200), new ProcessIdentity(30, 205)], rig.Edge.OpenedProcessLoopbacks);

        // Both roots play together: summed amplitude ~0.35f.
        root1.Feed(Signals.Constant(0.20f, TimeSpan.FromMilliseconds(100), Rate));
        root2.Feed(Signals.Constant(0.15f, TimeSpan.FromMilliseconds(100), Rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.NotEmpty(rig.CallAppBlocks);
        AssertContiguous(rig.CallAppBlocks);
        var mixedSamples = rig.CallAppBlocks.SelectMany(b => b.Samples).ToArray();
        Assert.Contains(mixedSamples, sample => sample > 0.30f && sample < 0.40f);

        // A third independent root starts mid-lease and attaches automatically.
        var root3 = rig.Edge.AddProcess(40, 0, 300, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        Assert.Contains(new ProcessIdentity(40, 300), rig.Edge.OpenedProcessLoopbacks);
        Assert.True(root3.LatestStream!.IsRunning);

        // Root 1 exits mid-lease: its stream is disposed while the lease stays open on root2 + root3.
        rig.Edge.RemoveProcess(root1);
        Assert.True(root1.LatestStream!.IsDisposed);
        Assert.Empty(rig.CallAppCaptureLosses);

        root3.Feed(Signals.Constant(0.5f, TimeSpan.FromMilliseconds(80), Rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        AssertContiguous(rig.CallAppBlocks);
        Assert.Contains(rig.CallAppBlocks.SelectMany(b => b.Samples), sample => sample > 0.45f);
    }

    [Fact]
    public void Reused_pid_and_unknown_ancestry_are_rejected_and_disposing_capture_keeps_presence_alive()
    {
        var rig = new AudioRig();
        var unknown = rig.Edge.AddProcess(15, 0, 150, Discord.Path, Discord.ProductName, Discord.CompanyName, ancestryKnown: false);
        rig.Router.ChooseCallApp(Discord);
        Assert.Equal(CallAppState.Unverified, rig.CallAppPresence.Last().Report.State);
        Assert.Null(rig.Router.OpenCallAppCapture());
        rig.Edge.RemoveProcess(unknown);

        // A process whose living parent has unknown ancestry is also rejected.
        var opaqueParent = rig.Edge.AddProcess(16, 0, null, null, "", "", ancestryKnown: false);
        var childOfOpaque = rig.Edge.AddProcess(17, 16, 170, Discord.Path, Discord.ProductName, Discord.CompanyName, ancestryKnown: true);
        Assert.Equal(CallAppState.Unverified, rig.CallAppPresence.Last().Report.State);
        Assert.Null(rig.Router.OpenCallAppCapture());
        rig.Edge.RemoveProcess(childOfOpaque);
        rig.Edge.RemoveProcess(opaqueParent);

        // Valid root opens, then exits and its PID is reused by an unrelated process -> old stream closed, loss reported.
        var valid = rig.Edge.AddProcess(20, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        var capture = rig.Router.OpenCallAppCapture();
        Assert.NotNull(capture);
        var originalStream = valid.LatestStream!;

        rig.Edge.RemoveProcess(valid, notify: false);
        rig.Edge.AddProcess(20, 0, 999, Zoom.Path, Zoom.ProductName, Zoom.CompanyName);

        Assert.True(originalStream.IsDisposed);
        Assert.Equal([(Discord, capture.Stream)], rig.CallAppCaptureLosses);
        Assert.DoesNotContain(new ProcessIdentity(20, 999), rig.Edge.OpenedProcessLoopbacks);
        capture.Dispose();

        // Clean disposal closes loopback without reporting loss, and presence tracking stays alive.
        var fresh = rig.Edge.AddProcess(25, 0, 500, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        var second = rig.Router.OpenCallAppCapture();
        Assert.NotNull(second);
        var lossCountBeforeDispose = rig.CallAppCaptureLosses.Count;

        second.Dispose();

        Assert.True(fresh.LatestStream!.IsDisposed);
        Assert.Equal(lossCountBeforeDispose, rig.CallAppCaptureLosses.Count);
        Assert.Equal(CallAppState.Present, rig.CallAppPresence.Last().Report.State);

        rig.Edge.RemoveProcess(fresh);
        Assert.Equal(CallAppState.NotRunning, rig.CallAppPresence.Last().Report.State);
    }

    [Fact]
    public void Open_failure_cleans_up_sibling_roots_and_stream_loss_or_choice_change_or_shutdown_ends_capture_cleanly()
    {
        var rig = new AudioRig();
        var root1 = rig.Edge.AddProcess(20, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        var root2 = rig.Edge.AddProcess(21, 0, 201, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        root2.RefusesToOpen = true;

        rig.Router.ChooseCallApp(Discord);
        Assert.Null(rig.Router.OpenCallAppCapture());
        Assert.True(root1.LatestStream!.IsDisposed);

        // Once root2 opens, failing both streams reports capture loss.
        root2.RefusesToOpen = false;
        var capture = rig.Router.OpenCallAppCapture();
        Assert.NotNull(capture);
        root1.FailStream();
        root2.FailStream();
        Assert.Equal([(Discord, capture.Stream)], rig.CallAppCaptureLosses);
        capture.Dispose();

        // Changing choice while capture is open ends old capture and drops late callbacks.
        var third = rig.Router.OpenCallAppCapture();
        Assert.NotNull(third);
        var streamBeforeSwitch = root1.LatestStream!;
        rig.Router.ChooseCallApp(Zoom);
        Assert.True(streamBeforeSwitch.IsDisposed);
        Assert.Contains((Discord, third.Stream), rig.CallAppCaptureLosses);
        third.Dispose();

        // Shutdown disposes open loopback streams and emits nothing afterwards.
        rig.Edge.AddProcess(30, 0, 300, Zoom.Path, Zoom.ProductName, Zoom.CompanyName, format: StandInAudioEdge.Mono48k);
        var fourth = rig.Router.OpenCallAppCapture();
        Assert.NotNull(fourth);
        var countAtShutdown = rig.Events.Count;

        rig.Router.Shutdown();
        rig.Edge.AddProcess(31, 0, 310, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(countAtShutdown, rig.Events.Count);
        fourth.Dispose();
    }

    [Fact]
    public void Mid_lease_root_open_failure_while_still_running_reports_capture_loss_and_unverified_second_path_blocks_relocation()
    {
        var rig = new AudioRig();
        var root1 = rig.Edge.AddProcess(20, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: StandInAudioEdge.Mono48k);
        rig.Router.ChooseCallApp(Discord);
        using var capture = rig.Router.OpenCallAppCapture();
        Assert.NotNull(capture);

        // A second independent root starts mid-lease and refuses to open while still running -> lease reports loss.
        var failingRoot = rig.Edge.AddProcess(21, 0, 210, Discord.Path, Discord.ProductName, Discord.CompanyName, notify: false);
        failingRoot.RefusesToOpen = true;
        rig.Edge.RaiseProcessesChanged();

        Assert.Equal([(Discord, capture.Stream)], rig.CallAppCaptureLosses);
        Assert.True(root1.LatestStream!.IsDisposed);

        // Relocation ambiguity: a second matching path with unknown creation time still suppresses relocation.
        rig.Edge.RemoveProcess(root1, notify: false);
        rig.Edge.RemoveProcess(failingRoot, notify: false);
        rig.Edge.AddProcess(30, 0, 300, @"C:\Apps\Discord\app-1.1\Discord.exe", Discord.ProductName, Discord.CompanyName, notify: false);
        rig.Edge.AddProcess(31, 0, null, @"C:\Apps\Discord\app-1.2\Discord.exe", Discord.ProductName, Discord.CompanyName, ancestryKnown: false);
        Assert.Empty(rig.CallAppRelocations);
    }

    [Fact]
    public void Selecting_an_app_with_an_opaque_parent_reports_a_distinct_missing_reason_and_never_opens_capture()
    {
        var rig = new AudioRig(withCable: false);
        rig.Edge.AddProcess(16, 0, null, null, ancestryKnown: false);
        rig.Edge.AddProcess(17, 16, 170, Discord.Path, Discord.ProductName, Discord.CompanyName);

        rig.Router.ChooseCallApp(Discord);
        var report = rig.CallAppPresence.Last().Report;
        using var capture = rig.Router.OpenCallAppCapture();

        Assert.Null(capture);
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
        Assert.Equal(Discord, report.Choice);
        Assert.Equal(CallAppState.Unverified, report.State);
    }

    [Fact]
    public void Refresh_after_an_opaque_parent_becomes_verifiable_restores_the_chooser_and_capture_for_the_saved_choice()
    {
        var rig = new AudioRig(withCable: false);
        var parent = rig.Edge.AddProcess(16, 0, null, null, ancestryKnown: false);
        rig.Edge.AddProcess(17, 16, 170, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Edge.AddProcess(30, 0, 220, Zoom.Path, Zoom.ProductName, Zoom.CompanyName);
        rig.Router.ChooseCallApp(Discord);
        var optionsWithOpaqueParent = rig.CallAppOptions.Last();

        rig.Edge.RemoveProcess(parent, notify: false);
        rig.Edge.AddProcess(16, 0, 160, @"C:\Tools\Launcher.exe", notify: false);
        rig.Edge.RaiseProcessesChanged();

        Assert.Contains(Discord, rig.CallAppOptions.Last());
        Assert.Equal(new CallAppPresenceReport(Discord, CallAppState.Present), rig.CallAppPresence.Last().Report);
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
        using var capture = rig.Router.OpenCallAppCapture();
        Assert.NotNull(capture);
        Assert.Equal(new ProcessIdentity(17, 170), Assert.Single(rig.Edge.OpenedProcessLoopbacks));

        Assert.Contains(Zoom, optionsWithOpaqueParent);
        Assert.DoesNotContain(Discord, optionsWithOpaqueParent);
    }

    [Fact]
    public void A_parent_becoming_opaque_during_capture_closes_loopback_and_reports_the_app_as_unverifiable()
    {
        var rig = new AudioRig(withCable: false);
        var parent = rig.Edge.AddProcess(16, 0, 160, @"C:\Tools\Launcher.exe");
        var child = rig.Edge.AddProcess(17, 16, 170, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Router.ChooseCallApp(Discord);
        using var capture = rig.Router.OpenCallAppCapture();
        Assert.NotNull(capture);
        var stream = child.LatestStream;
        Assert.NotNull(stream);
        Assert.True(stream.IsRunning);

        rig.Edge.RemoveProcess(parent, notify: false);
        rig.Edge.AddProcess(16, 0, null, null, ancestryKnown: false, notify: false);
        rig.Edge.RaiseProcessesChanged();
        var report = rig.CallAppPresence.Last().Report;

        Assert.True(stream.IsDisposed);
        Assert.Equal((Discord, capture.Stream), Assert.Single(rig.CallAppCaptureLosses));
        using var retry = rig.Router.OpenCallAppCapture();
        Assert.Null(retry);
        Assert.Equal(new ProcessIdentity(17, 170), Assert.Single(rig.Edge.OpenedProcessLoopbacks));
        Assert.Equal(Discord, report.Choice);
        Assert.Equal(CallAppState.Unverified, report.State);
        Assert.DoesNotContain(Discord, rig.CallAppOptions.Last());
    }

    private static void AssertContiguous(IReadOnlyList<CapturedBlock> blocks)
    {
        for (var index = 1; index < blocks.Count; index++)
        {
            Assert.Equal(blocks[index - 1].End, blocks[index].First);
        }
    }
}

using System.Diagnostics;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio.Edge;

/// <summary>
/// The real Windows process snapshot and loopback verification on this PC (Composition Audio, G13, G14, P2).
/// </summary>
public sealed class WindowsProcessSnapshotTests
{
    [Fact]
    public void Windows_edge_snapshots_running_processes_including_itself_and_selectable_excludes_it()
    {
        using var edge = new WindowsAudioEdge(new SystemClock());

        var processes = edge.RunningProcesses();

        Assert.NotNull(processes);
        var self = Assert.Single(processes, p => p.ProcessId == edge.CurrentProcessId);
        Assert.True(self.AncestryKnown);
        Assert.NotNull(self.CreatedAtTicks);
        Assert.False(string.IsNullOrEmpty(self.ExecutablePath));

        var selectable = CallAppProcesses.Selectable(processes, edge.CurrentProcessId);
        Assert.DoesNotContain(selectable, choice => string.Equals(choice.Path, self.ExecutablePath, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Try_open_verified_accepts_a_running_process_with_matching_identity_and_detects_its_exit()
    {
        using var edge = new WindowsAudioEdge(new SystemClock());

        var self = Assert.Single(edge.RunningProcesses()!, p => p.ProcessId == edge.CurrentProcessId);
        using var selfHandle = WindowsProcessSnapshot.TryOpenVerified(new ProcessIdentity(self.ProcessId, self.CreatedAtTicks!.Value));
        Assert.NotNull(selfHandle);
        Assert.True(WindowsProcessSnapshot.IsStillActive(selfHandle));

        using var child = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "more.com"))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        try
        {
            var running = Assert.Single(edge.RunningProcesses()!, p => p.ProcessId == child.Id);
            var identity = new ProcessIdentity(running.ProcessId, running.CreatedAtTicks!.Value);

            using var handle = WindowsProcessSnapshot.TryOpenVerified(identity);
            Assert.NotNull(handle);
            Assert.True(WindowsProcessSnapshot.IsStillActive(handle));

            child.StandardInput.Close();
            Assert.True(child.WaitForExit(5_000));

            Assert.False(WindowsProcessSnapshot.IsStillActive(handle));
            Assert.Null(WindowsProcessSnapshot.TryOpenVerified(identity));
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                Assert.True(child.WaitForExit(5_000));
            }
        }
    }

    [Fact]
    public void Opening_process_loopback_with_a_mismatched_creation_time_is_refused()
    {
        using var edge = new WindowsAudioEdge(new SystemClock());

        Assert.Throws<AudioEdgeException>(() =>
            edge.OpenProcessLoopback(new ProcessIdentity(edge.CurrentProcessId, -1), new RecordingCaptureTarget()));
    }
}

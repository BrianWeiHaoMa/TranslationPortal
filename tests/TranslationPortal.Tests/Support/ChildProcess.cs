using System.ComponentModel;
using System.Diagnostics;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// A process a check starts. Its <c>TEMP</c>, <c>TMP</c> and default scratch folders lie in a folder the check owns, and
/// disposing it ends the process with the processes it started, waits for it to exit, then deletes that folder; a
/// failure on the way leaves the rest attempted.
/// </summary>
public sealed class ChildProcess : IDisposable
{
    private readonly CleanupSteps cleanup = new();

    /// <param name="start">How to start it; its environment gains the folders.</param>
    /// <param name="temporaryFolder">
    /// Where its temporary files go, made if absent and deleted by the caller once every process that could write there
    /// has gone; by default a scratch folder of its own, deleted on disposal.
    /// </param>
    public ChildProcess(ProcessStartInfo start, string? temporaryFolder = null)
    {
        try
        {
            TemporaryFolder = temporaryFolder ?? cleanup.Own(new ScratchFolder()).Path;
            Directory.CreateDirectory(TemporaryFolder);
            start.Environment["TEMP"] = TemporaryFolder;
            start.Environment["TMP"] = TemporaryFolder;
            start.Environment[ScratchFolder.RootVariable] = TemporaryFolder;
            Process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} did not start.");
            cleanup.Add(Process.Dispose);
            cleanup.Add(End);
        }
        catch (Exception e)
        {
            cleanup.RollBack(e);
        }
    }

    public Process Process { get; } = null!;

    /// <summary>The child's <c>TEMP</c> and <c>TMP</c>, where its default scratch folders go too.</summary>
    public string TemporaryFolder { get; } = null!;

    /// <summary>Waits for the process to exit; one still running after <paramref name="within"/> is ended, and has exited, before the check fails.</summary>
    public void Exits(TimeSpan within, string what)
    {
        if (!Process.WaitForExit(within))
        {
            Overran(within, what);
        }

        Process.WaitForExit();
    }

    /// <summary>As <see cref="Exits"/>, without blocking the thread.</summary>
    public async Task ExitsAsync(TimeSpan within, string what)
    {
        using var timeout = new CancellationTokenSource(within);
        try
        {
            await Process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            Overran(within, what);
        }
    }

    /// <summary>Ends the process and every process it started that still runs, and waits until it has exited.</summary>
    public void End()
    {
        if (!Process.HasExited)
        {
            try
            {
                Process.Kill(entireProcessTree: true);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
            {
                // Exited meanwhile, or a process of its tree did: the wait below tells whether it ended.
            }
        }

        if (!Process.WaitForExit(EventWait.Limit))
        {
            throw new TimeoutException($"{Process.StartInfo.FileName} ({Process.Id}) did not exit when ended.");
        }
    }

    public void Dispose() => cleanup.Run();

    // The overrun is reported first, once the process has been ended and has exited, or beside why it could not be.
    private void Overran(TimeSpan within, string what) =>
        Cleanup.After(() => Assert.Fail($"{what} did not exit within {within.TotalSeconds} seconds."), End);
}

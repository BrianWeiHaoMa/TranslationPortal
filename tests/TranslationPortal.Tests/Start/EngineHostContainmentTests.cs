using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TranslationPortal.Engines;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// Inside the real executable: before the first engine host starts, the host is excluded from Windows Error Reporting
/// (S13) and the process is in a job that kills its processes when its last handle closes, so killing the executable
/// leaves no host (S5). A web address the app opens is opened outside that job, so the browser outlives the app, and
/// still opens inside a launcher's job that refuses breakaway.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostContainmentTests
{
    private const string ExcludedList = @"Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications";
    private const uint KillOnJobClose = 0x2000;
    private const uint SilentBreakawayOk = 0x1000;

    [Fact]
    public async Task Killing_the_executable_that_started_a_host_leaves_no_host_but_leaves_what_it_opened_outside_the_job()
    {
        // Removed first so the check sees the executable add it; the product leaves it on the list.
        _ = WerRemoveExcludedApplication(EngineHostWire.HostFileName, bAllUsers: false);
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "TranslationPortal.exe"))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(EngineHostContainmentTests).Assembly.Location;
        start.Environment["TRANSLATIONPORTAL_ENGINE_HOST_CHECK"] = "1";
        using var app = Process.Start(start)!;
        _ = app.StandardError.ReadToEndAsync();
        string? scratch = null;
        int? host = null;
        int? before = null;
        int? opened = null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            scratch = Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "scratch ");
            before = Started(Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "before "));
            host = int.Parse(Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "host "));
            opened = Started(Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "opened "));
            var job = Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "job flags ").Split(" processes ");

            // The executable's own innermost job, which no process that started it is in, holds its host and ends them
            // when its handle closes. (Windows' console host for the host process is in it too.)
            // Before containment, inside the launcher's job refusing breakaway, the start still started its process.
            var members = job[1].Split(' ').Select(int.Parse).ToArray();
            var flags = uint.Parse(job[0], System.Globalization.NumberStyles.HexNumber);
            Assert.NotNull(before);
            Assert.Equal(KillOnJobClose, flags & KillOnJobClose);
            Assert.Equal(0u, flags & SilentBreakawayOk);
            Assert.Contains(app.Id, members);
            Assert.Contains(host.Value, members);
            Assert.NotNull(opened);
            Assert.DoesNotContain(opened.Value, members);
            Assert.DoesNotContain(Environment.ProcessId, members);
            using (var list = Registry.CurrentUser.OpenSubKey(ExcludedList))
            {
                Assert.Contains(EngineHostWire.HostFileName, list?.GetValueNames() ?? [], StringComparer.OrdinalIgnoreCase);
            }

            app.Kill();
            Assert.True(RealLocalEngine.Ends(host.Value, TimeSpan.FromSeconds(10)), "The host outlived the executable that started it.");
            Assert.False(RealLocalEngine.Ends(opened.Value, TimeSpan.Zero), "What the app opened ended with it.");
        }
        finally
        {
            if (!app.HasExited)
            {
                app.Kill(entireProcessTree: true);
            }

            await app.WaitForExitAsync();
            foreach (var survivor in new[] { host, before, opened })
            {
                EndIfRunning(survivor);
            }

            // As the product leaves it, whether or not the executable got as far as excluding the host.
            CrashReportExclusion.Exclude(EngineHostWire.HostFileName);
            if (scratch is not null && Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    [Fact]
    public void The_apps_registration_gives_the_local_engine_this_containment()
    {
        var parts = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Start", "RunningParts.cs"));

        Assert.Contains("new LocalEngine(localModels, hostPath, EngineHostContainment.Contain)", parts, StringComparison.Ordinal);
    }

    private static int? Started(string said) => said == "none" ? null : int.Parse(said);

    private static void EndIfRunning(int? id)
    {
        if (id is { } running && !RealLocalEngine.Ends(running, TimeSpan.Zero))
        {
            try
            {
                using var process = Process.GetProcessById(running);
                process.Kill();
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                // Ended meanwhile.
            }
        }
    }

    private static string Said(string? line, string prefix)
    {
        Assert.NotNull(line);
        Assert.StartsWith(prefix, line, StringComparison.Ordinal);
        return line[prefix.Length..];
    }

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    private static extern int WerRemoveExcludedApplication(string pwzExeName, [MarshalAs(UnmanagedType.Bool)] bool bAllUsers);
}

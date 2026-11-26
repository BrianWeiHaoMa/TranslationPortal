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
/// leaves no host (S5).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostContainmentTests
{
    private const string ExcludedList = @"Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications";
    private const uint KillOnJobClose = 0x2000;

    [Fact]
    public async Task Killing_the_executable_that_started_a_host_leaves_no_host_and_the_host_was_excluded_first()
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
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            scratch = Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "scratch ");
            host = int.Parse(Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "host "));
            var job = Said(await app.StandardOutput.ReadLineAsync(timeout.Token), "job flags ").Split(" processes ");

            // The executable's own innermost job, which no process that started it is in, holds its host and ends them
            // when its handle closes. (Windows' console host for the host process is in it too.)
            var members = job[1].Split(' ').Select(int.Parse).ToArray();
            Assert.Equal(KillOnJobClose, uint.Parse(job[0], System.Globalization.NumberStyles.HexNumber) & KillOnJobClose);
            Assert.Contains(app.Id, members);
            Assert.Contains(host.Value, members);
            Assert.DoesNotContain(Environment.ProcessId, members);
            using (var list = Registry.CurrentUser.OpenSubKey(ExcludedList))
            {
                Assert.Contains(EngineHostWire.HostFileName, list?.GetValueNames() ?? [], StringComparer.OrdinalIgnoreCase);
            }

            app.Kill();
            Assert.True(RealLocalEngine.Ends(host.Value, TimeSpan.FromSeconds(10)), "The host outlived the executable that started it.");
        }
        finally
        {
            if (!app.HasExited)
            {
                app.Kill(entireProcessTree: true);
            }

            await app.WaitForExitAsync();
            if (host is { } survivor && !RealLocalEngine.Ends(survivor, TimeSpan.Zero))
            {
                using var process = Process.GetProcessById(survivor);
                process.Kill();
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

    private static string Said(string? line, string prefix)
    {
        Assert.NotNull(line);
        Assert.StartsWith(prefix, line, StringComparison.Ordinal);
        return line[prefix.Length..];
    }

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    private static extern int WerRemoveExcludedApplication(string pwzExeName, [MarshalAs(UnmanagedType.Bool)] bool bAllUsers);
}

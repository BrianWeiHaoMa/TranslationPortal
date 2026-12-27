using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Which programs record from the virtual microphone, read from Windows' audio sessions on VB-CABLE's recording endpoint
/// on the clock: unknown until read or while Windows will not list them, only active recorders other than Windows' own
/// and TranslationPortal, named or not, following a running program as it opens and closes its microphone, and never
/// a read that began before the endpoint was replaced or Audio shut down.
/// </summary>
public sealed class VirtualMicrophoneRecordingTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);

    [Fact]
    public void Who_records_is_unknown_until_read_and_while_windows_will_not_list_the_sessions_and_never_mistaken_for_nobody()
    {
        var rig = new AudioRig();
        Assert.Null(rig.Listings[^1].RecordingPrograms);

        // Windows will not list them: still unknown, and nothing new reported.
        rig.Clock.Advance(Poll);
        Assert.Single(rig.Listings);
        Assert.Null(rig.Listings[^1].RecordingPrograms);

        rig.Edge.CableRecording!.Sessions = [];
        rig.Clock.Advance(Poll);
        Assert.Equal<string>([], rig.Listings[^1].RecordingPrograms!);

        rig.Edge.CableRecording.Sessions = null;
        rig.Clock.Advance(Poll);
        Assert.Null(rig.Listings[^1].RecordingPrograms);
        Assert.Equal(new VirtualCableListing(true, "CABLE Output (VB-Audio Virtual Cable)"), rig.Listings[^1]);
    }

    [Fact]
    public void A_running_program_opening_and_closing_its_microphone_shows_and_clears_on_the_clock_alone()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        var session = new CaptureSession(50, Active: false, SystemSounds: false, DisplayName: null);
        rig.Edge.CableRecording!.Sessions = [session];
        rig.Clock.Advance(Poll);
        Assert.Equal<string>([], rig.Listings[^1].RecordingPrograms!);

        // No endpoint or process notice: only the next read sees the session turn active.
        rig.Edge.CableRecording.Sessions = [session with { Active = true }];
        rig.Clock.Advance(Poll - TimeSpan.FromMilliseconds(1));
        Assert.Equal<string>([], rig.Listings[^1].RecordingPrograms!);
        rig.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal<string>(["Discord"], rig.Listings[^1].RecordingPrograms!);

        rig.Edge.CableRecording.Sessions = [session];
        rig.Clock.Advance(Poll);
        Assert.Equal<string>([], rig.Listings[^1].RecordingPrograms!);

        // Each change reported once, with the presence words unchanged throughout.
        Assert.Equal(4, rig.Listings.Count);
        Assert.All(rig.Listings, listing => Assert.Equal("CABLE Output (VB-Audio Virtual Cable)", listing.MicrophoneName));
    }

    [Fact]
    public void Only_active_recorders_other_than_windows_and_translationportal_count_each_program_once_in_order()
    {
        var rig = new AudioRig();
        rig.Edge.CurrentProcessId = 1;
        rig.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        rig.Edge.AddProcess(51, 50, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        rig.Edge.AddProcess(60, 10, 100, @"C:\Apps\Zoom\Zoom.exe", "Zoom Workplace");
        rig.Edge.AddProcess(70, 10, 100, @"C:\Apps\obs\obs64.exe", "OBS Studio");
        rig.Edge.AddProcess(90, 10, 100, @"C:\Windows\System32\SoundRecorder.exe", "Microsoft® Windows® Operating System");
        rig.Edge.CableRecording!.Sessions =
        [
            new(70, true, false, null),
            new(60, false, false, "Zoom"),
            new(0, true, true, "@%SystemRoot%\\System32\\AudioSrv.Dll,-202"),
            new(1, true, false, "TranslationPortal"),
            new(4, true, false, null),
            new(50, true, false, null),
            new(51, true, false, null),
            new(90, true, false, null),
        ];

        rig.Clock.Advance(Poll);

        Assert.Equal<string>(["Discord", "OBS Studio", "SoundRecorder"], rig.Listings[^1].RecordingPrograms!);
    }

    [Fact]
    public void An_active_recorder_nothing_names_still_counts_by_its_sessions_name_or_as_another_program()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(82, 10, 100, executablePath: null);
        rig.Edge.CableRecording!.Sessions =
        [
            new(80, true, false, null),
            new(81, true, false, "Voice Recorder"),
            new(82, true, false, "@%SystemRoot%\\System32\\Something.dll,-1"),
        ];

        rig.Clock.Advance(Poll);
        Assert.Equal<string>(["Voice Recorder", RecordingPrograms.Unnamed], rig.Listings[^1].RecordingPrograms!);

        // With no process list at all, an active recorder is still a recorder.
        rig.Edge.FailProcessSnapshot = true;
        rig.Edge.CableRecording.Sessions = [new(50, true, false, null)];
        rig.Clock.Advance(Poll);
        Assert.Equal<string>([RecordingPrograms.Unnamed], rig.Listings[^1].RecordingPrograms!);
    }

    [Fact]
    public void A_read_that_finishes_after_its_endpoint_went_is_discarded_and_a_replaced_endpoints_programs_clear_at_once()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        var recording = rig.Edge.CableRecording!;
        recording.Sessions = [new(50, true, false, null)];
        rig.Clock.Advance(Poll);
        Assert.Equal<string>(["Discord"], rig.Listings[^1].RecordingPrograms!);

        // Replaced: what was read from the endpoint before is forgotten at once, before any new read.
        recording.Remove();
        Assert.Null(rig.Listings[^1].RecordingPrograms);
        recording.Return();
        Assert.Null(rig.Listings[^1].RecordingPrograms);

        // A read under way when the endpoint goes reports nothing of what it read.
        rig.Edge.WhileReadingSessions = () =>
        {
            rig.Edge.WhileReadingSessions = null;
            recording.Remove();
        };
        var before = rig.Listings.Count;
        rig.Clock.Advance(Poll);
        Assert.Null(rig.Listings[^1].MicrophoneName);
        Assert.All(rig.Listings.Skip(before), listing => Assert.Null(listing.RecordingPrograms));

        // Without a recording endpoint nothing is read; once it is back, its sessions are read again.
        var reads = 0;
        rig.Edge.WhileReadingSessions = () => reads++;
        rig.Clock.Advance(Poll * 3);
        Assert.Equal(0, reads);
        recording.Return();
        rig.Clock.Advance(Poll);
        Assert.Equal(1, reads);
        Assert.Equal<string>(["Discord"], rig.Listings[^1].RecordingPrograms!);
    }

    [Fact]
    public async Task An_endpoint_going_while_another_thread_reads_its_sessions_is_reported_at_once_and_the_read_is_discarded()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        var recording = rig.Edge.CableRecording!;
        recording.Sessions = [new(50, true, false, null)];
        using var reading = new ManualResetEventSlim();
        using var gone = new ManualResetEventSlim();
        rig.Edge.WhileReadingSessions = () =>
        {
            reading.Set();
            gone.Wait(EventWait.Limit);
        };

        // The clock's thread reads; this thread disables the endpoint meanwhile, as Windows' notice thread would.
        var poll = Task.Run(() => rig.Clock.Advance(Poll));
        Assert.True(reading.Wait(EventWait.Limit));
        recording.Remove();
        gone.Set();
        await poll.WaitAsync(EventWait.Limit);

        Assert.All(rig.Listings, listing => Assert.Null(listing.RecordingPrograms));
        Assert.Null(rig.Listings[^1].MicrophoneName);
    }

    [Fact]
    public async Task An_overdue_replacement_poll_does_not_wait_under_the_audio_lock_for_the_previous_read()
    {
        var rig = new AudioRig();
        try
        {
            await ReplaceDuringRead(rig);
            WaitForRecording(rig, "Fresh");
            Assert.DoesNotContain(rig.Listings, listing => listing.RecordingPrograms is ["Old"]);
            Assert.Single(rig.Clock.PendingWakes, at => at == rig.Clock.Now + Poll);
            rig.Edge.CableRecording!.Sessions = [];
            rig.Clock.Advance(Poll);
            WaitForRecording(rig, null);
            Assert.Empty(rig.Listings[^1].RecordingPrograms!);
            Assert.Single(rig.Clock.PendingWakes, at => at == rig.Clock.Now + Poll);
        }
        finally
        {
            rig.Router.Shutdown();
        }
        Assert.Empty(rig.Clock.PendingWakes);
    }

    private static async Task ReplaceDuringRead(AudioRig rig)
    {
        var recording = rig.Edge.CableRecording!;
        recording.Sessions = [new(50, true, false, "Old")];
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        rig.Edge.WhileReadingSessions = () =>
        {
            rig.Edge.WhileReadingSessions = null;
            reading.Set();
            Assert.True(release.Wait(EventWait.Limit));
        };
        var replacement = Task.CompletedTask;
        var prior = Task.Run(() => rig.Clock.Advance(Poll));
        try
        {
            Assert.True(reading.Wait(EventWait.Limit));
            recording.Remove();
            recording.Sessions = [new(51, true, false, "Fresh")];
            rig.Clock.DelayNextArmUntilDue = true;
            replacement = Task.Run(recording.Return);
            await replacement.WaitAsync(EventWait.Limit);
        }
        finally
        {
            release.Set();
            await Task.WhenAll(prior, replacement).WaitAsync(EventWait.Limit);
        }
    }

    private static void WaitForRecording(AudioRig rig, string? name) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            lock (rig.Listings)
            {
                var programs = rig.Listings[^1].RecordingPrograms;
                return name is null ? programs is [] : programs is [var program] && program == name;
            }
        }, EventWait.Limit));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_overdue_arm_does_not_nest_a_read_or_lose_the_next_wake_at_shutdown(bool replace)
    {
        var rig = new AudioRig();
        var recording = rig.Edge.CableRecording!;
        recording.Sessions = [new(50, true, false, "First")];
        var reads = 0;
        var inline = false;
        using var advancing = new ThreadLocal<bool>();
        rig.Edge.WhileReadingSessions = () =>
        {
            if (++reads == 1)
            {
                recording.Sessions = [new(51, true, false, "Second")];
                rig.Clock.DelayNextArmUntilDue = true;
                if (replace)
                {
                    recording.Remove();
                    recording.Return();
                }
            }
            else
            {
                inline = advancing.Value;
            }
        };
        advancing.Value = true;
        rig.Clock.Advance(Poll);
        advancing.Value = false;
        WaitForRecording(rig, "Second");
        Assert.False(inline);
        Assert.Single(rig.Clock.PendingWakes, at => at == rig.Clock.Now + Poll);
        Assert.Equal(!replace, rig.Listings.Any(listing => listing.RecordingPrograms is ["First"]));
        Assert.Equal<string>(["Second"], rig.Listings[^1].RecordingPrograms!);
        var heard = rig.Listings.Count;
        recording.Sessions = [];
        rig.Edge.WhileReadingSessions = () =>
        {
            reads++;
            rig.Router.Shutdown();
        };
        rig.Clock.Advance(Poll);
        Assert.Empty(rig.Clock.PendingWakes);
        rig.Clock.Advance(Poll * 5);
        Assert.Equal(3, reads);
        Assert.Equal(heard, rig.Listings.Count);
    }

    [Fact]
    public void After_shutdown_nothing_is_read_and_a_read_under_way_reports_nothing()
    {
        var rig = new AudioRig();
        rig.Edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        rig.Edge.CableRecording!.Sessions = [new(50, true, false, null)];
        var reads = 0;
        rig.Edge.WhileReadingSessions = () =>
        {
            reads++;
            rig.Router.Shutdown();
        };
        var heard = rig.Listings.Count;

        rig.Clock.Advance(Poll);
        rig.Clock.Advance(Poll * 5);

        Assert.Equal(1, reads);
        Assert.Equal(heard, rig.Listings.Count);
    }
}

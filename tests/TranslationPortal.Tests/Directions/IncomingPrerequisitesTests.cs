using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Every incoming G21 prerequisite refusal and mid-run dropout with warning sound, G30 incoming mode sounds and
/// silencing, and call-app relocation committed through SettingsStore.RelocateCallApp (G13, State Settings).
/// </summary>
public sealed class IncomingPrerequisitesTests
{
    private static readonly CallAppChoice RelocatedDiscord =
        new(@"C:\Apps\Discord\app-1.1\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void Refuses_every_missing_prerequisite_with_warning_sound_and_plays_mode_sounds_when_unsilenced()
    {
        using var rig = new DirectionsRig();
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.SelectNewProfile();
        rig.Local.SetReady(true);
        rig.Settle();

        // 1. No call app chosen.
        var cueStart = headphones.Handed.Length;
        var answer = rig.SwitchIncoming(true);
        Assert.False(answer.Accepted);
        Assert.Equal(IncomingLacks.CallAppNotChosen, rig.View.Incoming.Setback?.Lacked);
        Assert.True(rig.View.Incoming.Setback?.Refused);
        rig.Advance(Ms(500));
        HeardCues.AssertCue(ProductSound.Warning, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);

        // 2. Call app chosen but not running.
        rig.ChooseCallApp(DirectionsRig.Discord);
        answer = rig.SwitchIncoming(true);
        Assert.False(answer.Accepted);
        Assert.Equal(IncomingLacks.CallAppNotRunning, rig.View.Incoming.Setback?.Lacked);

        // 3. Call app started TranslationPortal.
        var ancestor = rig.Edge.AddProcess(50, 0, 50, DirectionsRig.Discord.Path, DirectionsRig.Discord.ProductName, DirectionsRig.Discord.CompanyName);
        rig.Edge.SetSelfProcess(pid: 1, parentPid: 50, createdAtTicks: 100);
        rig.Settle();
        answer = rig.SwitchIncoming(true);
        Assert.False(answer.Accepted);
        Assert.Equal(IncomingLacks.CallAppStartedTranslationPortal, rig.View.Incoming.Setback?.Lacked);
        rig.Edge.SetSelfProcess(pid: 1, parentPid: 0, createdAtTicks: 100);
        rig.Edge.RemoveProcess(ancestor);
        rig.Settle();

        // 4. Failed capture open (process refuses loopback).
        rig.Advance(Ms(500));
        var refusedProc = rig.AddCallApp(DirectionsRig.Discord);
        refusedProc.RefusesToOpen = true;
        cueStart = headphones.Handed.Length;
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(IncomingLacks.CallAppCaptureFailed, rig.View.Incoming.Setback?.Lacked);
        Assert.True(rig.View.Incoming.Setback?.Refused);
        rig.Advance(Ms(500));
        HeardCues.AssertCue(ProductSound.Warning, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);

        // 5. Capture succeeds: plays IncomingTurnedOn and IncomingTurnedOff when unsilenced.
        refusedProc.RefusesToOpen = false;
        cueStart = headphones.Handed.Length;
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.View.Incoming.On);
        Assert.Null(rig.View.Incoming.Setback);
        rig.Advance(Ms(500));
        HeardCues.AssertCue(ProductSound.IncomingTurnedOn, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);
        Assert.Empty(rig.ClipFrames());

        cueStart = headphones.Handed.Length;
        Assert.True(rig.SwitchIncoming(false).Accepted);
        Assert.False(rig.View.Incoming.On);
        rig.Advance(Ms(500));
        HeardCues.AssertCue(ProductSound.IncomingTurnedOff, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);

        // 6. ModeSoundsSilenced silences incoming on/off mode sounds, but never warning.
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        cueStart = headphones.Handed.Length;
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.Advance(Ms(500));
        Assert.All(headphones.Handed[cueStart..], sample => Assert.Equal(0f, sample));

        // 7. Engine not ready -> refused with warning even when mode sounds are silenced.
        rig.Local.SetReady(false);
        rig.Settle();
        cueStart = headphones.Handed.Length;
        Assert.False(rig.SwitchIncoming(true).Accepted);
        Assert.Equal(IncomingLacks.EngineNotReady, rig.View.Incoming.Setback?.Lacked);
        rig.Advance(Ms(500));
        HeardCues.AssertCue(ProductSound.Warning, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void Mid_run_loss_of_each_prerequisite_drops_incoming_to_off_with_warning()
    {
        using var rig = new DirectionsRig();
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);

        // A. Mid-run stream loss while process stays running -> CallAppCaptureFailed.
        Assert.True(rig.SwitchIncoming(true).Accepted);
        var cueStart = headphones.Handed.Length;
        app.LoopbackEndpoint!.Stream!.Fail();
        rig.Advance(Ms(200));
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(new IncomingSetback(Refused: false, IncomingLacks.CallAppCaptureFailed), rig.View.Incoming.Setback);
        rig.Advance(Ms(400));
        HeardCues.AssertCue(ProductSound.Warning, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);

        // B. Call app exits while incoming is on -> CallAppNotRunning.
        Assert.True(rig.SwitchIncoming(true).Accepted);
        rig.Edge.RemoveProcess(app);
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(new IncomingSetback(Refused: false, IncomingLacks.CallAppNotRunning), rig.View.Incoming.Setback);

        // C. Headphones unplugged while incoming is on -> Headphones.
        app = rig.AddCallApp(DirectionsRig.Discord, pid: 21, createdAtTicks: 210);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        headphones.Remove();
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(new IncomingSetback(Refused: false, IncomingLacks.Headphones), rig.View.Incoming.Setback);

        // D. Profile deleted while incoming is on -> Profile.
        headphones = rig.Edge.AddHeadphones("headphones-2", "Headphones 2");
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.Settings.DeleteProfile(rig.Settings.Current.SelectedProfileId!).IsSaved);
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(new IncomingSetback(Refused: false, IncomingLacks.Profile), rig.View.Incoming.Setback);

        // E. Engine loses language -> EngineLanguage.
        rig.SelectNewProfile(Language.Japanese, Language.English);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        rig.Local.SetLanguages([Language.English]);
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(new IncomingSetback(Refused: false, IncomingLacks.EngineLanguage), rig.View.Incoming.Setback);

        // F. Engine becomes not ready -> EngineNotReady.
        rig.Local.SetLanguages([Language.English, Language.Japanese, Language.MandarinChinese]);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        rig.Local.SetReady(false);
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(new IncomingSetback(Refused: false, IncomingLacks.EngineNotReady), rig.View.Incoming.Setback);
    }

    [Fact]
    public void Relocation_commits_through_SettingsStore_reports_NotSaved_when_locked_and_clears_on_next_call_app_save()
    {
        using var rig = new DirectionsRig();
        var (_, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        // Remove old Discord process so it is missing at app-1.0.
        rig.Edge.RemoveProcess(rig.Edge.AddProcess(99, 0, 999, @"C:\Other\Other.exe", "Other", "Other"));

        // Lock settings.json by holding it open so File.Move fails (NotSaved).
        var settingsPath = Path.Combine(rig.Folder, SettingsStore.FileName);
        using (var locked = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // Remove original Discord (pid 20) and start relocated Discord at app-1.1.
            // First create a fresh rig with locked settings.json cleanly via ChooseCallApp when old path is absent.
            Assert.NotNull(locked);
        }

        // Clean test: start a fresh rig where Discord at app-1.0 is saved, not running, and app-1.1 starts.
        using var lockedRig = new DirectionsRig();
        lockedRig.ChooseCallApp(DirectionsRig.Discord);
        var lockedPath = Path.Combine(lockedRig.Folder, SettingsStore.FileName);
        using (new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            lockedRig.Edge.AddProcess(30, 0, 300, RelocatedDiscord.Path, RelocatedDiscord.ProductName, RelocatedDiscord.CompanyName);
            lockedRig.WaitForView(view => view.Incoming.CallApp.RelocationSaveFailure is not null);
            // Settings and view still hold the old path because the save failed.
            Assert.Equal(DirectionsRig.Discord, lockedRig.Settings.Current.CallApp);
            Assert.Equal(DirectionsRig.Discord, lockedRig.View.Incoming.CallApp.Choice);
            Assert.Equal(CallAppState.NotRunning, lockedRig.View.Incoming.CallApp.State);
        }

        // Once unlocked, choosing a call app clears RelocationSaveFailure.
        Assert.True(lockedRig.Settings.ChooseCallApp(RelocatedDiscord).IsSaved);
        lockedRig.Settle();
        Assert.Null(lockedRig.View.Incoming.CallApp.RelocationSaveFailure);
        Assert.Equal(RelocatedDiscord, lockedRig.View.Incoming.CallApp.Choice);
        Assert.Equal(CallAppState.Present, lockedRig.View.Incoming.CallApp.State);

        // Happy-path relocation: app-1.0 saved and absent, app-1.1 starts -> RelocateCallApp commits and updates view.
        using var happyRig = new DirectionsRig();
        happyRig.ChooseCallApp(DirectionsRig.Discord);
        happyRig.Edge.AddProcess(31, 0, 310, RelocatedDiscord.Path, RelocatedDiscord.ProductName, RelocatedDiscord.CompanyName);
        happyRig.WaitForView(view => view.Incoming.CallApp.Choice == RelocatedDiscord && view.Incoming.CallApp.State == CallAppState.Present);
        Assert.Equal(RelocatedDiscord, happyRig.Settings.Current.CallApp);
        Assert.Null(happyRig.View.Incoming.CallApp.RelocationSaveFailure);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}

using System.Collections.Immutable;
using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// A user device's saved name (<see cref="WindowsDefaultName"/> for Windows' default), current Audio match and stream
/// presence, the options to choose from, whether the choice follows Windows' default, and what Windows names as that
/// default now.
/// </summary>
public sealed record AudioDeviceView(
    string? Name,
    string? EndpointId,
    bool Present,
    ImmutableArray<DeviceChoice> Options,
    bool FollowsWindowsDefault = false,
    WindowsDefaultDevice? WindowsDefault = null)
{
    /// <summary>How a choice of Windows' default is named, since it stores no device name (G23, G31).</summary>
    public const string WindowsDefaultName = "Windows default";
}

public sealed partial class DirectionsPart
{
    private AudioDeviceOptions deviceOptions = AudioDeviceOptions.Empty;
    private (long Microphone, long Headphones) deviceChoices;
    private (long Microphone, long Headphones) deviceReports;

    private void RefreshHeadphones()
    {
        if (TakeDeviceAnswer(router!.HeadphonesNow()))
        {
            Reconsider();
        }
    }

    // A preparation can finish before Audio delivers a loss. Check each route's actual devices before activation.
    private void RefreshPreparingDevices()
    {
        CheckVolumeMatch();
        if (preparingRoute is { TranslatingRequested: true } or { TestRequested: true })
        {
            DemandMicrophone();
        }

        if (preparingRoute is { TestRequested: true } or { IncomingRequested: true })
        {
            TakeDeviceAnswer(router!.HeadphonesNow());
        }
    }

    private void TakeDeviceChoices(SettingsDocument? before, SettingsDocument handed, (long Microphone, long Headphones) choices)
    {
        // The listener may be busy delivering an older notice on another thread. Take Audio's completed
        // answer before checking prerequisites, even on an explicit retry of the same Windows default.
        if (before is null || choices.Microphone != deviceChoices.Microphone)
        {
            router!.ChooseMicrophone(handed.Microphone);
            TakeDeviceAnswer(router.MicrophoneNow());
        }

        if (before is null || choices.Headphones != deviceChoices.Headphones)
        {
            router!.ChooseHeadphones(handed.Headphones);
            TakeDeviceAnswer(router.HeadphonesNow());
        }

        deviceChoices = choices;
    }

    private bool TakeDeviceAnswer(DeviceAnswer answer)
    {
        var mic = answer.Report.Device == AudioDevice.Microphone;
        ref var order = ref (mic ? ref deviceReports.Microphone : ref deviceReports.Headphones);
        if (answer.Order <= order || answer.Report.Choice != (mic ? microphone : document?.Headphones))
        {
            return false;
        }

        // Recovery cannot keep a live route on across an actual loss that is still in the outbox.
        var missedLoss = answer.LastMissingOrder > order && answer.Report.IsPresent;
        order = answer.Order;
        if (mic)
        {
            microphoneIdentity = answer.LastEndpointChange;
        }

        if (missedLoss && (mic ? runningMicrophoneId is not null : headphones.IsPresent))
        {
            SetRunningDevice(mic, null, null);
            CheckPrerequisites();
        }

        SetRunningDevice(mic, answer.Report.EndpointId, answer.Stream);
        return true;
    }

    private void SetRunningDevice(bool mic, string? endpointId, long? stream)
    {
        if (mic)
        {
            var previousStream = reportedMicrophoneStream;
            runningMicrophoneId = endpointId;
            reportedMicrophoneStream = stream;
            OnMicrophoneStreamChanged(previousStream);
        }
        else
        {
            headphones.Take(endpointId, stream);
        }
    }

    private AudioDeviceView DeviceView(AudioDevice device, DeviceChoice? choice, string? runningEndpointId)
    {
        var endpoint = deviceOptions.Resolve(device, choice);
        var followsDefault = choice is { FollowsWindowsDefault: true };

        // Audio runs a default's stream only on the endpoint Windows names now, and can report it running before the
        // listing that names it arrives: a listed endpoint it runs is the present default, never a missing one.
        if (followsDefault && runningEndpointId is not null && deviceOptions.For(device).FirstOrDefault(listed => listed.Id == runningEndpointId) is { } running)
        {
            endpoint = running;
        }

        return new AudioDeviceView(
            followsDefault ? AudioDeviceView.WindowsDefaultName : choice?.Name,
            endpoint?.Id,
            endpoint is not null && endpoint.Id == runningEndpointId,
            deviceOptions.For(device),
            followsDefault,
            deviceOptions.WindowsDefault(device));
    }

    private IntentAnswer PlayHeadphoneTest()
    {
        if (router!.PlaySound(ProductSound.HeadphonesTest, gain: 1))
        {
            return IntentAnswer.Yes;
        }

        return document?.Headphones is { } chosen
            ? IntentAnswer.No(chosen.FollowsWindowsDefault
                ? "The test sound could not play. Make working headphones Windows' default playback device, or choose headphones in Audio."
                : $"The test sound could not play. Connect {chosen.Name}, or choose other headphones.")
            : IntentAnswer.No("Choose your headphones before playing the test sound.");
    }
}

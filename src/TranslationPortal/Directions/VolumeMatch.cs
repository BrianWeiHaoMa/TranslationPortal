using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

internal sealed record VolumeMatchOffer(string Token, int Entry, double Before, double Original, double Suggested, bool Applied);

internal sealed record VolumeMatchView(
    string? StartToken = null, string? ActiveToken = null, bool AwaitingHold = false, bool AwaitingSpeech = false,
    bool ReleaseHoldFirst = false, bool SentenceBegun = false, VolumeMatchOffer? Offer = null, string? PreviewToken = null, string? Reason = null)
{
    internal bool Previewing => PreviewToken is not null;
}

public sealed partial class DirectionsPart
{
    private const string StaleMatch = "The test or its settings changed. Run another spoken test.";
    private static readonly IntentAnswer StaleAnswer = IntentAnswer.No(StaleMatch) with { VisitOnly = true };
    private sealed record MatchSource(long Revision, long Microphone, long? Stream, HeadphoneOutput Output);
    private long microphoneIdentity;
    private MatchSource? matchSource;
    private long matchRevision;
    private long matchSequence;
    private string? calibration;
    private int? matchEntry;
    private float matchInputPeak;
    private VolumeMatchOffer? matchOffer;
    private string? matchReason;
    private VolumeMatchWrite? savingMatch;

    // A separate one-sentence request shares the test route, never the ordinary G29 switch.
    private bool TestIntakeAllowed => calibration is null || (matchEntry is null && MatchEngineCurrent);
    private bool MatchEngineCurrent => document?.Engine == effectiveEngine && preparingSelection is null
        && settings.VolumeMatchRevision == matchRevision && engines.GetValueOrDefault(effectiveEngine)?.IsReady == true;

    private string? MatchStartToken => OutgoingRestsInOff && MatchEngineCurrent
        ? $"{effectiveEngine.Name()}-{matchRevision}-{matchSequence}-{document!.OutgoingCaptureStyle}" : null;

    private string? PreviewToken => replaying is { VolumePreview: true } preview ? $"preview-{preview.ClipId}" : null;

    private VolumeMatchView VolumeMatchState()
    {
        var awaiting = calibration is not null && HeadphoneTestActive && matchEntry is null;
        return new(MatchStartToken, calibration, awaiting && !OpenMicEffective, awaiting && OpenMicEffective,
            awaiting && HeadphoneTestNeedsHoldRelease, calibration is not null && matchEntry is not null, matchOffer, PreviewToken, matchReason);
    }

    internal Task<IntentAnswer> HandVolumeMatch(string action, string token) => action is "apply" or "undo"
        ? SaveVolumeMatch(action, token) : HandAction(() => OnVolumeMatch(action, token));

    private IntentAnswer OnVolumeMatch(string action, string token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return StaleAnswer;
        }

        if (action == "start")
        {
            return token == MatchStartToken ? StartHeadphoneTest(token) : StaleAnswer;
        }

        if (action == "cancel" && token == calibration)
        {
            Cancel(clock.Now);
            return IntentAnswer.Yes;
        }

        if (action == "stop" && PreviewToken == token)
        {
            StopReplay();
            return IntentAnswer.Yes;
        }

        if (action != "preview" || CurrentOffer(token) is not { Applied: false } offer)
        {
            return StaleAnswer;
        }

        StartReplay(offer.Entry, offer.Suggested);
        return IntentAnswer.Yes;
    }

    private VolumeMatchOffer? CurrentOffer(string token)
    {
        // Delivery of an endpoint change may be queued behind this click.
        if (TakeDeviceAnswer(router!.MicrophoneNow()) | TakeDeviceAnswer(router.HeadphonesNow()))
        {
            Reconsider();
        }

        CheckVolumeMatch();
        return savingMatch is null && matchOffer?.Token == token ? matchOffer : null;
    }

    private async Task<IntentAnswer> SaveVolumeMatch(string action, string token)
    {
        var request = new VolumeMatchWrite();
        long revision = 0;
        double volume = 0;
        var allowed = await HandAction(() =>
        {
            if (CurrentOffer(token) is not { } offer || offer.Applied != (action == "undo"))
            {
                return StaleAnswer;
            }

            revision = matchSource!.Revision;
            volume = offer.Applied ? offer.Before : offer.Suggested;
            savingMatch = request;
            return IntentAnswer.Yes;
        }).ConfigureAwait(false);
        if (!allowed.Accepted)
        {
            return allowed;
        }

        // Never hold Directions behind a settings write. Settings checks both guards under the replacement gate.
        try
        {
            var saved = await Task.Run(() => settings.SaveMatchedVolume(revision, volume, request)).ConfigureAwait(false);
            return saved.IsSaved ? IntentAnswer.Yes
                : IntentAnswer.No(saved.Reason!) with { VisitOnly = saved.Outcome == SettingsOutcome.Refused };
        }
        finally
        {
            // Subscribers can fail after the move. Reconcile the actual outcome even in that case.
            await HandAction(() =>
            {
                if (savingMatch != request)
                {
                    return StaleAnswer;
                }

                savingMatch = null;
                if (request.Committed && action == "apply")
                {
                    matchSource = matchSource! with { Revision = revision + 1 };
                    matchOffer = matchOffer! with { Token = NextMatchToken(), Applied = true };
                }
                else if (request.Committed)
                {
                    ForgetVolumeMatch();
                }

                CheckVolumeMatch();
                Publish();
                return IntentAnswer.Yes;
            }).ConfigureAwait(false);
        }
    }

    private string NextMatchToken() => (++matchSequence).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private MatchSource CurrentMatchSource() => new(matchRevision, microphoneIdentity, reportedMicrophoneStream, headphones.Output);

    private void BeginTestEntry(int number)
    {
        ForgetVolumeMatch();
        matchSource = CurrentMatchSource();
        matchEntry = number;
        matchInputPeak = 0;
    }

    private void FinishVolumeMatch(OutgoingUtterance utterance, TranscriptEntry? completed)
    {
        if (matchEntry != utterance.Number)
        {
            return;
        }

        var dedicated = calibration is not null;
        if (dedicated)
        {
            calibration = null;
            EndHeadphoneTest();
        }

        if (utterance.Typed || completed?.Outcome != UtteranceOutcome.Voiced)
        {
            ForgetVolumeMatch(dedicated ? "No spoken test finished. Try another sentence." : null);
            return;
        }

        var stamp = utterance.Stamp;
        if (!MatchEngineCurrent || stamp.Engine.Name != effectiveEngine || stamp.Profile != document!.SelectedProfile
            || stamp.Speed != document.OutgoingVoiceSpeed
            || stamp.Voice != UtteranceStamp.VoiceInUse(document, stamp.Engine, stamp.Profile.CallLanguage))
        {
            ForgetVolumeMatch(StaleMatch);
            return;
        }

        var clip = replayClips.Find(utterance.Number)?.Clip;
        if (clip is null || utterance.MicrophoneLevel is not { } mic
            || VolumeMatchLevel.Measure(clip.Samples, clip.SampleRate) is not { } voice)
        {
            ForgetVolumeMatch("Try a clear sentence at normal call volume, away from background noise.");
            return;
        }

        if (mic.Match(voice, document.OutgoingOriginalVolume, matchInputPeak) is not { } gain)
        {
            ForgetVolumeMatch("These levels cannot be matched safely. Check your mic distance and try another sentence.");
            return;
        }

        matchOffer = new(NextMatchToken(), utterance.Number, document.OutgoingVoiceVolume, document.OutgoingOriginalVolume, gain, false);
    }

    private void CheckVolumeMatch()
    {
        if (matchSource is not { } source)
        {
            return;
        }

        if (source.Stream is not null && capture is null && reportedMicrophoneStream is null)
        {
            // The idle lease elapsed. Windows still reports the selected endpoint while no stream is demanded.
            matchSource = source = source with { Stream = null };
        }

        // Only our own committed edit can stand in for the next revision until its completion event.
        var revision = settings.VolumeMatchRevision;
        var ownSave = revision == source.Revision + 1 && savingMatch is { Committed: true };
        if (mode != OutgoingMode.Off || shuttingDown || (source.Revision != revision && !ownSave)
            || microphoneIdentity != source.Microphone || reportedMicrophoneStream != source.Stream
            || headphones.Output != source.Output || engines.GetValueOrDefault(effectiveEngine)?.IsReady != true
            || (matchOffer is { } offer && replayClips.Find(offer.Entry) is null)
            || speechDetectionFailure is not null
            || (calibration is not null && !HeadphoneTestActive && preparingRoute is not { TestRequested: true }))
        {
            if (calibration is not null)
            {
                EndHeadphoneTest();
            }

            ForgetVolumeMatch(StaleMatch);
        }
    }

    private void ForgetVolumeMatch(string? reason = null)
    {
        savingMatch?.Cancel();
        savingMatch = null;
        if (replaying is { VolumePreview: true })
        {
            StopReplay();
        }

        matchOffer = null;
        matchEntry = null;
        matchSource = null;
        matchReason = reason;
    }
}

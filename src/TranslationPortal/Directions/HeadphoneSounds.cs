using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    // G19: at most one failure sound per second across both directions and headphone tests, counted from when
    // Directions actually started a failure sound (not silenced, and accepted on present headphones).
    private static readonly TimeSpan FailureSoundCooldown = TimeSpan.FromSeconds(1);

    private Instant? lastFailureSoundStartedAt;

    /// <summary>The three groups G30 lets the user silence one by one.</summary>
    private enum SoundGroup
    {
        /// <summary>The five mode sounds, the cancel's, and the clear-memory hotkey's.</summary>
        ModeAndCancel,

        /// <summary>A push-to-talk press outside translating, which plays that mode's own sound.</summary>
        PushToTalkPress,

        /// <summary>The warning and both failure sounds (G19).</summary>
        WarningsAndFailures,
    }

    /// <summary>
    /// The one place a sound G30 or G19 names is let through or silenced, and given its loudness: silenced by every
    /// sound's setting or by its group's, otherwise played at the cue volume. The headphones' test sound (G33) and voice
    /// samples (G29) are never asked here.
    /// </summary>
    private bool PlayCue(ProductSound sound, SoundGroup group)
    {
        var current = document!;
        var silenced = current.SoundEffectsSilenced || group switch
        {
            SoundGroup.ModeAndCancel => current.ModeSoundsSilenced,
            SoundGroup.PushToTalkPress => current.PressSoundSilenced,
            SoundGroup.WarningsAndFailures => current.WarningSoundsSilenced,
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        };
        return !silenced && router!.PlaySound(sound, CueGain(current));
    }

    // The default volume plays each sound exactly as made, as builds before the setting did.
    private static double CueGain(SettingsDocument document) => document.CueVolume / SettingsRules.DefaultCueVolume;

    /// <summary>
    /// From any thread: plays one cue on the headphones at the saved cue volume, so the user hears the volume they chose,
    /// unless every sound is silenced or TranslationPortal is quitting. It answers no group's setting: the volume governs
    /// every group, so a preview plays while any one is silenced (G30). Like every product sound it plays only while the
    /// headphones are present, and never on the virtual microphone.
    /// </summary>
    public void PreviewCueVolume() => thread.Post(() => PlayCueVolumePreview());

    // On Directions' thread (R1). False when nothing played.
    private bool PlayCueVolumePreview()
    {
        if (shuttingDown || document is not { SoundEffectsSilenced: false } current)
        {
            return false;
        }

        // The translating sound stands for every cue: it is the one heard most.
        return router!.PlaySound(ProductSound.EnteredTranslating, CueGain(current));
    }

    // The page's Test beside Cue volume: zero arguments, answered by whether the cue played.
    private IntentAnswer? CuePreviewIntent(Intent intent)
    {
        if (intent.Name != Intent.PreviewCueVolumeName)
        {
            return null;
        }

        if (intent.Arguments.Count != 0)
        {
            return IntentAnswer.No("Testing the cue volume takes no arguments.");
        }

        if (document is { SoundEffectsSilenced: true })
        {
            return IntentAnswer.No("Sound effects are off. Turn Sound effects on to hear the cue volume.");
        }

        return PlayCueVolumePreview()
            ? IntentAnswer.Yes
            : IntentAnswer.No("The cue could not play. Connect your headphones, or choose headphones in Audio.");
    }

    private void PlayModeSound(OutgoingMode entered) => PlayCue(ModeSound(entered), SoundGroup.ModeAndCancel);

    private void PlayIncomingModeSound(bool on) =>
        PlayCue(on ? ProductSound.IncomingTurnedOn : ProductSound.IncomingTurnedOff, SoundGroup.ModeAndCancel);

    private static ProductSound ModeSound(OutgoingMode mode) => mode switch
    {
        OutgoingMode.Translating => ProductSound.EnteredTranslating,
        OutgoingMode.PassThrough => ProductSound.EnteredPassThrough,
        OutgoingMode.Off => ProductSound.WentOff,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>
    /// A push-to-talk press in off with no test on, or in pass-through, is answered by that mode's own sound, in its own
    /// group, once for the hold: Hotkeys reports one press per hold (G30).
    /// </summary>
    private void PlayPressedModeSound()
    {
        if (mode == OutgoingMode.PassThrough || (mode == OutgoingMode.Off && !HeadphoneTestActive))
        {
            PlayCue(ModeSound(mode), SoundGroup.PushToTalkPress);
        }
    }

    /// <summary>The seventh sound, for a cancel that stopped voicing or discarded an utterance, grouped with the mode sounds (G30).</summary>
    private void PlayCancelSound() => PlayCue(ProductSound.Cancelled, SoundGroup.ModeAndCancel);

    private void PlayWarningSound() => PlayCue(ProductSound.Warning, SoundGroup.WarningsAndFailures);

    // Shared across outgoing, test, incoming, and listening failures so a burst plays at most one failure sound per second (G19).
    private void PlayFailureCue(ProductSound sound)
    {
        var now = clock.Now;
        if (lastFailureSoundStartedAt is { } previous && now - previous < FailureSoundCooldown)
        {
            return;
        }

        if (PlayCue(sound, SoundGroup.WarningsAndFailures))
        {
            lastFailureSoundStartedAt = now;
        }
    }

    /// <summary>An outgoing or test utterance's failure (G19, G29).</summary>
    private void PlayFailureSound() => PlayFailureCue(ProductSound.Failure);

    /// <summary>An incoming or listening utterance's failure, its own sound so the ear tells the directions apart (G19, G30).</summary>
    private void PlayIncomingFailureSound() => PlayFailureCue(ProductSound.IncomingFailure);

    /// <summary>The eighth sound, for the clear-memory hotkey's emptying, grouped with the mode sounds (G30).</summary>
    private void PlayConversationEmptiedSound() => PlayCue(ProductSound.ConversationEmptied, SoundGroup.ModeAndCancel);
}

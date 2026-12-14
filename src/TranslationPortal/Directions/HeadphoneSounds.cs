using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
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
    private void PlayCue(ProductSound sound, SoundGroup group)
    {
        var current = document!;
        var silenced = current.SoundEffectsSilenced || group switch
        {
            SoundGroup.ModeAndCancel => current.ModeSoundsSilenced,
            SoundGroup.PushToTalkPress => current.PressSoundSilenced,
            SoundGroup.WarningsAndFailures => current.WarningSoundsSilenced,
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        };
        if (!silenced)
        {
            // The default volume plays each sound exactly as made, as builds before the setting did.
            router!.PlaySound(sound, current.CueVolume / SettingsRules.DefaultCueVolume);
        }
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

    /// <summary>An outgoing or test utterance's failure (G19, G29).</summary>
    private void PlayFailureSound() => PlayCue(ProductSound.Failure, SoundGroup.WarningsAndFailures);

    /// <summary>An incoming or listening utterance's failure, its own sound so the ear tells the directions apart (G19, G30).</summary>
    private void PlayIncomingFailureSound() => PlayCue(ProductSound.IncomingFailure, SoundGroup.WarningsAndFailures);

    /// <summary>The eighth sound, for the clear-memory hotkey's emptying, grouped with the mode sounds (G30).</summary>
    private void PlayConversationEmptiedSound() => PlayCue(ProductSound.ConversationEmptied, SoundGroup.ModeAndCancel);
}

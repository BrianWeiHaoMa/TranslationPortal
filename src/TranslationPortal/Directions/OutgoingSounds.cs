using TranslationPortal.Audio;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private void PlayModeSound(OutgoingMode entered)
    {
        if (document!.ModeSoundsSilenced)
        {
            return;
        }

        router!.PlaySound(ModeSound(entered));
    }

    private static ProductSound ModeSound(OutgoingMode mode) => mode switch
    {
        OutgoingMode.Translating => ProductSound.EnteredTranslating,
        OutgoingMode.PassThrough => ProductSound.EnteredPassThrough,
        OutgoingMode.Off => ProductSound.WentOff,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>
    /// A push-to-talk press in off with no test on, or in pass-through, is answered by that mode's own sound whatever
    /// the silencing setting, once for the hold: Hotkeys reports one press per hold (G30).
    /// </summary>
    private void PlayPressedModeSound()
    {
        if (mode == OutgoingMode.PassThrough || (mode == OutgoingMode.Off && !HeadphoneTestActive))
        {
            router!.PlaySound(ModeSound(mode));
        }
    }

    /// <summary>The seventh sound, for a cancel that stopped voicing or discarded an utterance, silenced with the mode sounds (G30).</summary>
    private void PlayCancelSound()
    {
        if (!document!.ModeSoundsSilenced)
        {
            router!.PlaySound(ProductSound.Cancelled);
        }
    }

    private void PlayWarningSound() => router!.PlaySound(ProductSound.Warning);

    private void PlayFailureSound() => router!.PlaySound(ProductSound.Failure);
}

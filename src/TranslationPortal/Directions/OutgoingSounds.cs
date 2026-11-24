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

        router!.PlaySound(entered switch
        {
            OutgoingMode.Translating => ProductSound.EnteredTranslating,
            OutgoingMode.PassThrough => ProductSound.EnteredPassThrough,
            OutgoingMode.Off => ProductSound.WentOff,
            _ => throw new ArgumentOutOfRangeException(nameof(entered)),
        });
    }

    private void PlayWarningSound() => router!.PlaySound(ProductSound.Warning);

    private void PlayFailureSound() => router!.PlaySound(ProductSound.Failure);
}

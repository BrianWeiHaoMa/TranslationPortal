using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    /// <summary>Saves the outgoing voice speed, used by outgoing utterances and tests that begin afterwards (G7, G29).</summary>
    public SettingsResult SetOutgoingVoiceSpeed(VoiceSpeed speed) =>
        Change(document => Enum.IsDefined(speed) ? document with { OutgoingVoiceSpeed = speed } : Refuse(NotASpeed));

    /// <summary>Saves the incoming voice speed, used by incoming utterances that begin afterwards (G13).</summary>
    public SettingsResult SetIncomingVoiceSpeed(VoiceSpeed speed) =>
        Change(document => Enum.IsDefined(speed) ? document with { IncomingVoiceSpeed = speed } : Refuse(NotASpeed));

    private const string NotASpeed = "That is not a voice speed.";
}

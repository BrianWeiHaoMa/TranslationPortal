using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace TranslationPortal.Probe;

/// <summary>Reads, and never sets, which recording endpoint Windows uses as its default communications device.</summary>
public static class WindowsDefaults
{
    /// <summary>The identifier of the default communications recording endpoint, or null when Windows has none.</summary>
    public static string? CommunicationsMicrophoneId()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications))
            {
                return null;
            }

            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            return device.ID;
        }
        catch (COMException)
        {
            return null;
        }
    }
}

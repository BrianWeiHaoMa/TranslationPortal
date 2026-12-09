using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Lists the audio sessions Windows keeps on one recording endpoint (IAudioSessionManager2, IAudioSessionControl2): each
/// session's process, whether it is recording now, whether it is Windows' system-sounds session, and its own name. It
/// asks Windows' audio system only, never a program's settings (N1), and changes no session's volume or mute (R2).
/// </summary>
internal static class WindowsCaptureSessions
{
    /// <summary>The sessions on the active recording endpoint with this identifier, or null when Windows cannot list them.</summary>
    public static IReadOnlyList<CaptureSession>? Read(MMDeviceEnumerator enumerator, string endpointId)
    {
        try
        {
            using var device = enumerator.GetDevice(endpointId);
            if (device.State != DeviceState.Active || device.DataFlow != DataFlow.Capture)
            {
                return null;
            }

            // Made for this device object, listing the sessions as it is made; disposing the device disposes it.
            var listed = device.AudioSessionManager.Sessions;
            var sessions = new List<CaptureSession>(listed.Count);
            for (var index = 0; index < listed.Count; index++)
            {
                using var session = listed[index];
                sessions.Add(new CaptureSession(
                    (int)session.GetProcessID,
                    session.State == AudioSessionState.AudioSessionStateActive,
                    session.IsSystemSoundsSession,
                    session.DisplayName));
            }

            return sessions;
        }
        catch (Exception failure) when (failure is COMException or InvalidOperationException or InvalidCastException or ObjectDisposedException)
        {
            // An endpoint that went, or one whose sessions Windows will not list: unknown, never "nobody records".
            return null;
        }
    }
}

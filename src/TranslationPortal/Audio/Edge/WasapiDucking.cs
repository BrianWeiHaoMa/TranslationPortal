using System.Reflection;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Opts a render stream, initialized and not yet started, out of lowering other programs' streams
/// (<c>IAudioClientDuckingControl::SetDuckingOptionsForCurrentStream</c>) and its session out of being lowered
/// (<c>IAudioSessionControl2::SetDuckingPreference</c>), the two calls S14 names. Both services come only from the
/// client's <c>IAudioClient::GetService</c>, which NAudio 3.3.0 keeps internal with the interface and its session
/// wrapper's constructor: the edge takes the client's COM object from NAudio's internal <c>AudioClient.Client</c>
/// (pinned by a check) and calls the three methods through its own declarations, from <c>audioclient.h</c> and
/// <c>audiopolicy.h</c>.
/// </summary>
public static class WasapiDucking
{
    private const int DoNotDuckOtherStreams = 0x1; // AUDIO_DUCKING_OPTIONS_DO_NOT_DUCK_OTHER_STREAMS, audioclient.h

    private static readonly Guid AudioClientId = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    private static readonly Guid DuckingControlId = new("C789D381-A28C-4168-B28F-D3A837924DC3");
    private static readonly Guid SessionControlId = new("F4B1A599-7266-4319-A8CA-E70ACB11E8CD");

    /// <summary>NAudio's internal property holding the client's COM object; null if this NAudio has none.</summary>
    public static PropertyInfo? ClientProperty { get; } =
        typeof(AudioClient).GetProperty("Client", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>Throws <see cref="AudioEdgeException"/> when Windows refuses either opt-out, so the stream is not played.</summary>
    public static void OptOut(AudioClient client)
    {
        var services = Services(client);
        try
        {
            var duckingId = DuckingControlId;
            Check(services.GetService(ref duckingId, out var ducking), "Windows offers no ducking control for the stream");
            try
            {
                var control = (IAudioClientDuckingControl)Marshal.GetObjectForIUnknown(ducking);
                try
                {
                    Check(control.SetDuckingOptionsForCurrentStream(DoNotDuckOtherStreams), "Windows refused to keep the stream from ducking others");
                }
                finally
                {
                    Marshal.ReleaseComObject(control);
                }
            }
            finally
            {
                Marshal.Release(ducking);
            }

            var sessionId = SessionControlId;
            Check(services.GetService(ref sessionId, out var session), "Windows offers no session control for the stream");

            try
            {
                var control = (IAudioSessionControl2)Marshal.GetObjectForIUnknown(session);
                try
                {
                    Check(control.SetDuckingPreference(optOut: 1), "Windows refused to keep the stream from being ducked");
                }
                finally
                {
                    Marshal.ReleaseComObject(control);
                }
            }
            finally
            {
                Marshal.Release(session);
            }
        }
        catch (Exception failure) when (failure is COMException or InvalidCastException)
        {
            throw new AudioEdgeException($"Windows refused to keep the stream out of ducking: {failure.Message}");
        }
        finally
        {
            Marshal.ReleaseComObject(services);
        }
    }

    private static IAudioClientServices Services(AudioClient client)
    {
        if (ClientProperty?.GetValue(client) is not { } wrapper || !ComWrappers.TryGetComInstance(wrapper, out var unknown))
        {
            throw new AudioEdgeException("This NAudio gives no way to the audio client's services.");
        }

        try
        {
            var iid = AudioClientId;
            Check(Marshal.QueryInterface(unknown, in iid, out var audioClient), "The audio client is not an IAudioClient");
            try
            {
                return (IAudioClientServices)Marshal.GetObjectForIUnknown(audioClient);
            }
            finally
            {
                Marshal.Release(audioClient);
            }
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    private static void Check(int result, string message)
    {
        if (result < 0)
        {
            throw new AudioEdgeException($"{message} (0x{result:X8}).");
        }
    }

    // IAudioClient, audioclient.h: every slot up to GetService, the only one called.
    [ComImport]
    [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClientServices
    {
        [PreserveSig]
        int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);

        [PreserveSig]
        int GetBufferSize(out uint frames);

        [PreserveSig]
        int GetStreamLatency(out long latency);

        [PreserveSig]
        int GetCurrentPadding(out uint frames);

        [PreserveSig]
        int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);

        [PreserveSig]
        int GetMixFormat(out IntPtr format);

        [PreserveSig]
        int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

        [PreserveSig]
        int Start();

        [PreserveSig]
        int Stop();

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int SetEventHandle(IntPtr handle);

        [PreserveSig]
        int GetService(ref Guid iid, out IntPtr service);
    }

    // IAudioSessionControl2, audiopolicy.h: IAudioSessionControl's slots, then its own up to SetDuckingPreference.
    [ComImport]
    [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig]
        int GetState(out int state);

        [PreserveSig]
        int GetDisplayName(out IntPtr name);

        [PreserveSig]
        int SetDisplayName(IntPtr name, IntPtr eventContext);

        [PreserveSig]
        int GetIconPath(out IntPtr path);

        [PreserveSig]
        int SetIconPath(IntPtr path, IntPtr eventContext);

        [PreserveSig]
        int GetGroupingParam(out Guid grouping);

        [PreserveSig]
        int SetGroupingParam(IntPtr grouping, IntPtr eventContext);

        [PreserveSig]
        int RegisterAudioSessionNotification(IntPtr events);

        [PreserveSig]
        int UnregisterAudioSessionNotification(IntPtr events);

        [PreserveSig]
        int GetSessionIdentifier(out IntPtr identifier);

        [PreserveSig]
        int GetSessionInstanceIdentifier(out IntPtr identifier);

        [PreserveSig]
        int GetProcessId(out uint processId);

        [PreserveSig]
        int IsSystemSoundsSession();

        [PreserveSig]
        int SetDuckingPreference(int optOut);
    }

    // IAudioClientDuckingControl, audioclient.h, Windows build 20348 and later.
    [ComImport]
    [Guid("C789D381-A28C-4168-B28F-D3A837924DC3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClientDuckingControl
    {
        [PreserveSig]
        int SetDuckingOptionsForCurrentStream(int options);
    }
}

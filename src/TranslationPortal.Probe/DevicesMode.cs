using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Probe;

/// <summary>Lists the endpoints the app's Audio edge lists, with VB-CABLE's two sides as the edge recognises them (P1).</summary>
public static class DevicesMode
{
    public const string Usage = "devices                                   list the endpoints the app sees, and VB-CABLE's";

    public static int Run(ProbeRun run, ProbeArguments arguments)
    {
        var endpoints = run.Edge.ActiveEndpoints();
        if (endpoints.Count == 0)
        {
            run.Out.WriteLine("Found no audio endpoint: Windows lists no active recording or playback endpoint on this PC.");
            return ProbeExit.Done;
        }

        var communications = WindowsDefaults.CommunicationsMicrophoneId();
        foreach (var flow in new[] { EndpointFlow.Capture, EndpointFlow.Render })
        {
            var ofFlow = endpoints.Where(endpoint => endpoint.Flow == flow).ToList();
            run.Out.WriteLine($"{(flow == EndpointFlow.Capture ? "Recording" : "Playback")} endpoints ({ofFlow.Count}):");
            foreach (var endpoint in ofFlow)
            {
                run.Out.WriteLine($"  \"{endpoint.Name}\"{Remark(endpoint, communications)}");
            }
        }

        var playback = endpoints.FirstOrDefault(endpoint => endpoint.CableSide == VirtualCableSide.Playback);
        var recording = endpoints.FirstOrDefault(endpoint => endpoint.CableSide == VirtualCableSide.Recording);
        run.Out.WriteLine(
            playback is not null && recording is not null ? $"VB-CABLE: both sides recognised. The virtual microphone call apps list is \"{recording.Name}\"."
            : playback is null && recording is null ? "VB-CABLE: found neither side. Install it from https://vb-audio.com/Cable/, or enable both of its endpoints."
            : $"VB-CABLE: found only its {(playback is null ? "recording" : "playback")} side. Enable the other in Windows' sound settings.");
        return ProbeExit.Done;
    }

    private static string Remark(AudioEndpoint endpoint, string? communications)
    {
        var remarks = new List<string>();
        if (endpoint.CableSide == VirtualCableSide.Playback)
        {
            remarks.Add("VB-CABLE's playback side, where the app plays the virtual microphone");
        }

        if (endpoint.CableSide == VirtualCableSide.Recording)
        {
            remarks.Add("VB-CABLE's recording side, the virtual microphone call apps list");
        }

        if (endpoint.Id == communications)
        {
            remarks.Add("Windows' default communications device");
        }

        return remarks.Count == 0 ? "" : $"  <- {string.Join("; ", remarks)}";
    }
}

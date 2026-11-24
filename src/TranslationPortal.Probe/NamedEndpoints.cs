using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Probe;

/// <summary>Finds the endpoint the user named among those the app's Audio edge lists.</summary>
public static class NamedEndpoints
{
    /// <summary>
    /// The endpoint of this flow whose name is <paramref name="name"/>, ignoring case, or else the only one whose name
    /// contains it. Null when none does; throws <see cref="ProbeUsageException"/> when several contain it.
    /// </summary>
    public static AudioEndpoint? Find(IReadOnlyList<AudioEndpoint> endpoints, EndpointFlow flow, string name)
    {
        var ofFlow = endpoints.Where(endpoint => endpoint.Flow == flow).ToList();
        var exact = ofFlow.FirstOrDefault(endpoint => string.Equals(endpoint.Name, name, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var containing = ofFlow.Where(endpoint => endpoint.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return containing.Count switch
        {
            0 => null,
            1 => containing[0],
            _ => throw new ProbeUsageException(
                $"More than one {Kind(flow)} endpoint is named like \"{name}\": {string.Join(", ", containing.Select(e => $"\"{e.Name}\""))}. Name one exactly."),
        };
    }

    /// <summary>The words for an endpoint the user named that was not found, with what Windows lists instead.</summary>
    public static string NotFound(IReadOnlyList<AudioEndpoint> endpoints, EndpointFlow flow, string name)
    {
        var ofFlow = endpoints.Where(endpoint => endpoint.Flow == flow).Select(endpoint => $"\"{endpoint.Name}\"").ToList();
        return ofFlow.Count == 0
            ? $"Found no {Kind(flow)} endpoint named \"{name}\": Windows lists no active {Kind(flow)} endpoint on this PC."
            : $"Found no {Kind(flow)} endpoint named \"{name}\". Windows lists: {string.Join(", ", ofFlow)}.";
    }

    public static string Kind(EndpointFlow flow) => flow == EndpointFlow.Capture ? "recording" : "playback";
}

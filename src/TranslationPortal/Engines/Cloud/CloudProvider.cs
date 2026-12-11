using System.Net;
using System.Text.Json;

namespace TranslationPortal.Engines;

/// <summary>
/// What one cloud provider supplies to the one owner of every provider's key (<see cref="CloudKeys"/>): its key file's
/// name in the data folder, its one HTTPS destination, the header a request carries the key in, the resource its key
/// check asks for, and how its answer to that check names the key invalid. Everything else about a key is the owner's.
/// </summary>
/// <param name="Label">What the window calls the provider's engine, for the one sentence the owner says itself.</param>
/// <param name="IsKeyRejection">Whether an unsuccessful answer to the key check names the key invalid (G3).</param>
public sealed record CloudProvider(
    string Label,
    string KeyFileName,
    Uri Destination,
    string KeyHeader,
    string KeyCheckResource,
    Func<JsonElement, HttpStatusCode, bool> IsKeyRejection)
{
    /// <summary>The name of the file about to replace the key file (State <i>Cloud key</i>).</summary>
    public string ReplacementFileName => KeyFileName + ".new";
}

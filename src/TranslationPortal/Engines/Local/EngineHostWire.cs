using System.Text.Json;
using System.Text.Json.Serialization;

namespace TranslationPortal.Engines;

/// <summary>
/// The one definition of what crosses between the app and the engine host, over the host's standard input and output
/// (Composition Engines). Compiled into both executables. Each message is one line: <see cref="Marker"/>, then the
/// message as JSON. A reader ignores any line, or the part of one before the marker, that is not a message, so text a
/// native library prints to standard output cannot be taken for an answer.
/// </summary>
internal static class EngineHostWire
{
    /// <summary>The host's file name in the app folder; also what Windows Error Reporting excludes (S13).</summary>
    internal const string HostFileName = "TranslationPortal.EngineHost.exe";

    internal const string Marker = "\u001ETranslationPortal.EngineHost/1 ";

    /// <summary>
    /// The host's argument that keeps it on the CPU builds; without it the host tries the CUDA 12 builds on the graphics
    /// card first (Composition Engines).
    /// </summary>
    internal const string CpuBuildsOnly = "--cpu-builds-only";

    /// <summary>Loads the models the steps need; answered once they are loaded, or with <see cref="Causes.LoadFailed"/>.</summary>
    internal const string Load = "load";

    /// <summary>Recognizes <see cref="EngineHostRequest.Samples"/> in <see cref="EngineHostRequest.Language"/>.</summary>
    internal const string Recognize = "recognize";

    /// <summary>
    /// Translates <see cref="EngineHostRequest.Text"/> from <see cref="EngineHostRequest.From"/> into
    /// <see cref="EngineHostRequest.To"/>, given <see cref="EngineHostRequest.Context"/> and
    /// <see cref="EngineHostRequest.Conversation"/>.
    /// </summary>
    internal const string Translate = "translate";

    /// <summary>
    /// Speaks <see cref="EngineHostRequest.Text"/> in <see cref="EngineHostRequest.Language"/> in
    /// <see cref="EngineHostRequest.Voice"/>; answered with the whole clip's <see cref="EngineHostAnswer.Samples"/> at its
    /// <see cref="EngineHostAnswer.SampleRate"/>.
    /// </summary>
    internal const string Synthesize = "synthesize";

    /// <summary>Stops the step <see cref="EngineHostRequest.Id"/> names; it is answered with <see cref="Causes.Abandoned"/> once it has stopped.</summary>
    internal const string Abandon = "abandon";

    /// <summary>The build a load's answer names for each model it loaded.</summary>
    internal static class Builds
    {
        /// <summary>The CUDA 12 build, computing on the graphics card.</summary>
        internal const string Card = "cuda12";

        /// <summary>A CPU build.</summary>
        internal const string Cpu = "cpu";
    }

    /// <summary>Why the host answered without a result. Causes only: an answer never quotes an utterance (R4).</summary>
    internal static class Causes
    {
        internal const string NoSpeech = "no-speech";
        internal const string LoadFailed = "load-failed";
        internal const string StepFailed = "step-failed";
        internal const string Abandoned = "abandoned";

        /// <summary>The translation request and the room its reply needs exceed the translation context.</summary>
        internal const string DoesNotFit = "does-not-fit";

        /// <summary>The translation's reply reached its length bound without ending.</summary>
        internal const string ReplyUnended = "reply-unended";
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal static string Line(EngineHostRequest request) => Marker + JsonSerializer.Serialize(request, Options);

    internal static string Line(EngineHostAnswer answer) => Marker + JsonSerializer.Serialize(answer, Options);

    internal static EngineHostRequest? ReadRequest(string line) => Read<EngineHostRequest>(line);

    /// <summary>
    /// The speed factor a synthesis request asks for: 1, the voice's own pace, when it names none; null, failing the step,
    /// when it is not a positive finite number, which the voice model cannot speak at.
    /// </summary>
    internal static float? SpeedOf(EngineHostRequest request) =>
        request.Speed switch
        {
            null => 1f,
            { } speed when float.IsFinite(speed) && speed > 0f => speed,
            _ => null,
        };

    internal static EngineHostAnswer? ReadAnswer(string line) => Read<EngineHostAnswer>(line);

    /// <summary>Mono samples as their little-endian 32-bit float bytes in base64.</summary>
    internal static string Samples(float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return Convert.ToBase64String(bytes);
    }

    internal static float[] Samples(string encoded)
    {
        var bytes = Convert.FromBase64String(encoded);
        if (bytes.Length % sizeof(float) != 0)
        {
            throw new FormatException("The samples are not whole 32-bit floats.");
        }

        var samples = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
        return samples;
    }

    private static T? Read<T>(string line)
        where T : class
    {
        var at = line.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(line.AsSpan(at + Marker.Length), Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// One request to the host: <see cref="EngineHostWire.Load"/> with the models' paths, each voice's by its name, and
/// <paramref name="RequireCard"/> when a card-allowed load skips loading CPU weights on a PC with no CUDA device,
/// <see cref="EngineHostWire.Recognize"/> with the language's stored name and the samples,
/// <see cref="EngineHostWire.Translate"/> with the text, the stored names of its two languages, the context and the
/// conversation in order, <see cref="EngineHostWire.Synthesize"/> with the text, the language's stored name, the voice's
/// name and the speed factor (<see cref="EngineHostWire.SpeedOf"/>), or <see cref="EngineHostWire.Abandon"/> naming an
/// earlier request's <paramref name="Id"/>.
/// </summary>
internal sealed record EngineHostRequest(
    long Id, string Op, string? RecognitionModel = null, string? Language = null, string? Samples = null,
    string? TranslationModel = null, string? Text = null, string? From = null, string? To = null, string? Context = null,
    IReadOnlyList<EngineHostTurn>? Conversation = null, string? VoiceModel = null, IReadOnlyDictionary<string, string>? Voices = null,
    string? Voice = null, float? Speed = null, bool? RequireCard = null);

/// <summary>
/// One utterance of the recent conversation: its direction (<see cref="Outgoing"/> or <see cref="Incoming"/>), its
/// recognized text, and its translated text if it has one.
/// </summary>
internal sealed record EngineHostTurn(string Direction, string RecognizedText, string? TranslatedText = null)
{
    internal const string Outgoing = "outgoing";
    internal const string Incoming = "incoming";
}

/// <summary>
/// The host's answer to request <paramref name="Id"/>: its text, or its clip's samples (<see cref="EngineHostWire.Samples(float[])"/>)
/// at their rate, or one of <see cref="EngineHostWire.Causes"/>; a load's success names, of
/// <see cref="EngineHostWire.Builds"/>, the build serving recognition and, when it loaded one, translation; and a load's
/// answer says whether the host, allowed the card, found a CUDA device to try.
/// </summary>
internal sealed record EngineHostAnswer(
    long Id, string? Text = null, string? Cause = null, string? Samples = null, int? SampleRate = null, string? RecognitionBuild = null,
    string? TranslationBuild = null, bool? CardFound = null);

using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using TranslationPortal.Directions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The voice model, Kokoro-82M v1.0 at full precision through ONNX Runtime's CPU build (P3, T1, Foundations Local
/// inference), loaded once with every stock voice's style vectors (N2). It speaks a phoneme string as one whole clip of
/// mono samples at <see cref="SampleRate"/> (S11), over as many passes as the string needs.
/// </summary>
internal sealed class HostVoice : IDisposable
{
    /// <summary>The model's output rate, in samples per second.</summary>
    internal const int SampleRate = 24_000;

    // A voice file holds one 256-float style vector per input length from 1 to 510 symbols.
    private const int StyleWidth = 256;
    private const int StyleRows = KokoroPhonemes.MaxPerPass;

    private static readonly string[] Inputs = ["input_ids", "style", "speed"];

    private readonly InferenceSession session;
    private readonly IReadOnlyDictionary<string, float[]> styles;

    private HostVoice(InferenceSession session, IReadOnlyDictionary<string, float[]> styles)
    {
        this.session = session;
        this.styles = styles;
    }

    /// <summary>Loads the model at <paramref name="model"/> and each voice's file, by its name; throws when any cannot be loaded.</summary>
    internal static HostVoice Load(string model, IReadOnlyDictionary<string, string> voices)
    {
        if (voices.Count == 0)
        {
            throw new ArgumentException("A voice model without voices cannot speak.", nameof(voices));
        }

        var styles = voices.ToDictionary(voice => voice.Key, voice => Styles(voice.Value));
        // The pinned app-local ONNX Runtime, with its telemetry off, by the speech detector's one rule.
        using var options = OnnxCpuRuntime.CreateSessionOptions();
        options.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2);
        var session = new InferenceSession(model, options);
        if (!Inputs.All(session.InputMetadata.ContainsKey) || !session.OutputMetadata.ContainsKey("waveform"))
        {
            session.Dispose();
            throw new InvalidDataException("The voice model does not take Kokoro's inputs.");
        }

        return new HostVoice(session, styles);
    }

    /// <summary>
    /// <paramref name="phonemes"/> spoken in <paramref name="voice"/>, every pass joined in order into one clip; null when
    /// the voice is not loaded, the string holds nothing to speak, or the computation was abandoned.
    /// </summary>
    internal float[]? Speak(string phonemes, string voice, CancellationToken abandon)
    {
        if (!styles.TryGetValue(voice, out var style) || KokoroPhonemes.Passes(phonemes) is not { Count: > 0 } passes)
        {
            return null;
        }

        List<float> clip = [];
        using var run = new RunOptions();
        using var stop = abandon.Register(() => run.Terminate = true);
        foreach (var pass in passes)
        {
            if (abandon.IsCancellationRequested)
            {
                return null;
            }

            OnnxCpuRuntime.SuppressTelemetry();
            long[] ids = [0, .. pass, 0];
            try
            {
                using var outputs = session.Run(
                [
                    NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, [1, ids.Length])),
                    NamedOnnxValue.CreateFromTensor(
                        "style", new DenseTensor<float>(style.AsMemory((pass.Length - 1) * StyleWidth, StyleWidth), [1, StyleWidth])),
                    NamedOnnxValue.CreateFromTensor("speed", new DenseTensor<float>(new[] { 1f }, [1])),
                ], ["waveform"], run);
                clip.AddRange(outputs[0].AsEnumerable<float>());
            }
            catch (OnnxRuntimeException) when (abandon.IsCancellationRequested)
            {
                // A terminated run stops between the model's operations.
                return null;
            }
        }

        return abandon.IsCancellationRequested ? null : [.. clip];
    }

    public void Dispose() => session.Dispose();

    private static float[] Styles(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length != StyleRows * StyleWidth * sizeof(float))
        {
            throw new InvalidDataException("A voice file is not one style vector per input length.");
        }

        var values = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return values;
    }
}

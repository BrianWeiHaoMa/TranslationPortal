using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;

namespace TranslationPortal.Directions;

internal sealed class SileroVad : IDisposable
{
    /// <summary>The rate its model takes, in samples per second, at which the app captures.</summary>
    public const int SampleRate = 16_000;
    public const int FrameLength = 512;
    private const int ContextLength = 64;
    private const int StateLength = 2 * 128;
    private const int ModelSize = 2_327_524;
    private static readonly string[] InputNames = ["input", "state", "sr"];
    private static readonly string[] OutputNames = ["output", "stateN"];
    private static readonly long[] Rate = [SampleRate];
    private static readonly byte[] ModelHash =
        Convert.FromHexString("1a153a22f4509e292a94e67d6f9b85e8deb25b4988682b7e174c65279d8788e3");
    private readonly float[] window = new float[ContextLength + FrameLength];
    private readonly float[] state = new float[StateLength];
    private readonly InferenceSession session;
    private bool speaking;

    /// <summary>How probable the model held speech in the frame last classified, from 0 to 1.</summary>
    public float Probability { get; private set; }

    public SileroVad()
    {
        var model = ReadModel();
        using var options = OnnxCpuRuntime.CreateSessionOptions();
        options.AppendExecutionProvider_CPU(1);
        session = new InferenceSession(model, options);
    }

    /// <summary>Whether <paramref name="frame"/> holds speech; the thresholds are Silero's own pair unless the caller has others.</summary>
    public bool Classify(float[] frame, float onset = 0.50f, float sustain = 0.35f)
    {
        if (Array.Exists(frame, static sample => !float.IsFinite(sample)))
        {
            throw new InvalidDataException("The microphone returned an invalid sample.");
        }

        frame.CopyTo(window, ContextLength);
        using var input = OrtValue.CreateTensorValueFromMemory<float>(window, [1, window.Length]);
        using var memory = OrtValue.CreateTensorValueFromMemory<float>(state, [2, 1, 128]);
        using var sampleRate = OrtValue.CreateTensorValueFromMemory<long>(Rate, []);
        using var options = new RunOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL };
        OnnxCpuRuntime.SuppressTelemetry();
        using var outputs = session.Run(options, InputNames, [input, memory, sampleRate], OutputNames);
        var probability = outputs.First().GetTensorDataAsSpan<float>();
        var nextState = outputs.Last().GetTensorDataAsSpan<float>();
        if (probability.Length != 1 || !float.IsFinite(probability[0]) || nextState.Length != state.Length)
        {
            throw new InvalidDataException("The speech detector returned an invalid result.");
        }

        nextState.CopyTo(state);
        frame.AsSpan(FrameLength - ContextLength).CopyTo(window);
        Probability = probability[0];
        speaking = Holds(speaking, Probability, onset, sustain);
        return speaking;
    }

    /// <summary>
    /// Whether what is <paramref name="under"/> way goes on, or begins, at this <paramref name="probability"/>. Silero uses a
    /// lower threshold once speech begins so scores near the onset threshold do not flicker.
    /// </summary>
    public static bool Holds(bool under, float probability, float onset, float sustain) =>
        probability >= (under ? sustain : onset);

    public void Reset()
    {
        Array.Clear(window);
        Array.Clear(state);
        speaking = false;
    }

    public void Dispose()
    {
        try
        {
            OnnxCpuRuntime.SuppressTelemetry();
        }
        finally
        {
            session.Dispose();
        }
    }

    internal static bool IsFailure(Exception error) => error is
        OnnxRuntimeException or IOException or UnauthorizedAccessException or InvalidDataException or
        BadImageFormatException or DllNotFoundException or EntryPointNotFoundException or TypeInitializationException;

    private static byte[] ReadModel()
    {
        const string mismatch = "The speech detector model does not match the shipped version.";
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SpeechDetector", "silero_vad.onnx"));
        if (file.Length != ModelSize)
        {
            throw new InvalidDataException(mismatch);
        }

        var model = new byte[ModelSize];
        file.ReadExactly(model);
        // A readable but damaged model could still run. Check the shipped artifact before interpreting it.
        if (!SHA256.HashData(model).AsSpan().SequenceEqual(ModelHash))
        {
            throw new InvalidDataException(mismatch);
        }

        return model;
    }
}

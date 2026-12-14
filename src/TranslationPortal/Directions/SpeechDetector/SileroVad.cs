using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

internal sealed class SileroVad : IDisposable
{
    public const int FrameLength = 512;
    private const int ContextLength = 64;
    private const int StateLength = 2 * 128;
    private const int ModelSize = 2_327_524;
    private static readonly string[] InputNames = ["input", "state", "sr"];
    private static readonly string[] OutputNames = ["output", "stateN"];
    private static readonly long[] SampleRate = [CapturedBlock.SampleRate];
    private static readonly byte[] ModelHash =
        Convert.FromHexString("1a153a22f4509e292a94e67d6f9b85e8deb25b4988682b7e174c65279d8788e3");
    private readonly float[] window = new float[ContextLength + FrameLength];
    private readonly float[] state = new float[StateLength];
    private readonly InferenceSession session;
    private bool speaking;

    public SileroVad()
    {
        var model = ReadModel();
        using var options = OnnxCpuRuntime.CreateSessionOptions();
        options.AppendExecutionProvider_CPU(1);
        session = new InferenceSession(model, options);
    }

    public bool Classify(float[] frame, SpeechThresholds thresholds)
    {
        if (Array.Exists(frame, static sample => !float.IsFinite(sample)))
        {
            throw new InvalidDataException("The microphone returned an invalid sample.");
        }

        frame.CopyTo(window, ContextLength);
        using var input = OrtValue.CreateTensorValueFromMemory<float>(window, [1, window.Length]);
        using var memory = OrtValue.CreateTensorValueFromMemory<float>(state, [2, 1, 128]);
        using var sampleRate = OrtValue.CreateTensorValueFromMemory<long>(SampleRate, []);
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
        // Silero uses a lower threshold once speech begins so scores near the onset threshold do not flicker.
        speaking = probability[0] >= (speaking ? thresholds.Sustain : thresholds.Onset);
        return speaking;
    }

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

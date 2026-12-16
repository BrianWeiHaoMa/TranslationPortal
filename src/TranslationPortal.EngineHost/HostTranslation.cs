using System.Runtime.InteropServices;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using TranslationPortal.Engines;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The translation model, Hy-MT2 or Hy-MT3 through the build of llama.cpp <see cref="HostBuilds"/> chose (P3, Foundations Local
/// inference), loaded once with one context of <see cref="ContextLength"/> tokens. A request is the whole prompt or nothing: one whose
/// prompt and reply allowance exceed the context fails, and the context is cleared before each, so nothing is ever
/// shifted out (Composition Engines). The reply is bounded and an abandon stops the model between its computations.
/// </summary>
public sealed class HostTranslation : IDisposable
{
    /// <summary>
    /// T1's translation context length until measured: a 2,000-unit context (P6) and 4,000 units of conversation (P7),
    /// all Japanese, beside a 10-second utterance, its instruction and <see cref="ReplyLimit"/>, with room for text the
    /// tokenizer splits finer than one token per unit.
    /// </summary>
    public const int ContextLength = 16_384;

    /// <summary>The longest reply in tokens, far beyond a 10-second utterance's translation; one that reaches it fails.</summary>
    internal const int ReplyLimit = 512;

    private readonly LLamaWeights weights;
    private readonly LLamaContext context;
    private readonly TranslationTurn turn;
    private readonly AbortCallback abortCallback;
    private volatile bool abandoned;

    private HostTranslation(LLamaWeights weights, LLamaContext context, TranslationTurn turn)
    {
        this.weights = weights;
        this.context = context;
        this.turn = turn;
        // Kept in a field so the delegate outlives every computation that may call it.
        abortCallback = _ => abandoned;
        NativeApi.llama_set_abort_callback(context.NativeHandle, Marshal.GetFunctionPointerForDelegate(abortCallback), IntPtr.Zero);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool AbortCallback(IntPtr data);

    /// <summary>
    /// Loads the model at <paramref name="path"/> with its context, on the card when the CUDA build serves; throws when it
    /// cannot, or when its metadata names no turn this build knows (<see cref="TranslationTurn.Of"/>).
    /// </summary>
    internal static HostTranslation Load(string path)
    {
        var threads = Math.Max(1, Environment.ProcessorCount / 2);
        var parameters = new ModelParams(path)
        {
            ContextSize = ContextLength,
            // Every layer onto the card when llama.cpp's CUDA build serves; a CPU build ignores it.
            GpuLayerCount = -1,
            Threads = threads,
            BatchThreads = threads,
        };
        var weights = LLamaWeights.LoadFromFile(parameters);
        try
        {
            var turn = TranslationTurn.Of(weights.Metadata) ?? throw new InvalidDataException("The translation model's chat template is not one this build knows.");
            return new HostTranslation(weights, weights.CreateContext(parameters), turn);
        }
        catch
        {
            weights.Dispose();
            throw;
        }
    }

    /// <summary>The translation of <paramref name="request"/>, or why there is none.</summary>
    internal EngineHostAnswer Translate(EngineHostRequest request, CancellationToken abandon)
    {
        var conversation = request.Conversation?.Select(turn => ((string?)turn.Direction, (string?)turn.RecognizedText, turn.TranslatedText)).ToList();
        if (TranslationPrompt.Text(request.Text, request.From, request.To, request.Context, conversation, turn) is not { } prompt)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        List<LLamaToken> tokens = [.. turn.Segments(prompt).SelectMany(segment => context.Tokenize(segment.Text, addBos: false, special: segment.Special))];
        if (tokens.Count + ReplyLimit > context.ContextSize)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.DoesNotFit);
        }

        abandoned = false;
        using var stop = abandon.Register(() => abandoned = true);
        context.NativeHandle.MemoryClear(true);
        var reply = Generate(tokens);
        return reply switch
        {
            _ when abandon.IsCancellationRequested => new(request.Id, Cause: EngineHostWire.Causes.Abandoned),
            null => new(request.Id, Cause: EngineHostWire.Causes.StepFailed),
            { Ended: false } => new(request.Id, Cause: EngineHostWire.Causes.ReplyUnended),
            // A reply of punctuation alone holds no words to speak.
            { Text: var text } => ReplyText.Plain(text, request.From) is var plain && plain.Any(char.IsLetterOrDigit)
                ? new(request.Id, Text: plain)
                : new(request.Id, Cause: EngineHostWire.Causes.StepFailed),
        };
    }

    public void Dispose()
    {
        context.Dispose();
        weights.Dispose();
    }

    /// <summary>The reply to <paramref name="prompt"/>, and whether it ended before the bound; null when a computation failed or was abandoned.</summary>
    private (string Text, bool Ended)? Generate(List<LLamaToken> prompt)
    {
        var batch = new LLamaBatch();
        var position = 0;
        var chunk = (int)context.BatchSize;
        for (var start = 0; start < prompt.Count; start += chunk)
        {
            var count = Math.Min(chunk, prompt.Count - start);
            batch.Clear();
            batch.AddRange(prompt.GetRange(start, count).ToArray(), position, LLamaSeqId.Zero, logitsLast: start + count == prompt.Count);
            position += count;
            if (abandoned || context.NativeHandle.Decode(batch) != DecodeResult.Ok)
            {
                return null;
            }
        }

        using var sampler = new DefaultSamplingPipeline
        {
            // Hy-MT2's published settings for its 1.8B and 7B models, with a fixed seed.
            Temperature = 0.7f,
            TopP = 0.6f,
            TopK = 20,
            RepeatPenalty = 1.05f,
            Seed = 0,
        };
        var decoder = new StreamingTokenDecoder(context);
        for (var generated = 0; generated < ReplyLimit; generated++)
        {
            var token = sampler.Sample(context.NativeHandle, batch.TokenCount - 1);
            if (token.IsEndOfGeneration(weights.Vocab))
            {
                return (decoder.Read(), true);
            }

            decoder.Add(token);
            batch.Clear();
            batch.Add(token, position++, LLamaSeqId.Zero, true);
            if (abandoned || context.NativeHandle.Decode(batch) != DecodeResult.Ok)
            {
                return null;
            }
        }

        return (decoder.Read(), false);
    }
}

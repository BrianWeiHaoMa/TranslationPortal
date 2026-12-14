using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace TranslationPortal.EngineHost;

/// <summary>
/// One pass's inputs to Kokoro-82M v1.0: the padded phoneme ids, the voice's style vector for that many symbols, and the
/// speed factor the utterance was stamped with, 1 being the voice's own pace (S11).
/// </summary>
public static class KokoroInputs
{
    public static IReadOnlyCollection<NamedOnnxValue> For(long[] ids, Memory<float> style, float speed) =>
    [
        NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, [1, ids.Length])),
        NamedOnnxValue.CreateFromTensor("style", new DenseTensor<float>(style, [1, style.Length])),
        NamedOnnxValue.CreateFromTensor("speed", new DenseTensor<float>(new[] { speed }, [1])),
    ];
}

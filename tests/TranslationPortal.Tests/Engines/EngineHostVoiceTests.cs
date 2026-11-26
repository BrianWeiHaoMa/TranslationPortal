using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's voice model (Composition Engines, the G5 entry, R8): loaded with the other models, by the real
/// host, over files that are not Kokoro's model.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostVoiceTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    public static TheoryData<string> NotKokoro => new()
    {
        "not a model",
        // A real ONNX model with other inputs: the speech detector's, which ONNX Runtime loads.
        "another model",
    };

    [Theory]
    [MemberData(nameof(NotKokoro))]
    public async Task A_voice_model_that_is_not_kokoros_fails_the_load_and_no_model_is_kept(string kind)
    {
        using var folder = new ScratchFolder();
        var model = folder.File("model.onnx");
        await File.WriteAllBytesAsync(model, kind == "not a model"
            ? Enumerable.Range(0, 4096).Select(i => (byte)(i * 31)).ToArray()
            : await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "SpeechDetector", "silero_vad.onnx")));
        var voice = folder.File("af_heart.bin");
        await File.WriteAllBytesAsync(voice, new byte[LocalVoices.FileSize]);
        using var host = new RealEngineHost();

        var loaded = await host.Answer(host.Send(new EngineHostRequest(
            0, EngineHostWire.Load, RecognitionModel: RealEngineHost.TestModel, VoiceModel: model,
            Voices: new Dictionary<string, string> { ["af_heart"] = voice })), Generous);
        var heard = await host.Answer(host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]), Generous);

        Assert.Equal(EngineHostWire.Causes.LoadFailed, loaded.Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, heard.Cause);
    }
}

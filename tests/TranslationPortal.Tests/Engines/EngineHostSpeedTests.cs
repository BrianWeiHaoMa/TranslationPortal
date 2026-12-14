using Microsoft.ML.OnnxRuntime.Tensors;
using TranslationPortal.EngineHost;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The voice speed on its way to Kokoro (S11, Composition Engines): each stop's factor crosses the host's wire, a request
/// naming none is spoken at the voice's own pace, one Kokoro cannot speak at fails the step, and the factor is the
/// model's <c>speed</c> input. Read without models; the real voice is checked by <see cref="RealEngineCheck"/>.
/// </summary>
public sealed class EngineHostSpeedTests
{
    [Theory]
    [InlineData(VoiceSpeed.Slowest, 0.8f)]
    [InlineData(VoiceSpeed.Slower, 0.9f)]
    [InlineData(VoiceSpeed.Normal, 1f)]
    [InlineData(VoiceSpeed.Faster, 1.15f)]
    [InlineData(VoiceSpeed.Fastest, 1.3f)]
    public void Each_stops_factor_crosses_the_wire_as_the_speed_the_host_speaks_at(VoiceSpeed speed, float factor)
    {
        var sent = LocalEngineHost.SynthesisRequest(7, "Hello.", Language.English, "af_heart", speed);

        var read = EngineHostWire.ReadRequest(EngineHostWire.Line(sent));

        Assert.NotNull(read);
        Assert.Equal((EngineHostWire.Synthesize, "en", "Hello.", "af_heart"), (read.Op, read.Language, read.Text, read.Voice));
        Assert.Equal(factor, EngineHostWire.SpeedOf(read));
    }

    [Fact]
    public void A_request_naming_no_speed_is_spoken_at_the_voices_own_pace()
    {
        var read = EngineHostWire.ReadRequest(EngineHostWire.Line(new EngineHostRequest(8, EngineHostWire.Synthesize, Language: "en", Text: "Hello.", Voice: "af_heart")));

        Assert.NotNull(read);
        Assert.Null(read.Speed);
        Assert.Equal(1f, EngineHostWire.SpeedOf(read));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void A_speed_kokoro_cannot_speak_at_fails_the_step(float speed) =>
        Assert.Null(EngineHostWire.SpeedOf(new EngineHostRequest(9, EngineHostWire.Synthesize, Speed: speed)));

    [Theory]
    [InlineData(0.8f)]
    [InlineData(1f)]
    [InlineData(1.3f)]
    public void The_factor_is_kokoros_speed_input_beside_the_phonemes_and_the_style(float speed)
    {
        long[] ids = [0, 50, 83, 0];
        var style = Enumerable.Range(0, 256).Select(i => i / 256f).ToArray();

        var inputs = KokoroInputs.For(ids, style, speed).ToDictionary(input => input.Name);

        Assert.Equal(["input_ids", "style", "speed"], inputs.Keys);
        var given = Assert.IsType<DenseTensor<float>>(inputs["speed"].Value);
        Assert.Equal([1], given.Dimensions.ToArray());
        Assert.Equal([speed], given.ToArray());
        Assert.Equal(ids, ((DenseTensor<long>)inputs["input_ids"].Value).ToArray());
        Assert.Equal([1, 256], ((DenseTensor<float>)inputs["style"].Value).Dimensions.ToArray());
    }
}

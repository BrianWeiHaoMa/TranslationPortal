using System.Net;
using System.Text.Json;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>Gemini's speech steps over scripted HTTP answers at the transport, with the replies and waves they carry.</summary>
internal static class ScriptedGeminiReplies
{
    internal static string TextReply(string text, string status = "completed") =>
        JsonSerializer.Serialize(new
        {
            status,
            steps = new[] { new { type = "model_output", content = new[] { new { type = "text", text } } } },
        });

    internal static string AudioReply(byte[] wave, string status = "completed", string mime = "audio/wav") =>
        JsonSerializer.Serialize(new
        {
            status,
            steps = new[] { new { type = "model_output", content = new[] { new { type = "audio", mime_type = mime, data = wave } } } },
        });

    internal static HttpResponseMessage Reply(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    internal static GeminiSpeech SpeechWith(string body, Action<JsonElement>? inspect = null) =>
        ThroughTransport(async (request, cancel) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/interactions", request.RequestUri!.AbsoluteUri);
            Assert.Equal("application/json", request.Content!.Headers.ContentType?.MediaType);
            using var json = JsonDocument.Parse(await request.Content.ReadAsByteArrayAsync(cancel));
            Assert.False(json.RootElement.GetProperty("store").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("previous_interaction_id", out _));
            inspect?.Invoke(json.RootElement);
            return Reply(body);
        });

    internal static GeminiSpeech ThroughTransport(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply, TimeProvider? time = null) =>
        new(async (method, resource, content, cancel) =>
        {
            using var request = CloudTransport.CreateRequest(GeminiProvider.Keys, method, resource, "synthetic-key");
            request.Content = content();
            return await CloudTransport.SendAsync(GeminiProvider.Keys, request, cancel, reply);
        }, time);

    internal static GeminiSpeech AProviderThatMustNotBeCalled() =>
        new((_, _, _, _) => throw new Xunit.Sdk.XunitException("Unexpected provider request."));

    internal static void AssertTurn(JsonElement turn, string direction, string recognized, string? translated)
    {
        Assert.Equal(direction, turn.GetProperty("direction").GetString());
        Assert.Equal(recognized, turn.GetProperty("recognized_text").GetString());
        Assert.Equal(translated, turn.GetProperty("translated_text").GetString());
    }

    internal static byte[] Wave(int sampleRate, short[] samples, bool ancillaryChunk = false, short channels = 1)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write("RIFF"u8);
        writer.Write(36 + (ancillaryChunk ? 10 : 0) + 2 * samples.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        if (ancillaryChunk)
        {
            writer.Write("JUNK"u8);
            writer.Write(1);
            writer.Write((short)0);
        }

        writer.Write("data"u8);
        writer.Write(samples.Length * 2);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        return bytes.ToArray();
    }
}

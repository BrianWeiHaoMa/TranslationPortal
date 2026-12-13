using System.Net;
using System.Security.Cryptography;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Small model files, their manifest, and the replies to their addresses at Engines' network edge, for offline download
/// checks. A body can be held in its middle, then failed or released. A request with an open-ended byte <c>Range</c> is
/// answered <c>206 Partial Content</c> from that offset, unless the source ignores ranges; the free space the store is
/// told is the source's too, unknown until a check sets it.
/// </summary>
internal sealed class ScriptedModelSource
{
    private readonly object gate = new();
    private readonly Dictionary<string, byte[]> files = [];
    private readonly Dictionary<string, Func<HttpResponseMessage>> replies = [];
    private readonly Dictionary<string, BodyHold> holds = [];
    private readonly List<SentRequest> requests = [];
    private long? freeBytes;
    private bool ignoresRange;

    public ScriptedModelSource(int revision, params (string Name, int Size)[] entries)
    {
        var random = new Random(revision);
        var manifest = new List<LocalModelFile>();
        foreach (var (name, size) in entries)
        {
            var bytes = new byte[size];
            random.NextBytes(bytes);
            files[name] = bytes;
            manifest.Add(new(name, Address(name), size, Convert.ToHexStringLower(SHA256.HashData(bytes))));
        }

        Manifest = new LocalModelManifest(manifest);
    }

    /// <summary>Files holding the bytes a check gives, such as real model files for the real engine host.</summary>
    public ScriptedModelSource(params (string Name, byte[] Bytes)[] entries)
    {
        var manifest = new List<LocalModelFile>();
        foreach (var (name, bytes) in entries)
        {
            files[name] = bytes;
            manifest.Add(new(name, Address(name), bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))));
        }

        Manifest = new LocalModelManifest(manifest);
    }

    /// <summary>Three files; the second is long enough to report progress in its middle. Each revision has other bytes.</summary>
    public static ScriptedModelSource ThreeFiles(int revision = 0) =>
        new(revision, ("recognition.bin", 40_000), ("translation.gguf", 2_621_440), ("voice.onnx", 30_000));

    public LocalModelManifest Manifest { get; }

    public IReadOnlyList<string> Names => [.. Manifest.Files.Select(file => file.Name)];

    public IReadOnlyList<SentRequest> Requests
    {
        get
        {
            lock (gate)
            {
                return [.. requests];
            }
        }
    }

    /// <summary>The bytes free on the models' drive as the store reads them; null, unknown, by default.</summary>
    public long? FreeBytes
    {
        get
        {
            lock (gate)
            {
                return freeBytes;
            }
        }

        set
        {
            lock (gate)
            {
                freeBytes = value;
            }
        }
    }

    /// <summary>Whether a ranged request is answered <c>200 OK</c> with the whole file, as a server ignoring ranges does.</summary>
    public bool IgnoresRange
    {
        get
        {
            lock (gate)
            {
                return ignoresRange;
            }
        }

        set
        {
            lock (gate)
            {
                ignoresRange = value;
            }
        }
    }

    /// <summary>What the store reads as the free space on the drive holding <c>models</c>.</summary>
    public Func<string, long?> FreeSpace => _ => FreeBytes;

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Send => (request, _) =>
    {
        var name = Uri.UnescapeDataString(request.RequestUri!.Segments[^1]);
        lock (gate)
        {
            var range = request.Headers.Range?.ToString();
            requests.Add(new(request.Method, request.RequestUri, request.Content is not null, [.. request.Headers.Select(h => h.Key)], range));
            if (replies.Remove(name, out var reply))
            {
                return Task.FromResult(reply());
            }

            holds.Remove(name, out var hold);
            var bytes = files[name];
            var from = !ignoresRange && request.Headers.Range is { Unit: "bytes", Ranges.Count: 1 } range0 &&
                range0.Ranges.Single() is { From: { } start, To: null } ? start : 0;
            if (from > 0 && from < bytes.Length)
            {
                return Task.FromResult(Partial(bytes, from, new StreamContent(new HeldBody(bytes, hold, (int)from))));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HeldBody(bytes, hold, 0)) });
        }
    };

    /// <summary>A <c>206 Partial Content</c> answer carrying <paramref name="content"/> as <paramref name="bytes"/> from <paramref name="from"/>.</summary>
    public static HttpResponseMessage Partial(byte[] bytes, long from, HttpContent content)
    {
        content.Headers.ContentRange = new(from, bytes.Length - 1, bytes.Length);
        return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
    }

    public byte[] Bytes(string name) => files[name];

    /// <summary>The name the store keeps <paramref name="name"/> under once it is verified.</summary>
    public string StoredName(string name) => Manifest.Files.Single(file => file.Name == name).StoredName;

    /// <summary>Where the store keeps <paramref name="name"/> under <paramref name="dataFolder"/> once it is verified.</summary>
    public string Stored(string dataFolder, string name) => Path.Combine(dataFolder, "models", StoredName(name));

    public static Uri Address(string name) => new($"https://huggingface.co/example/models/resolve/{new string('0', 40)}/{name}");

    /// <summary>The next request for <paramref name="name"/> is answered with <paramref name="reply"/>.</summary>
    public void Answer(string name, Func<HttpResponseMessage> reply)
    {
        lock (gate)
        {
            replies[name] = reply;
        }
    }

    /// <summary>The next request for <paramref name="name"/> is answered OK with <paramref name="body"/>.</summary>
    public void Serve(string name, byte[] body) => Answer(name, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });

    /// <summary>The next body of <paramref name="name"/> stops after half its bytes until the hold is failed or released.</summary>
    public BodyHold HoldInBody(string name)
    {
        var hold = new BodyHold(files[name].Length / 2);
        lock (gate)
        {
            holds[name] = hold;
        }

        return hold;
    }

    /// <summary>One request as it reached the source; <paramref name="Range"/> as its header reads, such as <c>bytes=100-</c>.</summary>
    public sealed record SentRequest(HttpMethod Method, Uri Address, bool HasContent, IReadOnlyList<string> Headers, string? Range);

    public sealed class BodyHold(int at)
    {
        private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int At { get; } = at;

        /// <summary>Completes once the reader has every byte before the hold and asks for more; fails past the limit for an event that must come.</summary>
        public Task Reached => reached.Task.WaitAsync(EventWait.Limit);

        /// <summary>The source stops: the next read fails as a dropped connection does.</summary>
        public void Fail() => ended.TrySetResult(false);

        /// <summary>The rest of the body arrives.</summary>
        public void Release() => ended.TrySetResult(true);

        internal async Task WaitAsync(CancellationToken cancel)
        {
            reached.TrySetResult();
            if (!await ended.Task.WaitAsync(cancel).ConfigureAwait(false))
            {
                throw new IOException("The scripted source stopped in the middle of the body.");
            }
        }
    }

    private sealed class HeldBody(byte[] bytes, BodyHold? hold, int from) : Stream
    {
        private int position = from;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (hold is not null && position >= hold.At)
            {
                await hold.WaitAsync(cancellationToken).ConfigureAwait(false);
                hold = null;
            }

            var end = hold is null ? bytes.Length : hold.At;
            var count = Math.Min(buffer.Length, end - position);
            bytes.AsMemory(position, count).CopyTo(buffer);
            position += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, default).GetAwaiter().GetResult();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ScriptedGeminiReplies;

namespace TranslationPortal.Tests.Engines;

public sealed partial class GeminiSpeechTests
{
    private const string StalledSuccessHead =
        "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 4000\r\n\r\n{\"status\":\"comp";
    private const int StalledPartialBytes = 15;

    [Fact]
    public async Task StalledSuccessReplyAfterHeadersEndsAsUnreachableAtEveryStep()
    {
        var time = new StandInTimeProvider();
        var peerClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = StallingLoopbackServer.Start(async (stream, index, stop) =>
        {
            if (index <= 3)
            {
                await stream.WriteAsync(Encoding.ASCII.GetBytes(StalledSuccessHead), stop);
                await WaitForPeerCloseAsync(stream, peerClosed, stop);
                return;
            }

            var body = Encoding.UTF8.GetBytes(TextReply("Recovered."));
            var reply = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(reply), stop);
            await stream.WriteAsync(body, stop);
        });
        using var harness = new LoopbackSpeechHarness(server.Address, time);

        async Task<StepFailure?> RunStalled<T>(Func<Task<StepResult<T>>> start)
        {
            peerClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            harness.ResetStepSignals();
            var step = start();
            var bodyToken = await harness.BodyReadStalled.WaitAsync(EventWait.Limit);
            time.Advance(CloudTransport.StepTimeout - TimeSpan.FromSeconds(1));
            Assert.False(bodyToken.IsCancellationRequested);
            Assert.False(step.IsCompleted);
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.True(bodyToken.IsCancellationRequested);
            var result = await step.WaitAsync(EventWait.Limit);
            Assert.True(await peerClosed.Task.WaitAsync(EventWait.Limit));
            return result.Failure;
        }

        StepFailure?[] failures =
        [
            await RunStalled(() => harness.Speech.Recognize([0.2f], Language.English, default)),
            await RunStalled(() => harness.Speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default)),
            await RunStalled(() => harness.Speech.Synthesize("Synthetic utterance", Language.English, "Kore", default)),
        ];

        Assert.Equal(3, harness.Sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(FailureCause.ProviderUnreachable, failure?.Cause);
            Assert.Equal("Gemini could not be reached.", failure!.Sentence);
        });

        var recovered = await harness.Speech.Translate("Next utterance", Language.English, Language.Japanese, "", [], default).WaitAsync(EventWait.Limit);
        Assert.Equal(4, harness.Sends);
        Assert.Equal("Recovered.", recovered.Value);
    }

    [Fact]
    public async Task HeadersAndStalledBodyShareOneHundredSecondStepBound()
    {
        var time = new StandInTimeProvider();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseHeaders = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peerClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = StallingLoopbackServer.Start(async (stream, _, stop) =>
        {
            accepted.TrySetResult();
            await releaseHeaders.Task.WaitAsync(stop);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(StalledSuccessHead), stop);
            await WaitForPeerCloseAsync(stream, peerClosed, stop);
        });
        using var harness = new LoopbackSpeechHarness(server.Address, time);

        var step = harness.Speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default);
        await accepted.Task.WaitAsync(EventWait.Limit);
        var sendToken = await harness.SendStarted.WaitAsync(EventWait.Limit);
        time.Advance(TimeSpan.FromSeconds(60));
        Assert.False(sendToken.IsCancellationRequested);
        Assert.False(step.IsCompleted);
        releaseHeaders.SetResult();
        var bodyToken = await harness.BodyReadStalled.WaitAsync(EventWait.Limit);
        time.Advance(TimeSpan.FromSeconds(39));
        Assert.False(bodyToken.IsCancellationRequested);
        Assert.False(step.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(bodyToken.IsCancellationRequested);

        var result = await step.WaitAsync(EventWait.Limit);
        Assert.True(await peerClosed.Task.WaitAsync(EventWait.Limit));
        Assert.Equal(1, harness.Sends);
        Assert.Equal(FailureCause.ProviderUnreachable, result.Failure?.Cause);
        Assert.Equal("Gemini could not be reached.", result.Failure!.Sentence);
    }

    [Fact]
    public async Task StalledHeadersEndAsUnreachableWhenTheStepBoundElapses()
    {
        var time = new StandInTimeProvider();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peerClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = StallingLoopbackServer.Start(async (stream, _, stop) =>
        {
            accepted.TrySetResult();
            await WaitForPeerCloseAsync(stream, peerClosed, stop);
        });
        using var harness = new LoopbackSpeechHarness(server.Address, time);

        var step = harness.Speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default);
        await accepted.Task.WaitAsync(EventWait.Limit);
        var sendToken = await harness.SendStarted.WaitAsync(EventWait.Limit);
        time.Advance(CloudTransport.StepTimeout - TimeSpan.FromSeconds(1));
        Assert.False(sendToken.IsCancellationRequested);
        Assert.False(step.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(sendToken.IsCancellationRequested);

        var result = await step.WaitAsync(EventWait.Limit);
        Assert.True(await peerClosed.Task.WaitAsync(EventWait.Limit));
        Assert.Equal(1, harness.Sends);
        Assert.Equal(FailureCause.ProviderUnreachable, result.Failure?.Cause);
        Assert.Equal("Gemini could not be reached.", result.Failure!.Sentence);
    }

    [Theory]
    [InlineData("429 Too Many Requests", "", true, "Gemini's rate limit or daily quota was reached. Wait a minute, wait for the next day's allowance, or check limits in Google AI Studio.")]
    [InlineData("429 Too Many Requests", "Retry-After: 30\r\n", true, "Gemini's rate limit was reached. Wait a minute, or check limits in Google AI Studio.")]
    [InlineData("403 Forbidden", "", true, "This Gemini key's Google project does not have access to Gemini. Check the project in Google AI Studio.")]
    [InlineData("400 Bad Request", "", true, "Gemini could not return a complete, speakable translation.")]
    [InlineData("401 Unauthorized", "", true, "Gemini could not return a complete, speakable translation.")]
    [InlineData("503 Service Unavailable", "", false, "Gemini's service did not answer properly.")]
    [InlineData("402 Payment Required", "", false, "Google asked for payment for this Gemini key. Check billing and credit in Google AI Studio.")]
    [InlineData("404 Not Found", "", false, "Gemini no longer serves a model this version of TranslationPortal uses. Update TranslationPortal.")]
    public async Task StalledErrorBodyAfterHeadersKeepsItsStatusCauseWithoutRetry(
        string statusLine, string extraHeaders, bool readsBody, string sentence)
    {
        var time = new StandInTimeProvider();
        var peerClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = StallingLoopbackServer.Start(async (stream, _, stop) =>
        {
            var head = $"HTTP/1.1 {statusLine}\r\n{extraHeaders}Content-Type: application/json\r\nContent-Length: 4000\r\n\r\n{{\"error\":{{\"code\":";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), stop);
            await WaitForPeerCloseAsync(stream, peerClosed, stop);
        });
        using var harness = new LoopbackSpeechHarness(server.Address, time);

        var step = harness.Speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default);
        if (readsBody)
        {
            var bodyToken = await harness.BodyReadStalled.WaitAsync(EventWait.Limit);
            time.Advance(CloudTransport.StepTimeout - TimeSpan.FromSeconds(1));
            Assert.False(bodyToken.IsCancellationRequested);
            Assert.False(step.IsCompleted);
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.True(bodyToken.IsCancellationRequested);
        }

        var result = await step.WaitAsync(EventWait.Limit);
        Assert.True(await peerClosed.Task.WaitAsync(EventWait.Limit));
        Assert.Equal(1, harness.Sends);
        Assert.Equal(new StepFailure(FailureCause.EngineError, sentence), result.Failure);
    }

    [Theory]
    [InlineData("200 OK")]
    [InlineData("429 Too Many Requests")]
    [InlineData("403 Forbidden")]
    public async Task CallerCancelActsImmediatelyWhenAReplyStallsAfterHeaders(string statusLine)
    {
        var time = new StandInTimeProvider();
        using var abandon = new CancellationTokenSource();
        var peerClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = StallingLoopbackServer.Start(async (stream, _, stop) =>
        {
            var head = $"HTTP/1.1 {statusLine}\r\nContent-Type: application/json\r\nContent-Length: 4000\r\n\r\n{{\"status\":\"comp";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), stop);
            await WaitForPeerCloseAsync(stream, peerClosed, stop);
        });
        using var harness = new LoopbackSpeechHarness(server.Address, time);

        var step = harness.Speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], abandon.Token);
        var bodyToken = await harness.BodyReadStalled.WaitAsync(EventWait.Limit);
        Assert.False(bodyToken.IsCancellationRequested);
        abandon.Cancel();
        Assert.True(bodyToken.IsCancellationRequested);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => step.WaitAsync(EventWait.Limit));
        Assert.True(await peerClosed.Task.WaitAsync(EventWait.Limit));
        Assert.Equal(1, harness.Sends);
    }

    private static async Task WaitForPeerCloseAsync(NetworkStream stream, TaskCompletionSource<bool> peerClosed, CancellationToken stop)
    {
        try
        {
            peerClosed.TrySetResult(await stream.ReadAsync(new byte[1], stop) == 0);
        }
        catch (IOException) when (!stop.IsCancellationRequested)
        {
            peerClosed.TrySetResult(true);
        }
    }

    private sealed class LoopbackSpeechHarness : IDisposable
    {
        private readonly HttpClient http = new(new SocketsHttpHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        private TaskCompletionSource<CancellationToken> sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource<CancellationToken> bodyReadStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public LoopbackSpeechHarness(string address, TimeProvider time)
        {
            Speech = ThroughTransport(async (request, cancel) =>
            {
                Sends++;
                sendStarted.TrySetResult(cancel);
                using var local = new HttpRequestMessage(request.Method, address) { Content = new ByteArrayContent([]) };
                var response = await http.SendAsync(local, CloudTransport.ResponseCompletion, cancel);
                response.Content = new ObservingContent(response.Content, bodyReadStalled);
                return response;
            }, time);
        }

        public GeminiSpeech Speech { get; }
        public int Sends { get; private set; }
        public Task<CancellationToken> SendStarted => sendStarted.Task;
        public Task<CancellationToken> BodyReadStalled => bodyReadStalled.Task;

        public void ResetStepSignals()
        {
            sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            bodyReadStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void Dispose() => http.Dispose();
    }

    private sealed class ObservingContent : HttpContent
    {
        private readonly HttpContent inner;
        private readonly TaskCompletionSource<CancellationToken> stalledRead;

        public ObservingContent(HttpContent inner, TaskCompletionSource<CancellationToken> stalledRead)
        {
            this.inner = inner;
            this.stalledRead = stalledRead;
            foreach (var header in inner.Headers)
            {
                Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken) =>
            new ObservingStream(await inner.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), stalledRead);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            inner.CopyToAsync(stream, context);

        protected override bool TryComputeLength(out long length)
        {
            length = inner.Headers.ContentLength ?? 0;
            return inner.Headers.ContentLength.HasValue;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class ObservingStream(Stream inner, TaskCompletionSource<CancellationToken> stalledRead) : Stream
    {
        private int totalRead;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var pending = inner.ReadAsync(buffer, cancellationToken);
            if (totalRead >= StalledPartialBytes)
            {
                stalledRead.TrySetResult(cancellationToken);
            }

            var read = await pending.ConfigureAwait(false);
            totalRead += read;
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class StallingLoopbackServer : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        private readonly ConcurrentBag<Task> clients = [];
        private readonly Task acceptLoop;

        private StallingLoopbackServer(Func<NetworkStream, int, CancellationToken, Task> handle)
        {
            listener.Start();
            Address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            acceptLoop = Task.Run(async () =>
            {
                var index = 0;
                while (!stop.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(stop.Token);
                    var current = ++index;
                    clients.Add(Task.Run(async () =>
                    {
                        using (client)
                        {
                            var stream = client.GetStream();
                            await ReadRequestHeadersAsync(stream, stop.Token);
                            await handle(stream, current, stop.Token);
                        }
                    }));
                }
            });
        }

        public string Address { get; }

        public static StallingLoopbackServer Start(Func<NetworkStream, int, CancellationToken, Task> handle) => new(handle);

        private static async Task ReadRequestHeadersAsync(NetworkStream stream, CancellationToken cancel)
        {
            var buffer = new byte[4096];
            var total = 0;
            while (total < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(total), cancel);
                if (read == 0)
                {
                    return;
                }

                total += read;
                if (buffer.AsSpan(0, total).IndexOf("\r\n\r\n"u8) >= 0)
                {
                    return;
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            stop.Cancel();
            try
            {
                await acceptLoop;
            }
            catch (Exception error) when (error is OperationCanceledException or SocketException or InvalidOperationException)
            {
            }
            finally
            {
                listener.Stop();
                foreach (var client in clients)
                {
                    try
                    {
                        await client;
                    }
                    catch (Exception error) when (error is OperationCanceledException or SocketException or IOException)
                    {
                    }
                }

                stop.Dispose();
                listener.Dispose();
            }
        }
    }

    private sealed class StandInTimeProvider : TimeProvider
    {
        private readonly Lock gate = new();
        private readonly List<PendingTimer> timers = [];
        private TimeSpan elapsed;

        public override long GetTimestamp() => elapsed.Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new PendingTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<PendingTimer> due;
            lock (gate)
            {
                elapsed += delta;
                due = [.. timers.Where(timer => timer.DueAt <= elapsed).OrderBy(timer => timer.DueAt)];
                foreach (var timer in due)
                {
                    timers.Remove(timer);
                }
            }

            foreach (var timer in due)
            {
                timer.Fire();
            }
        }

        private sealed class PendingTimer(StandInTimeProvider owner, TimerCallback callback, object? state) : ITimer
        {
            private bool disposed;
            public TimeSpan DueAt { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                var fireNow = false;
                lock (owner.gate)
                {
                    if (disposed)
                    {
                        return false;
                    }

                    owner.timers.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan)
                    {
                        return true;
                    }

                    if (dueTime <= TimeSpan.Zero)
                    {
                        fireNow = true;
                    }
                    else
                    {
                        DueAt = owner.elapsed + dueTime;
                        owner.timers.Add(this);
                    }
                }

                if (fireNow)
                {
                    Fire();
                }

                return true;
            }

            public void Fire()
            {
                lock (owner.gate)
                {
                    if (disposed)
                    {
                        return;
                    }
                }

                callback(state);
            }

            public void Dispose()
            {
                lock (owner.gate)
                {
                    disposed = true;
                    owner.timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}

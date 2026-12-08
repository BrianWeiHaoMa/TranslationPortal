using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The DevTools protocol over a browser's own pipe pair (<c>--remote-debugging-pipe</c>), which opens no port: each
/// message is JSON ended by a zero byte. A command is answered by its id; a session's events are kept, in order, for
/// whoever listens to that session, and dropped otherwise. Its own two threads do the reading and the writing, so
/// nothing a browser does or stops doing holds a caller past its limit.
/// </summary>
internal sealed class DevToolsPipe : IDisposable
{
    private readonly Stream toBrowser;
    private readonly Stream fromBrowser;
    private readonly BlockingCollection<byte[]> commands = [];
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode>> answers = new();
    private readonly ConcurrentDictionary<string, BlockingCollection<JsonNode>> listeners = new();
    private int lastId;
    private volatile bool ended;

    public DevToolsPipe(Stream toBrowser, Stream fromBrowser)
    {
        this.toBrowser = toBrowser;
        this.fromBrowser = fromBrowser;
        new Thread(Read) { IsBackground = true, Name = "DevTools pipe, read" }.Start();
        new Thread(Write) { IsBackground = true, Name = "DevTools pipe, write" }.Start();
    }

    /// <summary>Whether the browser closed its end, as when it ends, a write to it failed, or it sent what is no message.</summary>
    public bool Ended => ended;

    /// <summary>
    /// Sends a command, to the browser or to <paramref name="session"/>, and gives back its result. Throws
    /// <see cref="TimeoutException"/> with no answer within <paramref name="limit"/>, <see cref="IOException"/> once
    /// the pipe has ended, and <see cref="InvalidOperationException"/> with the browser's words when it refuses.
    /// </summary>
    public JsonNode Call(string method, JsonObject? parameters, string? session, TimeSpan limit)
    {
        var id = Interlocked.Increment(ref lastId);
        var answer = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        answers[id] = answer;
        try
        {
            var message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters ?? [] };
            if (session is not null)
            {
                message["sessionId"] = session;
            }

            if (Send(Encoding.UTF8.GetBytes(message.ToJsonString() + '\0')))
            {
                Task.WaitAny([answer.Task], limit > TimeSpan.Zero ? limit : TimeSpan.Zero);
            }

            if (!answer.Task.IsCompletedSuccessfully)
            {
                // An answer is faulted, and a command not taken, only by the pipe's end.
                if (ended)
                {
                    throw new IOException($"Headless Edge ended before answering {method}.");
                }

                throw new TimeoutException($"Headless Edge did not answer {method}.");
            }

            var reply = answer.Task.Result;
            return reply["error"] is { } error
                ? throw new InvalidOperationException($"Headless Edge refused {method}: {error["message"]}")
                : reply["result"]!;
        }
        finally
        {
            answers.TryRemove(id, out _);
        }
    }

    /// <summary>Keeps <paramref name="session"/>'s events from now until <see cref="StopListening"/>.</summary>
    public BlockingCollection<JsonNode> Listen(string session)
    {
        var events = listeners.GetOrAdd(session, _ => []);
        if (ended)
        {
            events.CompleteAdding();
        }

        return events;
    }

    public void StopListening(string session) => listeners.TryRemove(session, out _);

    public void Dispose()
    {
        End();
        toBrowser.Dispose();
        fromBrowser.Dispose();
    }

    // The command joins those the writing thread sends, unless the pipe has ended.
    private bool Send(byte[] command)
    {
        try
        {
            commands.Add(command);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private void Read()
    {
        var message = new MemoryStream();
        var buffer = new byte[64 * 1024];
        try
        {
            while (fromBrowser.Read(buffer) is > 0 and var read)
            {
                var start = 0;
                for (var i = 0; i < read; i++)
                {
                    if (buffer[i] != 0)
                    {
                        continue;
                    }

                    message.Write(buffer, start, i - start);
                    Deliver(JsonNode.Parse(message.GetBuffer().AsSpan(0, (int)message.Length))!);
                    message.SetLength(0);
                    start = i + 1;
                }

                message.Write(buffer, start, read - start);
            }
        }
        catch (Exception)
        {
            // The pipe closing under the read is the browser ending. Anything else is a message that was none: left
            // uncaught on this thread it would end the test process, so it ends this browser's pipe instead.
        }

        End();
    }

    // One command at a time, off the callers' threads: a browser that has stopped reading holds only this thread.
    private void Write()
    {
        try
        {
            foreach (var command in commands.GetConsumingEnumerable())
            {
                toBrowser.Write(command);
                toBrowser.Flush();
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // The pipe closing under the write is the browser ending.
        }

        End();
    }

    private void Deliver(JsonNode message)
    {
        if (message["id"] is { } id)
        {
            if (answers.TryGetValue((int)id, out var answer))
            {
                answer.TrySetResult(message);
            }
        }
        else if (message["sessionId"] is { } session && listeners.TryGetValue((string)session!, out var events))
        {
            try
            {
                events.Add(message);
            }
            catch (InvalidOperationException)
            {
                // A failed write ended the pipe and closed the listeners while this thread still delivered.
            }
        }
    }

    // Everyone waiting is told: an answer never comes, and a listener's wait returns at once with nothing.
    private void End()
    {
        ended = true;
        commands.CompleteAdding();
        foreach (var answer in answers.Values)
        {
            answer.TrySetException(new IOException("Headless Edge ended before answering."));
        }

        foreach (var events in listeners.Values)
        {
            events.CompleteAdding();
        }
    }
}

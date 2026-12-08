using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The paths of <see cref="DevToolsPipe"/> a healthy browser never takes, over real pipes with this check as the
/// browser: every page check's bounded end rests on them.
/// </summary>
public sealed class DevToolsPipeTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

    [Fact]
    public async Task A_command_is_answered_by_its_id_and_a_session_event_reaches_its_listener()
    {
        using var browser = new StandInBrowser();
        var events = browser.Pipe.Listen("session-1");

        var calling = Task.Run(() => browser.Pipe.Call("Page.navigate", new JsonObject { ["url"] = "about:blank" }, "session-1", EventWait.Limit));
        var command = browser.ReadCommand();
        browser.Send(new JsonObject { ["method"] = "Page.loadEventFired", ["sessionId"] = "session-2", ["params"] = new JsonObject() });
        browser.Send(new JsonObject { ["method"] = "Page.loadEventFired", ["sessionId"] = "session-1", ["params"] = new JsonObject() });
        browser.Send(new JsonObject { ["id"] = command["id"]!.GetValue<int>(), ["result"] = new JsonObject { ["frameId"] = "frame-1" } });

        Assert.Equal("Page.navigate", (string?)command["method"]);
        Assert.Equal("session-1", (string?)command["sessionId"]);
        Assert.Equal("about:blank", (string?)command["params"]!["url"]);
        Assert.Equal("frame-1", (string?)(await calling.WaitAsync(EventWait.Limit))["frameId"]);
        Assert.True(events.TryTake(out var delivered, EventWait.Limit));
        Assert.Equal("Page.loadEventFired", (string?)delivered["method"]);
        Assert.False(events.TryTake(out _));
    }

    [Fact]
    public async Task A_refused_command_fails_with_the_browsers_words()
    {
        using var browser = new StandInBrowser();

        var calling = Task.Run(() => Record.Exception(() => browser.Pipe.Call("Target.createTarget", null, null, EventWait.Limit)));
        browser.Send(new JsonObject { ["id"] = browser.ReadCommand()["id"]!.GetValue<int>(), ["error"] = new JsonObject { ["message"] = "No such context" } });

        var refusal = Assert.IsType<InvalidOperationException>(await calling.WaitAsync(EventWait.Limit));
        Assert.Contains("No such context", refusal.Message, StringComparison.Ordinal);
        Assert.False(browser.Pipe.Ended);
    }

    [Fact]
    public async Task A_browser_that_stops_reading_fails_each_command_within_its_limit()
    {
        using var browser = new StandInBrowser();
        // More than a pipe holds unread: the write of it cannot finish while nobody reads.
        var large = new JsonObject { ["expression"] = new string('x', 1024 * 1024) };

        var first = Task.Run(() => Record.Exception(() => browser.Pipe.Call("Runtime.evaluate", large, null, Short)));
        var second = Task.Run(() => Record.Exception(() => browser.Pipe.Call("Target.getTargets", null, null, Short)));

        // Times out if a command waits on a browser that has stopped reading.
        var failures = await Task.WhenAll(first, second).WaitAsync(EventWait.Limit);
        Assert.All(failures, failure => Assert.IsType<TimeoutException>(failure));
    }

    [Fact]
    public async Task A_message_that_is_not_json_ends_the_pipe_for_everyone_waiting()
    {
        using var browser = new StandInBrowser();
        var events = browser.Pipe.Listen("session-1");

        var calling = Task.Run(() => Record.Exception(() => browser.Pipe.Call("Page.captureScreenshot", null, "session-1", EventWait.Limit)));
        browser.ReadCommand();
        browser.SendBytes(Encoding.UTF8.GetBytes("{\"id\":1,\"result\":{\"data\":\"iVBOR\0"));

        Assert.IsType<IOException>(await calling.WaitAsync(EventWait.Limit));
        Assert.True(browser.Pipe.Ended);
        Assert.False(events.TryTake(out _, EventWait.Limit));
        Assert.IsType<IOException>(Record.Exception(() => browser.Pipe.Call("Target.getTargets", null, null, EventWait.Limit)));
    }

    [Fact]
    public async Task A_browser_that_ends_fails_the_command_it_had_not_answered()
    {
        using var browser = new StandInBrowser();

        var calling = Task.Run(() => Record.Exception(() => browser.Pipe.Call("Page.navigate", null, null, EventWait.Limit)));
        browser.ReadCommand();
        browser.End();

        Assert.IsType<IOException>(await calling.WaitAsync(EventWait.Limit));
        Assert.True(browser.Pipe.Ended);
    }

    /// <summary>The browser's ends of a pipe pair, held by the check.</summary>
    private sealed class StandInBrowser : IDisposable
    {
        private readonly AnonymousPipeServerStream toBrowser = new(PipeDirection.Out);
        private readonly AnonymousPipeServerStream fromBrowser = new(PipeDirection.In);
        private readonly AnonymousPipeClientStream commands;
        private readonly AnonymousPipeClientStream answers;

        public StandInBrowser()
        {
            commands = new AnonymousPipeClientStream(PipeDirection.In, toBrowser.ClientSafePipeHandle);
            answers = new AnonymousPipeClientStream(PipeDirection.Out, fromBrowser.ClientSafePipeHandle);
            Pipe = new DevToolsPipe(toBrowser, fromBrowser);
        }

        public DevToolsPipe Pipe { get; }

        public JsonNode ReadCommand()
        {
            var message = new MemoryStream();
            while (commands.ReadByte() is var read and > 0)
            {
                message.WriteByte((byte)read);
            }

            return JsonNode.Parse(message.ToArray())!;
        }

        public void Send(JsonObject message) => SendBytes(Encoding.UTF8.GetBytes(message.ToJsonString() + '\0'));

        public void SendBytes(byte[] bytes) => answers.Write(bytes);

        /// <summary>Closes the browser's ends, as its process ending does.</summary>
        public void End()
        {
            answers.Dispose();
            commands.Dispose();
        }

        public void Dispose()
        {
            End();
            Pipe.Dispose();
        }
    }
}

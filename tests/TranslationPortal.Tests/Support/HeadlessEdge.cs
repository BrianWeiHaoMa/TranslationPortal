using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Loads pages in headless Microsoft Edge. A browser start is fifteen or so processes and a new profile for Windows
/// Defender to scan, and a start per page was a full run's load and most of its minutes (R8); so one browser serves
/// every page of the test process that asks for the same browser-wide flags, each page in a window and a browser
/// context of its own, driven over the browser's DevTools pipe. A browser runs below normal priority, so it yields to
/// the checks that wait on time, and its helper processes can outlive its browser process and hold the scratch
/// profile's files open, so every process of it is ended, with the test process at the latest, before the profile is
/// deleted.
/// </summary>
internal static class HeadlessEdge
{
    internal const string EdgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

    // What Edge's own --dump-dom prints: the doctype, then the document element.
    private const string DocumentText =
        "(document.doctype ? new XMLSerializer().serializeToString(document.doctype) + '\\n' : '') + document.documentElement.outerHTML";

    private const int ExtendedLimitInformation = 9;
    private const uint LimitPriorityClass = 0x20;
    private const uint KillOnJobClose = 0x2000;
    private const uint BelowNormalPriorityClass = 0x4000;

    // An expected end: a page loads in well under a second, and one that never finishes still fails.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    // An operated page makes a DevTools round trip per pointer move and reading, over a thousand for a census of controls,
    // and each waits behind every other page of the shared browser. The first limit is on loading, then on each call, so
    // that a page which stops answering fails and a slow one does not; the second ends a check that never stops asking.
    public static readonly TimeSpan OperateLimit = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan OperateWholeLimit = TimeSpan.FromMinutes(10);
    private static readonly object Starting = new();
    private static readonly Dictionary<string, Browser> Browsers = [];

    // What outlives one page, all guarded by Starting: each browser's profile, and the folders callers keep for every page.
    private static readonly Dictionary<string, string> LastingFolders = [];
    private static ScratchFolder? lasting;
    private static int profiles;

    /// <summary>
    /// The folder named <paramref name="name"/> that lasts until <see cref="EndEveryBrowser"/>, which deletes it once no
    /// browser can hold its files; <paramref name="fill"/> is given it once, when it is made.
    /// </summary>
    public static string LastingFolder(string name, Action<string> fill)
    {
        lock (Starting)
        {
            if (!LastingFolders.TryGetValue(name, out var folder))
            {
                folder = Directory.CreateDirectory((lasting ??= new ScratchFolder()).File(name)).FullName;
                fill(folder);
                LastingFolders[name] = folder;
            }

            return folder;
        }
    }

    /// <summary>
    /// Ends every browser and deletes what lasted with them. <see cref="EndOfTestRun"/> calls it once every check has
    /// run: the test host is killed a moment after it reports the run, too soon for a process-exit handler to finish.
    /// </summary>
    public static void EndEveryBrowser()
    {
        lock (Starting)
        {
            // Each is ended whatever ending another met: one left running would hold the files deleted last.
            var failures = new List<Exception>();
            foreach (var end in (Action[])[.. Browsers.Values.Select(browser => (Action)browser.End), () => lasting?.Dispose()])
            {
                try
                {
                    end();
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
            }

            Browsers.Clear();
            LastingFolders.Clear();
            lasting = null;
            if (failures.Count > 0)
            {
                throw new AggregateException(failures);
            }
        }
    }

    /// <summary>
    /// The document at <paramref name="address"/> as text once it has loaded, in a window of outer
    /// <paramref name="windowSize"/> (Edge's own without one) of a browser started with <paramref name="browserFlags"/>.
    /// </summary>
    public static string DumpDom(string address, IReadOnlyList<string> browserFlags, (int Width, int Height)? windowSize, string notFinished) =>
        DumpDom(address, browserFlags, windowSize is { } size ? new PageSize(size.Width, size.Height, IsCssViewport: false) : null, notFinished);

    /// <summary>
    /// The document at <paramref name="address"/> as text once it has loaded, with the page's CSS viewport pinned to
    /// <paramref name="cssViewport"/> before navigation in a browser started with <paramref name="browserFlags"/>.
    /// </summary>
    public static string DumpDomAtCssViewport(string address, IReadOnlyList<string> browserFlags, (int Width, int Height) cssViewport, string notFinished) =>
        DumpDom(address, browserFlags, new PageSize(cssViewport.Width, cssViewport.Height, IsCssViewport: true), notFinished);

    private static string DumpDom(string address, IReadOnlyList<string> browserFlags, PageSize? pageSize, string notFinished) =>
        InPage(address, browserFlags, pageSize, notFinished, page =>
            (string)page("Runtime.evaluate", new JsonObject { ["expression"] = DocumentText, ["returnByValue"] = true })["result"]!["value"]!);

    /// <summary>A PNG of the page at <paramref name="address"/> once it has loaded, as <see cref="DumpDom"/> loads it.</summary>
    public static byte[] Screenshot(string address, IReadOnlyList<string> browserFlags, (int Width, int Height) windowSize, string notFinished) =>
        InPage(address, browserFlags, new PageSize(windowSize.Width, windowSize.Height, IsCssViewport: false), notFinished, page =>
            Convert.FromBase64String((string)page("Page.captureScreenshot", new JsonObject { ["format"] = "png" })["data"]!));

    /// <summary>
    /// Runs <paramref name="operate"/> on the page at <paramref name="address"/> once it has loaded at the exact CSS
    /// viewport <paramref name="cssViewport"/>, with the page's own DevTools calls: input sent through them is
    /// dispatched by the browser itself.
    /// </summary>
    public static T OperateAtCssViewport<T>(
        string address, IReadOnlyList<string> browserFlags, (int Width, int Height) cssViewport, string notFinished, Func<Func<string, JsonObject?, JsonNode>, T> operate) =>
        InPage(address, browserFlags, new PageSize(cssViewport.Width, cssViewport.Height, IsCssViewport: true), notFinished, operate, OperateLimit);

    private static T InPage<T>(
        string address, IReadOnlyList<string> browserFlags, PageSize? pageSize, string notFinished, Func<Func<string, JsonObject?, JsonNode>, T> read,
        TimeSpan? limit = null)
    {
        if (pageSize is { } requested)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requested.Width);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requested.Height);
        }

        Assert.True(File.Exists(EdgePath), $"Microsoft Edge is not at {EdgePath}.");
        var browser = BrowserWith(browserFlags);
        var started = Stopwatch.GetTimestamp();
        TimeSpan Remaining() => (limit ?? Limit) - Stopwatch.GetElapsedTime(started);
        string? context = null;
        string? session = null;
        try
        {
            context = (string)browser.Pipe.Call("Target.createBrowserContext", null, null, Remaining())["browserContextId"]!;
            var (outerWidth, outerHeight, viewportWidth, viewportHeight) = ResolveGeometry(browser, pageSize);
            var window = new JsonObject { ["url"] = "about:blank", ["browserContextId"] = context, ["newWindow"] = true, ["width"] = outerWidth, ["height"] = outerHeight };
            var target = (string)browser.Pipe.Call("Target.createTarget", window, null, Remaining())["targetId"]!;
            session = (string)browser.Pipe.Call("Target.attachToTarget", new JsonObject { ["targetId"] = target, ["flatten"] = true }, null, Remaining())["sessionId"]!;
            var events = browser.Pipe.Listen(session);
            JsonNode Page(string method, JsonObject? parameters) => browser.Pipe.Call(method, parameters, session, Remaining());
            Page("Page.enable", null);
            Page("Page.setLifecycleEventsEnabled", new JsonObject { ["enabled"] = true });
            // A page fires focus events only while its window is the active one, which one window of many seldom is,
            // and which the only window of a browser started for one page was or was not by chance: each page is told
            // it has the focus, as the app's page has while its window is used.
            Page("Emulation.setFocusEmulationEnabled", new JsonObject { ["enabled"] = true });
            // Pin each page's CSS viewport before navigation: headless Edge can give later windows of a shared
            // browser a different chrome height than the first window, and applies target bounds asynchronously.
            // deviceScaleFactor=0 preserves the browser's own scale factor from browserFlags.
            Page("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = viewportWidth, ["height"] = viewportHeight, ["deviceScaleFactor"] = 0, ["mobile"] = false });
            var navigation = Page("Page.navigate", new JsonObject { ["url"] = address });
            Assert.True(navigation["errorText"] is null, $"Headless Edge could not open {address}: {navigation["errorText"]}");
            var (frame, loader) = ((string)navigation["frameId"]!, (string)navigation["loaderId"]!);
            while (true)
            {
                if (!events.TryTake(out var message, Remaining() is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero))
                {
                    throw browser.Pipe.Ended ? new IOException($"Headless Edge ended while loading {address}.") : new TimeoutException();
                }

                // The main frame's load event of this navigation, which is when Edge's own --dump-dom reads the document.
                if ((string?)message["method"] == "Page.lifecycleEvent" && message["params"] is { } lifecycle && (string?)lifecycle["name"] == "load"
                    && (string?)lifecycle["frameId"] == frame && (string?)lifecycle["loaderId"] == loader)
                {
                    break;
                }
            }

            if (limit is not { } each)
            {
                return read(Page);
            }

            return read((method, parameters) =>
            {
                var left = OperateWholeLimit - Stopwatch.GetElapsedTime(started);
                return browser.Pipe.Call(method, parameters, session, left < each ? left : each);
            });
        }
        catch (TimeoutException)
        {
            throw Xunit.Sdk.FailException.ForFailure(notFinished);
        }
        finally
        {
            if (session is not null)
            {
                browser.Pipe.StopListening(session);
            }

            browser.Close(context);
        }
    }

    private static (int OuterWidth, int OuterHeight, int ViewportWidth, int ViewportHeight) ResolveGeometry(Browser browser, PageSize? pageSize)
    {
        var (deltaWidth, deltaHeight) = browser.OwnChromeDelta;
        if (pageSize is { IsCssViewport: true } css)
        {
            return ((int)Math.Min((long)css.Width + deltaWidth, int.MaxValue), (int)Math.Min((long)css.Height + deltaHeight, int.MaxValue), css.Width, css.Height);
        }

        // A window given no size would take the size of the browser's last one, another check's.
        var (outerWidth, outerHeight) = pageSize is { } outer ? (outer.Width, outer.Height) : browser.OwnWindowSize;
        return (outerWidth, outerHeight, Math.Max(1, outerWidth - deltaWidth), Math.Max(1, outerHeight - deltaHeight));
    }

    private readonly record struct PageSize(int Width, int Height, bool IsCssViewport);

    private static Browser BrowserWith(IReadOnlyList<string> flags)
    {
        var key = string.Join(' ', flags);
        lock (Starting)
        {
            if (Browsers.TryGetValue(key, out var browser))
            {
                if (!browser.Ended)
                {
                    return browser;
                }

                // Pages still loading in it fail with it: it had already ended, or stopped answering or closing pages.
                Browsers.Remove(key);
                browser.End();
            }

            return Browsers[key] = new Browser(flags);
        }
    }

    /// <summary>One headless Edge, every process of it in a job, and its DevTools pipe.</summary>
    private sealed class Browser
    {
        private readonly IntPtr job;
        private readonly Process edge;
        private readonly object ending = new();
        private volatile bool unusable;
        private bool hasEnded;

        /// <summary>Starts it; the caller holds <see cref="Starting"/>.</summary>
        public Browser(IReadOnlyList<string> flags)
        {
            var profile = (lasting ??= new ScratchFolder()).File($"profile-{++profiles}");
            job = CreateJobObject(IntPtr.Zero, null);
            try
            {
                var limits = new ExtendedLimits
                {
                    Basic = new BasicLimits { LimitFlags = LimitPriorityClass | KillOnJobClose, PriorityClass = BelowNormalPriorityClass },
                };
                if (job == IntPtr.Zero || !SetInformationJobObject(job, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                // Edge reads commands from the first handle and writes answers to the second (--remote-debugging-io-pipes).
                var toEdge = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
                var fromEdge = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                try
                {
                    var start = new ProcessStartInfo(EdgePath) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                    // Its temporary files go beside its profile, which the run's end deletes, not into the shared temporary root.
                    var temporary = Directory.CreateDirectory(profile + "-temp").FullName;
                    start.Environment["TEMP"] = temporary;
                    start.Environment["TMP"] = temporary;
                    // Left to itself for minutes, Edge downloads its components into the profile, some 440 MB of them:
                    // the two switches after --disable-extensions keep it off the network.
                    foreach (var argument in (string[])
                        [
                            .. flags, "--headless", "--disable-gpu", "--no-first-run", "--disable-extensions", "--disable-background-networking", "--disable-component-update",
                            $"--user-data-dir={profile}",
                            "--remote-debugging-pipe", $"--remote-debugging-io-pipes={toEdge.GetClientHandleAsString()},{fromEdge.GetClientHandleAsString()}", "about:blank",
                        ])
                    {
                        start.ArgumentList.Add(argument);
                    }

                    edge = Process.Start(start)!;
                }
                finally
                {
                    // Edge's ends are closed here whether or not it started, so the pipe ends when Edge does, and
                    // only then is the pipe read: on every path it owns both streams.
                    toEdge.DisposeLocalCopyOfClientHandle();
                    fromEdge.DisposeLocalCopyOfClientHandle();
                    Pipe = new DevToolsPipe(toEdge, fromEdge);
                }

                // The browser starts its helpers only after loading, well after this: each helper joins the job with it.
                if (!AssignProcessToJobObject(job, edge.Handle))
                {
                    var error = Marshal.GetLastWin32Error();
                    edge.Kill(entireProcessTree: true);
                    throw new Win32Exception(error);
                }

                // What Edge logs is read and dropped, so it never waits on a full pipe.
                edge.OutputDataReceived += (_, _) => { };
                edge.ErrorDataReceived += (_, _) => { };
                edge.BeginOutputReadLine();
                edge.BeginErrorReadLine();
                try
                {
                    // The window Edge opened for itself has the size and chrome a start without --window-size gives a page.
                    var own = Pipe.Call("Target.getTargets", null, null, Limit)["targetInfos"]!.AsArray().First(target => (string?)target!["type"] == "page")!;
                    var ownTarget = (string)own["targetId"]!;
                    var bounds = Pipe.Call("Browser.getWindowForTarget", new JsonObject { ["targetId"] = ownTarget }, null, Limit)["bounds"]!;
                    OwnWindowSize = ((int)bounds["width"]!, (int)bounds["height"]!);
                    OwnChromeDelta = MeasureChromeDelta(ownTarget, OwnWindowSize);
                }
                catch (Exception e) when (e is TimeoutException or IOException)
                {
                    throw Xunit.Sdk.FailException.ForFailure($"Headless Edge did not start within {Limit.TotalSeconds:0} seconds: {e.Message}");
                }
            }
            catch
            {
                End();
                throw;
            }
        }

        public DevToolsPipe Pipe { get; }

        /// <summary>The outer size Edge gives a window by itself.</summary>
        public (int Width, int Height) OwnWindowSize { get; }

        /// <summary>The outer-minus-inner chrome delta of Edge's own initial window, used to keep outer-sized windows consistent.</summary>
        public (int Width, int Height) OwnChromeDelta { get; }

        private (int Width, int Height) MeasureChromeDelta(string targetId, (int Width, int Height) outerBounds)
        {
            var session = (string)Pipe.Call("Target.attachToTarget", new JsonObject { ["targetId"] = targetId, ["flatten"] = true }, null, Limit)["sessionId"]!;
            Exception? failure = null;
            try
            {
                var metrics = (string)Pipe.Call("Runtime.evaluate", new JsonObject { ["expression"] = "JSON.stringify([outerWidth, outerHeight, innerWidth, innerHeight])", ["returnByValue"] = true }, session, Limit)["result"]!["value"]!;
                var values = JsonNode.Parse(metrics)!.AsArray();
                var outerWidth = (int)values[0]! > 0 ? (int)values[0]! : outerBounds.Width;
                var outerHeight = (int)values[1]! > 0 ? (int)values[1]! : outerBounds.Height;
                var (innerWidth, innerHeight) = ((int)values[2]!, (int)values[3]!);
                if (innerWidth <= 0 || innerHeight <= 0 || innerWidth > outerWidth || innerHeight > outerHeight)
                {
                    throw Xunit.Sdk.FailException.ForFailure($"Headless Edge reported unusable initial window metrics: outer={outerWidth}x{outerHeight}, inner={innerWidth}x{innerHeight}.");
                }

                return (outerWidth - innerWidth, outerHeight - innerHeight);
            }
            catch (Exception e)
            {
                failure = e;
                throw;
            }
            finally
            {
                try
                {
                    Pipe.Call("Target.detachFromTarget", new JsonObject { ["sessionId"] = session }, null, Limit);
                }
                catch (Exception cleanup) when (cleanup is TimeoutException or IOException or InvalidOperationException)
                {
                    unusable = true;
                    if (failure is null)
                    {
                        throw;
                    }
                }
            }
        }

        /// <summary>Whether a page can no longer be loaded in it: it ended, or would not open or close a page.</summary>
        public bool Ended => unusable || Pipe.Ended || edge.HasExited;

        /// <summary>Closes a page's browser context and every window in it; <c>null</c> when the browser made it none.</summary>
        public void Close(string? context)
        {
            try
            {
                if (context is null)
                {
                    unusable = true;
                    return;
                }

                Pipe.Call("Target.disposeBrowserContext", new JsonObject { ["browserContextId"] = context }, null, Limit);
            }
            catch (Exception e) when (e is TimeoutException or IOException or InvalidOperationException)
            {
                // A browser that cannot open or close a page is replaced at the next page, so no later check waits
                // on it; the check's own failure stands.
                unusable = true;
            }
        }

        public void End()
        {
            lock (ending)
            {
                if (hasEnded)
                {
                    return;
                }

                hasEnded = true;
                unusable = true;
                try
                {
                    if (job != IntPtr.Zero)
                    {
                        EndEveryProcess(job);
                    }
                }
                finally
                {
                    Pipe?.Dispose();
                    if (job != IntPtr.Zero)
                    {
                        CloseHandle(job);
                    }

                    edge?.Dispose();
                }
            }
        }
    }

    // Each process is held before the job is ended, so the wait is on that process even after it leaves the job's list,
    // and its handles, the profile's files among them, are closed once it is signaled.
    private static void EndEveryProcess(IntPtr job)
    {
        const uint synchronize = 0x00100000;
        var held = ProcessIds(job).Select(id => (Id: id, Handle: OpenProcess(synchronize, false, id))).Where(process => process.Handle != IntPtr.Zero).ToArray();
        try
        {
            if (!TerminateJobObject(job, 1))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            foreach (var (id, handle) in held)
            {
                Assert.True(WaitForSingleObject(handle, (uint)Limit.TotalMilliseconds) == 0, $"An ended headless Edge process {id} is still running.");
            }
        }
        finally
        {
            foreach (var (_, handle) in held)
            {
                CloseHandle(handle);
            }
        }
    }

    // JOBOBJECT_BASIC_PROCESS_ID_LIST: two counts, then one pointer-sized process id per process in the job or its
    // nested jobs (Edge's sandbox nests its own).
    private static IEnumerable<int> ProcessIds(IntPtr job)
    {
        const int basicProcessIdList = 3;
        const int capacity = 256;
        var buffer = new byte[8 + (capacity * 8)];
        if (!QueryInformationJobObject(job, basicProcessIdList, buffer, buffer.Length, out _))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var listed = BitConverter.ToInt32(buffer, 4);
        return Enumerable.Range(0, listed).Select(i => (int)BitConverter.ToUInt64(buffer, 8 + (i * 8))).ToArray();
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, whose first member is JOBOBJECT_BASIC_LIMIT_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr securityAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(IntPtr job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, byte[] info, int length, out int returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}

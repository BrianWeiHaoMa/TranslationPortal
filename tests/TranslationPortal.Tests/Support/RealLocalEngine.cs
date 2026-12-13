using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The real local engine and its real host process over a scratch <c>models</c> folder whose manifest names a
/// recognition model, whisper.cpp's model-format file for tests (<see cref="RealEngineHost.TestModel"/>), which holds a
/// recognition about two seconds per 30 s of sound here, and a translation model, llama.cpp's
/// (<see cref="RealEngineHost.TestTranslationModel"/>); either can be a file that is not a model, and a voice model that
/// is not one can join them, with one voice. The download source
/// answers at Engines' network edge with the same bytes, so removed models can be downloaded again offline.
/// </summary>
internal sealed class RealLocalEngine : IDisposable
{
    /// <summary>The checks that start engine hosts from this process run one at a time, so each sees only its own hosts.</summary>
    public const string Collection = "Engine hosts of this process";

    private const string RecognitionName = "recognition.bin";
    private const string TranslationName = "translation.gguf";
    private const string VoiceModelName = "voice.onnx";
    private const string VoiceName = "af_heart";
    private readonly CleanupSteps cleanup = new();
    private int containments;

    /// <param name="present">Whether the models are downloaded at the start.</param>
    /// <param name="notAModel">The recognition model is a file that is not a model, so every load fails.</param>
    /// <param name="contain">Run in place of the app's containment before the first host starts; by default only counted.</param>
    /// <param name="abandonGrace">How long an abandoned step may take to stop before its host is replaced.</param>
    /// <param name="storage">A scratch folder owned by the check.</param>
    /// <param name="hostPath">The executable started as the host; by default the real one, <see cref="HostPath"/>.</param>
    /// <param name="translationNotAModel">The translation model is a file that is not a model, so every load fails.</param>
    /// <param name="voiceNotAModel">The manifest also names a voice model, a file that is not a model, so every load fails.</param>
    public RealLocalEngine(
        bool present = true, bool notAModel = false, Action? contain = null, TimeSpan? abandonGrace = null, ScratchFolder? storage = null,
        string? hostPath = null, bool translationNotAModel = false, bool voiceNotAModel = false)
    {
        try
        {
            var folder = storage ?? cleanup.Own(new ScratchFolder());
            Models = cleanup.Own(OpenModels(folder.Path, present, notAModel, translationNotAModel, voiceNotAModel));
            Engine = new LocalEngine(Models, hostPath ?? HostPath, contain ?? (() => Interlocked.Increment(ref containments)), abandonGrace);
            cleanup.Add(Engine.Shutdown);
        }
        catch (Exception e)
        {
            cleanup.RollBack(e);
        }
    }

    /// <summary>
    /// The store of the models over <paramref name="dataFolder"/>'s <c>models</c> folder, as the app opens it, with both
    /// models downloaded when <paramref name="present"/>; downloading them again needs no network.
    /// </summary>
    public static LocalModels OpenModels(
        string dataFolder, bool present = true, bool notAModel = false, bool translationNotAModel = false, bool voiceNotAModel = false)
    {
        byte[] notModelBytes = [.. Enumerable.Range(0, 4096).Select(i => (byte)(i * 31))];
        var contents = new Dictionary<string, byte[]>
        {
            [RecognitionName] = notAModel ? notModelBytes : File.ReadAllBytes(RealEngineHost.TestModel),
            [TranslationName] = translationNotAModel ? notModelBytes : File.ReadAllBytes(RealEngineHost.TestTranslationModel),
        };
        if (voiceNotAModel)
        {
            contents[VoiceModelName] = notModelBytes;
            // A voice file of the right size, so only the model fails.
            contents[$"{VoiceName}.bin"] = new byte[LocalVoices.FileSize];
        }

        var files = contents.Select(entry => new LocalModelFile(
            entry.Key, new($"https://huggingface.co/example/resolve/0/{entry.Key}"), entry.Value.Length,
            Convert.ToHexStringLower(SHA256.HashData(entry.Value)))).ToList();
        if (present)
        {
            Directory.CreateDirectory(Path.Combine(dataFolder, "models"));
            foreach (var file in files)
            {
                File.WriteAllBytes(Path.Combine(dataFolder, "models", file.StoredName), contents[file.Name]);
            }
        }

        return LocalModels.Open(
            dataFolder,
            new LocalModelManifest(
                files, recognitionModel: RecognitionName, translationModel: TranslationName, voiceModel: voiceNotAModel ? VoiceModelName : null,
                voices: voiceNotAModel ? new Dictionary<string, string> { [VoiceName] = $"{VoiceName}.bin" } : null),
            (request, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(contents[Path.GetFileName(request.RequestUri!.AbsolutePath)]),
                }));
    }

    /// <summary>The host executable built beside the checks.</summary>
    public static string HostPath => Path.Combine(AppContext.BaseDirectory, EngineHostWire.HostFileName);

    public LocalModels Models { get; } = null!;

    public LocalEngine Engine { get; } = null!;

    /// <summary>How many times the default containment ran.</summary>
    public int Containments => Volatile.Read(ref containments);

    /// <summary>Sound the test model computes on for about two seconds per 30 s here, unless the step is stopped.</summary>
    public static float[] Noise(int seconds)
    {
        var noise = new float[16_000 * seconds];
        var random = new Random(7);
        for (var i = 0; i < noise.Length; i++)
        {
            noise[i] = (float)(random.NextDouble() - 0.5) * 0.2f;
        }

        return noise;
    }

    /// <summary>Whether the process <paramref name="id"/> ends within <paramref name="within"/>.</summary>
    public static bool Ends(int id, TimeSpan within)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.WaitForExit(within);
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    /// <summary>The engine host processes running whose parent is <paramref name="parentId"/>, by default this process.</summary>
    public static IReadOnlyList<int> Hosts(int? parentId = null)
    {
        var parent = parentId ?? Environment.ProcessId;
        var snapshot = CreateToolhelp32Snapshot(SnapProcesses, 0);
        try
        {
            List<int> hosts = [];
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
            {
                if (entry.ParentProcessId == parent && string.Equals(entry.ExeFile, EngineHostWire.HostFileName, StringComparison.OrdinalIgnoreCase)
                    && !Ends((int)entry.ProcessId, TimeSpan.Zero))
                {
                    hosts.Add((int)entry.ProcessId);
                }
            }

            return hosts;
        }
        finally
        {
            CloseHandle(snapshot);
        }
    }

    /// <summary>
    /// Waits until host <paramref name="id"/>, idle since it loaded, has computed for half a second: it holds a
    /// recognition, not merely one on its way to it.
    /// </summary>
    public static void WaitUntilComputing(int id, TimeSpan idle)
    {
        using var process = Process.GetProcessById(id);
        Assert.True(SpinWait.SpinUntil(() =>
        {
            process.Refresh();
            return process.TotalProcessorTime - idle > TimeSpan.FromMilliseconds(500);
        }, TimeSpan.FromSeconds(30)), $"Engine host {id} did not start computing.");
    }

    /// <summary>The processor time host <paramref name="id"/> has used so far.</summary>
    public static TimeSpan ComputedBy(int id)
    {
        using var process = Process.GetProcessById(id);
        return process.TotalProcessorTime;
    }

    /// <summary>The bytes host <paramref name="id"/> has read so far; once it has loaded, only requests on its standard input.</summary>
    public static ulong ReadBy(int id)
    {
        using var process = Process.GetProcessById(id);
        Assert.True(GetProcessIoCounters(process.Handle, out var counters), $"Engine host {id}'s reads could not be counted.");
        return counters.ReadTransferCount;
    }

    /// <summary>Waits until host <paramref name="id"/> has read more than <paramref name="read"/> bytes: a request written since reached it.</summary>
    public static void WaitUntilRead(int id, ulong read) =>
        Assert.True(SpinWait.SpinUntil(() => ReadBy(id) > read, EventWait.Limit), $"Engine host {id} read no request.");

    /// <summary>When <paramref name="process"/> started and, once it has exited, when it exited (UTC), as Windows records them.</summary>
    public static (DateTime Started, DateTime Exited) TimesOf(Process process)
    {
        Assert.True(GetProcessTimes(process.Handle, out var created, out var exited, out _, out _), $"Process {process.Id}'s times could not be read.");
        return (DateTime.FromFileTimeUtc(created), DateTime.FromFileTimeUtc(exited));
    }

    /// <summary>Suspends every thread of host <paramref name="id"/>: it reads, computes and answers nothing until it is ended.</summary>
    public static void Freeze(int id)
    {
        using var process = Process.GetProcessById(id);
        Assert.Equal(0, NtSuspendProcess(process.Handle));
    }

    /// <summary>The one host this process runs, once there is exactly one other than <paramref name="not"/>, within 30 s.</summary>
    public static int OneHost(int? not = null)
    {
        int? found = null;
        Assert.True(SpinWait.SpinUntil(() => Hosts() is [var only] && only != not && (found = only) is not null, TimeSpan.FromSeconds(30)),
            $"No single engine host other than {not} is running: {string.Join(", ", Hosts())}.");
        return found!.Value;
    }

    /// <summary>The engine answers a recognition and a translation through its host.</summary>
    public async Task AssertServes()
    {
        var heard = await Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(60));
        var translated = await Engine.Translate("hello", Language.English, Language.Japanese, "", [], CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        // stories260K's reply is not Japanese, so the host refuses it at translate; what matters is that the host answered.
        Assert.NotEqual(StepFailure.EngineStopped, translated.Failure);
        Assert.NotEqual(LocalEngineHost.CouldNotLoad, translated.Failure);
        Assert.NotEqual(LocalEngineHost.CouldNotStart, translated.Failure);
    }

    /// <summary>Shuts the engine and its hosts down, then closes the store and deletes the folder, attempting each whatever fails.</summary>
    public void Dispose() => cleanup.Run();

    private const uint SnapProcesses = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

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

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);
}

using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>Only Directions changes the mode or sets the microphone's gain, and only on its own thread (R1, Composition Directions).</summary>
public sealed class DirectionsOwnershipTests
{
    [Fact]
    public void No_product_source_outside_directions_sets_or_confirms_the_microphone_gain()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var allowed = new[] { Path.Combine(product, "Directions"), Path.Combine(product, "Audio") }
            .Select(folder => folder + Path.DirectorySeparatorChar)
            .ToList();

        var callers = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !allowed.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            .Where(path => File.ReadAllText(path) is var text
                && (text.Contains("SetMicrophoneGain", StringComparison.Ordinal) || text.Contains("ConfirmMicrophoneGainThrough", StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(RepositoryRoot.Path, path))
            .ToList();
        var audioCallers = Directory.EnumerateFiles(Path.Combine(product, "Audio"), "*.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains(".SetMicrophoneGain(", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(callers);
        Assert.Empty(audioCallers);
        Assert.Contains("SetMicrophoneGain", File.ReadAllText(Path.Combine(product, "Directions", "DirectionsPart.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void Directions_and_engines_limit_file_access_and_log_nothing()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        // R4 lets the key file owner write the protected key; Composition Engines gives the local engine the models folder.
        var fileOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(product, "Engines", "Cloud", "CloudKeyFile.cs"),
            Path.Combine(product, "Engines", "Local", "LocalModels.cs"),
            Path.Combine(product, "Engines", "Local", "LocalModelFolder.cs"),
            Path.Combine(product, "Engines", "Local", "LocalModelDownload.cs"),
        };
        var detector = Path.Combine(product, "Directions", "SpeechDetector");
        // Foundations ships both detector assets. Only these read-only uses are exempt from the source guard.
        var artifactReads = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Path.Combine(detector, "SileroVad.cs")] =
                """File.OpenRead(Path.Combine(AppContext.BaseDirectory, "SpeechDetector", "silero_vad.onnx"))""",
            [Path.Combine(detector, "OnnxCpuRuntime.cs")] =
                """File.OpenRead(Path.Combine(AppContext.BaseDirectory, "onnxruntime.dll"))""",
            // The graphics probe only asks whether NVIDIA's driver is installed, never opening it (S10).
            [Path.Combine(product, "Engines", "Local", "PcGraphicsProbe.cs")] =
                """File.Exists(Path.Combine(Environment.SystemDirectory, "nvcuda.dll"))""",
        };
        string[] fileAccess = ["System.IO", "File.", "FileStream", "StreamWriter"];
        string[] diagnostics = ["Console.", "Debug.", "Trace.", "ILogger", "EventLog"];
        var allMarkers = fileAccess.Concat(diagnostics).ToArray();

        var offending = new[] { "Directions", "Engines" }
            .SelectMany(part => Directory.EnumerateFiles(Path.Combine(product, part), "*.cs", SearchOption.AllDirectories))
            .SelectMany(path =>
            {
                var markers = fileOwners.Contains(path) ? diagnostics : allMarkers;
                var source = File.ReadAllText(path);
                if (artifactReads.TryGetValue(path, out var read))
                {
                    source = source.Replace(read, "", StringComparison.Ordinal);
                }

                return markers.Where(marker => source.Contains(marker, StringComparison.Ordinal))
                    .Select(marker => $"{Path.GetFileName(path)}: {marker}");
            })
            .ToList();

        Assert.Empty(offending);
        var runtime = File.ReadAllText(Path.Combine(detector, "OnnxCpuRuntime.cs"));
        Assert.Contains("DisablePlatformTelemetry(handle);", runtime, StringComparison.Ordinal);
        Assert.Contains("SuppressTelemetry();", runtime, StringComparison.Ordinal);
        Assert.Equal(2, File.ReadLines(Path.Combine(detector, "SileroVad.cs"))
            .Count(line => line.Trim() == "OnnxCpuRuntime.SuppressTelemetry();"));
    }

    [Fact]
    public void Only_the_cloud_engine_and_the_model_download_name_a_network_client()
    {
        // R3: only the cloud engine, the key check (through the cloud engine's transport) and the model download connect.
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        string[] transports =
        [
            Path.Combine(product, "Engines", "Cloud", "CloudTransport.cs"),
            Path.Combine(product, "Engines", "Local", "LocalModelTransport.cs"),
        ];
        string[] clients = ["HttpClient", "HttpMessageHandler", "SocketsHttpHandler", "TcpClient", "UdpClient", "Socket(", "WebSocket", "WebRequest"];

        var offending = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !transports.Contains(path, StringComparer.OrdinalIgnoreCase))
            .SelectMany(path => clients.Where(File.ReadAllText(path).Contains).Select(client => $"{Path.GetFileName(path)}: {client}"))
            .ToList();

        Assert.Empty(offending);
    }

    [Fact]
    public async Task Events_handed_from_several_threads_are_handled_one_at_a_time_on_directions_own_thread()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var senders = new List<int>();
        var answers = new List<Task<IntentAnswer>>();

        var threads = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            lock (senders)
            {
                senders.Add(Environment.CurrentManagedThreadId);
            }

            for (var press = 0; press < 25; press++)
            {
                rig.Directions.HandKey(HotkeyAction.Off, KeyMotion.Press, rig.Clock.Now);
                var answer = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough));
                lock (answers)
                {
                    answers.Add(answer);
                }
            }
        })).ToList();
        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());
        rig.Settle();

        Assert.Equal(100, answers.Count);
        Assert.All(await Task.WhenAll(answers), answer => Assert.True(answer.Accepted));
        Assert.Single(rig.ViewThreads.Distinct());
        Assert.DoesNotContain(rig.ViewThreads[0], senders);
        Assert.NotEqual(Environment.CurrentManagedThreadId, rig.ViewThreads[0]);
        Assert.True(rig.Views.Count > 20, "The presses were not handled.");
    }
}

using System.Diagnostics;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The local engine's two model sets (P3, P5, L5): what each holds and shares, the set a run starts with (G23, State
/// Startup on this PC), the set this PC's graphics card is recommended before a download, and one <c>models</c> folder
/// serving both: room judged without the other set's files, a second set downloaded beside a ready one, and a removal
/// that keeps what the other set claims (G2, State Models).
/// </summary>
public sealed class LocalModelPresetsTests
{
    private const long MiB = 1 << 20;

    [Fact]
    public void Standard_and_high_quality_share_every_file_but_their_translation_model_and_show_their_own_reference_hardware()
    {
        var standard = LocalModelPresets.Standard;
        var highQuality = LocalModelPresets.HighQuality;
        var shared = standard.Manifest.Files.Intersect(highQuality.Manifest.Files).ToList();

        Assert.Equal(("standard", "Standard", 2_270_984_147L), (standard.Id, standard.Name, standard.Manifest.TotalBytes));
        Assert.Equal(("high-quality", "High quality", 5_547_200_883L), (highQuality.Id, highQuality.Name, highQuality.Manifest.TotalBytes));
        Assert.Equal(46, shared.Count);
        Assert.Equal(922_551_987L, shared.Sum(file => file.Size));
        Assert.Equal("Hy-MT3-1.8B-Q4_K_M.gguf", standard.Manifest.TranslationModel!.Name);
        Assert.Equal("Hy-MT2-7B-Q4_K_M.gguf", highQuality.Manifest.TranslationModel!.Name);
        Assert.Equal(standard.Manifest.Files.Except(shared), [standard.Manifest.TranslationModel]);
        Assert.Equal(highQuality.Manifest.Files.Except(shared), [highQuality.Manifest.TranslationModel]);
        // A shared file is the same file under one stored name, so it is downloaded and kept once for both.
        Assert.Equal(standard.Manifest.Files.Count + highQuality.Manifest.Files.Count - shared.Count,
            LocalModelPresets.All.SelectMany(set => set.Manifest.Files).Select(file => file.StoredName).Distinct().Count());
        Assert.Contains("8 GB", standard.ReferenceHardware, StringComparison.Ordinal);
        Assert.Contains("RTX 4080 (16 GB)", highQuality.ReferenceHardware, StringComparison.Ordinal);
        Assert.NotEqual(standard.ReferenceHardware, highQuality.ReferenceHardware);
        Assert.Same(highQuality.Manifest, LocalModelManifest.BuiltIn);
    }

    [Theory]
    [InlineData("standard", "", "high-quality", "standard")]
    [InlineData("high-quality", "standard", "standard", "high-quality")]
    [InlineData(null, "high-quality", "standard", "high-quality")]
    [InlineData(null, "standard", "high-quality", "standard")]
    [InlineData(null, "", "high-quality", "high-quality")]
    [InlineData(null, "standard high-quality", "high-quality", "high-quality")]
    [InlineData(null, "standard high-quality", "standard", "standard")]
    [InlineData("a later build's set", "standard", "high-quality", "standard")]
    public void A_run_starts_with_the_saved_set_even_absent_else_the_only_set_on_disk_else_the_recommended_one(
        string? saved, string ready, string recommended, string starting)
    {
        var onDisk = ready.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var probe = new ScriptedGraphics(recommended == "high-quality"
            ? new([new("NVIDIA GeForce RTX 4080", PcGraphics.NvidiaVendorId, 16_376 * MiB)], CudaDriverInstalled: true)
            : null);

        var set = LocalModelPresets.Starting(saved, set => onDisk.Contains(set.Id), probe);

        Assert.Equal(starting, set.Id);
        // The probe is read only when neither a saved set nor a single ready set decides.
        Assert.Equal(LocalModelPresets.Named(saved) is null && onDisk.Length != 1, probe.Reads > 0);
    }

    private static readonly Dictionary<string, (PcGraphics? Graphics, string Recommended)> PCs = new()
    {
        ["probe failed"] = (null, "standard"),
        ["8 GB NVIDIA"] = (Nvidia(8_192), "standard"),
        ["10 GB NVIDIA"] = (Nvidia(10_240), "standard"),
        ["11 GB NVIDIA"] = (Nvidia(11_264), "standard"),
        ["12 GB NVIDIA, firmware's reserve taken"] = (Nvidia(12_280), "high-quality"),
        ["16 GB NVIDIA as the RTX 4080 reports it"] = (Nvidia(16_376), "high-quality"),
        ["16 GB NVIDIA without its driver"] = (Nvidia(16_376) with { CudaDriverInstalled = false }, "standard"),
        ["AMD only"] = (new([new("AMD Radeon RX 7900 XTX", 0x1002, 24_560 * MiB)], CudaDriverInstalled: false), "standard"),
        ["Intel only"] = (new([new("Intel(R) Arc(TM) A770", 0x8086, 16_384 * MiB)], CudaDriverInstalled: false), "standard"),
        ["no hardware adapter"] = (new([], CudaDriverInstalled: false), "standard"),
        ["hybrid laptop, integrated first"] = (
            new([new("Intel(R) UHD Graphics", 0x8086, 128 * MiB), new("NVIDIA GeForce RTX 4080 Laptop GPU", PcGraphics.NvidiaVendorId, 12_282 * MiB)], CudaDriverInstalled: true),
            "high-quality"),
        ["NVIDIA beside a larger AMD card"] = (
            new([new("AMD Radeon RX 7900 XTX", 0x1002, 24_560 * MiB), new("NVIDIA GeForce RTX 4060", PcGraphics.NvidiaVendorId, 8_188 * MiB)], CudaDriverInstalled: true),
            "standard"),
        ["two NVIDIA cards"] = (
            new([new("NVIDIA GeForce RTX 3060 Ti", PcGraphics.NvidiaVendorId, 8_192 * MiB), new("NVIDIA GeForce RTX 3090", PcGraphics.NvidiaVendorId, 24_576 * MiB)], CudaDriverInstalled: true),
            "high-quality"),
    };

    public static TheoryData<string> Recommendations => [.. PCs.Keys];

    [Theory]
    [MemberData(nameof(Recommendations))]
    public void High_quality_is_recommended_only_for_a_usable_nvidia_card_of_12_gb_or_more(string pc)
    {
        var (graphics, recommended) = PCs[pc];

        Assert.Equal(recommended, PcGraphics.Recommend(graphics).Id);
    }

    [Fact]
    public void Windows_graphics_are_read_without_loading_nvidias_driver_into_this_process()
    {
        var graphics = new WindowsGraphicsProbe().Read();

        // This PC may have no hardware adapter at all; whatever it lists, no software adapter is among them.
        Assert.NotNull(graphics);
        Assert.DoesNotContain(graphics.Adapters, adapter => adapter.Name.Contains("Basic Render", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(File.Exists(Path.Combine(Environment.SystemDirectory, "nvcuda.dll")), graphics.CudaDriverInstalled);
        using var process = Process.GetCurrentProcess();
        Assert.DoesNotContain(process.Modules.Cast<ProcessModule>(), module => module.ModuleName.Equals("nvcuda.dll", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_set_whose_download_lacks_room_is_refused_before_any_request_without_counting_the_other_sets_files_as_room()
    {
        using var data = new ScratchFolder();
        var two = new TwoSets();
        using var models = two.Open(data, active: two.HighQuality);
        two.DownloadWhole(models, two.HighQuality);
        var before = two.Source.Requests.Count;
        // The other set's translation model alone is far larger than what Standard still needs.
        two.Source.FreeBytes = 1;

        Assert.Equal(LocalModelDownloadFailure.Space, models.TryStartDownload(two.Standard));

        Assert.Equal(before, two.Source.Requests.Count);
        Assert.True(models.State.IsReady);
        Assert.True(File.Exists(two.Source.Stored(data.Path, TwoSets.HighQualityModel)));
        Assert.Equal(LocalModelDownloadFailure.Space, models.StateOf(two.Standard).Failure);
        // What no set names is room: the download deletes it first.
        File.WriteAllBytes(Path.Combine(data.Path, "models", "earlier-build.gguf"), new byte[TwoSets.StandardModelSize]);
        Assert.Null(models.TryStartDownload(two.Standard));
    }

    public enum SecondDownloadEnd
    {
        Verified,
        Cancelled,
        Failed,
    }

    [Theory]
    [InlineData(SecondDownloadEnd.Verified)]
    [InlineData(SecondDownloadEnd.Cancelled)]
    [InlineData(SecondDownloadEnd.Failed)]
    public async Task A_second_set_downloads_only_its_own_file_beside_the_active_ready_set_which_stays_ready_and_serving(SecondDownloadEnd end)
    {
        using var data = new ScratchFolder();
        var two = new TwoSets();
        using var models = two.Open(data, active: two.Standard);
        two.DownloadWhole(models, two.Standard);
        var engine = new LocalEngine(models, RealLocalEngine.HostPath, contain: () => { });
        var readinessChanges = 0;
        engine.ReadinessChanged += () => Interlocked.Increment(ref readinessChanges);
        var active = new List<LocalModelsState>();
        models.Changed += state => { lock (active) { active.Add(state); } };
        var before = two.Source.Requests.Count;
        var hold = two.Source.HoldInBody(TwoSets.HighQualityModel);
        try
        {
            Assert.Null(models.TryStartDownload(two.HighQuality));
            await hold.Reached;
            Assert.Equal(new LocalModelDownloadAttempt(two.HighQuality, null), models.Download);
            Assert.NotNull(models.StateOf(two.HighQuality).ArrivedBytes);
            switch (end)
            {
                case SecondDownloadEnd.Verified:
                    hold.Release();
                    break;
                case SecondDownloadEnd.Cancelled:
                    models.CancelDownload();
                    break;
                case SecondDownloadEnd.Failed:
                    hold.Fail();
                    break;
            }

            two.WaitFor(() => models.Download?.Outcome is not null, "The download attempt's end was not told.");
            await models.Told;

            Assert.Equal(Enum.Parse<LocalModelDownloadOutcome>(end.ToString()), models.Download!.Outcome);
            Assert.Same(two.HighQuality, models.Download.Target);
            Assert.Equal([ScriptedModelSource.Address(TwoSets.HighQualityModel)], two.Source.Requests.Skip(before).Select(request => request.Address));
            Assert.Same(two.Standard, models.Active);
            Assert.True(engine.IsReady);
            Assert.Equal(0, readinessChanges);
            Assert.All(active, state => Assert.True(state is { IsReady: true, ArrivedBytes: null, Failure: null }, $"The active set was told {state}."));
            Assert.Equal(new LocalModelsState(true, true, two.Standard.Manifest.TotalBytes, null, null), models.State);
            Assert.Equal(end == SecondDownloadEnd.Verified, models.StateOf(two.HighQuality).IsReady);
            Assert.Equal(end == SecondDownloadEnd.Failed ? LocalModelDownloadFailure.Network : null, models.StateOf(two.HighQuality).Failure);
            Assert.All(two.Standard.Manifest.Files, file => Assert.True(File.Exists(models.PathOf(file)), $"{file.Name} of the active set is gone."));
        }
        finally
        {
            hold.Release();
            engine.Shutdown();
        }
    }

    [Fact]
    public async Task Switching_to_a_set_not_downloaded_makes_the_engine_not_ready_and_switching_back_makes_it_ready()
    {
        using var data = new ScratchFolder();
        var two = new TwoSets();
        using var models = two.Open(data, active: two.Standard);
        two.DownloadWhole(models, two.Standard);
        var engine = new LocalEngine(models, RealLocalEngine.HostPath, contain: () => { });
        var readinessChanges = 0;
        engine.ReadinessChanged += () => Interlocked.Increment(ref readinessChanges);
        try
        {
            engine.UseSet(two.HighQuality);
            // At once, before the store's listeners are told: no step after the switch passes on the earlier set's readiness.
            Assert.False(engine.IsReady);
            await models.Told;

            Assert.Equal(1, readinessChanges);
            Assert.Same(two.HighQuality, models.Active);
            Assert.Equal(models.PathOf(two.HighQuality.Manifest.TranslationModel!), models.TranslationModelPath);
            Assert.Equal(LocalEngine.NotDownloaded, (await engine.Translate("hi", Language.English, Language.Japanese, "", [], default)).Failure);

            engine.UseSet(two.Standard);
            await models.Told;

            Assert.True(engine.IsReady);
            Assert.Equal(2, readinessChanges);
            Assert.False(engine.ReloadPending);
        }
        finally
        {
            engine.Shutdown();
        }
    }

    public enum OtherSet
    {
        Ready,
        PartlyDownloaded,
        NeverDownloaded,
    }

    [Theory]
    [InlineData(OtherSet.Ready)]
    [InlineData(OtherSet.PartlyDownloaded)]
    [InlineData(OtherSet.NeverDownloaded)]
    public async Task Removing_a_set_deletes_exactly_its_removable_bytes_keeping_what_the_other_set_claims(OtherSet other)
    {
        using var data = new ScratchFolder();
        var two = new TwoSets();
        using var models = two.Open(data, active: two.Standard);
        two.DownloadWhole(models, two.Standard);
        var partial = Path.Combine(data.Path, "models", two.Source.StoredName(TwoSets.HighQualityModel) + LocalModelManifest.TemporaryEnding);
        switch (other)
        {
            case OtherSet.Ready:
                two.DownloadWhole(models, two.HighQuality);
                break;
            case OtherSet.PartlyDownloaded:
                var hold = two.Source.HoldInBody(TwoSets.HighQualityModel);
                Assert.Null(models.TryStartDownload(two.HighQuality));
                await hold.Reached;
                models.CancelDownload();
                hold.Release();
                two.WaitFor(() => models.Download?.Outcome is not null, "The download did not stop.");
                break;
        }

        var folder = Path.Combine(data.Path, "models");
        var otherFiles = Directory.EnumerateFiles(folder).Where(path => !two.Standard.Manifest.Files.Any(file => models.PathOf(file) == path)).ToList();
        var bytesBefore = Directory.EnumerateFiles(folder).Sum(path => new FileInfo(path).Length);
        var removable = models.RemovableBytes(two.Standard);

        Assert.True(await models.RemoveAsync(two.Standard));

        var bytesAfter = Directory.EnumerateFiles(folder).Sum(path => new FileInfo(path).Length);
        Assert.Equal(removable, bytesBefore - bytesAfter);
        Assert.False(models.StateOf(two.Standard).IsReady);
        Assert.False(models.StateOf(two.Standard).IsOnDisk);
        if (other == OtherSet.NeverDownloaded)
        {
            // Nothing claims the shared files: all of them go.
            Assert.Equal(two.Standard.Manifest.TotalBytes, removable);
            Assert.Empty(Directory.EnumerateFiles(folder));
        }
        else
        {
            // Only Standard's own translation model goes; the other set's files, and its partial file, stay.
            Assert.Equal(TwoSets.StandardModelSize, removable);
            Assert.All(otherFiles, path => Assert.True(File.Exists(path), $"{Path.GetFileName(path)} was deleted."));
            Assert.All(two.HighQuality.Manifest.Files.Where(file => file.Name != TwoSets.HighQualityModel),
                file => Assert.True(File.Exists(models.PathOf(file))));
            Assert.Equal(other == OtherSet.PartlyDownloaded, File.Exists(partial));
            Assert.Equal(other == OtherSet.Ready, models.StateOf(two.HighQuality).IsReady);
        }
    }

    private static PcGraphics Nvidia(long mebibytes) =>
        new([new("NVIDIA GeForce RTX", PcGraphics.NvidiaVendorId, mebibytes * MiB)], CudaDriverInstalled: true);

    // Two small sets over one source: each has its own translation model and shares the rest, as the built-in sets do.
    private sealed class TwoSets
    {
        public const string StandardModel = "standard.gguf";
        public const string HighQualityModel = "high-quality.gguf";
        public const int StandardModelSize = 60_000;

        public TwoSets()
        {
            Source = new ScriptedModelSource(
                0, ("recognition.bin", 40_000), (StandardModel, StandardModelSize), (HighQualityModel, 2_621_440), ("voice.onnx", 30_000));
            Standard = Set("standard", StandardModel);
            HighQuality = Set("high-quality", HighQualityModel);
        }

        public ScriptedModelSource Source { get; }

        public LocalModelSet Standard { get; }

        public LocalModelSet HighQuality { get; }

        private readonly object told = new();

        public LocalModels Open(ScratchFolder data, LocalModelSet active)
        {
            var models = LocalModels.Open(data.Path, [Standard, HighQuality], active, Source.Send, Source.FreeSpace);
            models.SetChanged += _ =>
            {
                lock (told)
                {
                    Monitor.PulseAll(told);
                }
            };
            return models;
        }

        /// <summary>Waits until <paramref name="observed"/> holds, judged again at each change a store tells.</summary>
        public void WaitFor(Func<bool> observed, string description) => ObservedChange.Wait(told, observed, description);

        public void DownloadWhole(LocalModels models, LocalModelSet set)
        {
            Assert.Null(models.TryStartDownload(set));
            WaitFor(() => models.Download is { Outcome: not null } attempt && attempt.Target == set, "The download did not end.");
            Assert.Equal(LocalModelDownloadOutcome.Verified, models.Download!.Outcome);
            Assert.True(models.StateOf(set).IsReady);
        }

        private LocalModelSet Set(string id, string translation)
        {
            var other = translation == StandardModel ? HighQualityModel : StandardModel;
            var files = Source.Manifest.Files.Where(file => file.Name != other).ToList();
            return new(id, id, id, new LocalModelManifest(files, "recognition.bin", translation, "voice.onnx"));
        }
    }

    private sealed class ScriptedGraphics(PcGraphics? graphics) : IPcGraphicsProbe
    {
        public int Reads { get; private set; }

        public PcGraphics? Read()
        {
            Reads++;
            return graphics;
        }
    }
}

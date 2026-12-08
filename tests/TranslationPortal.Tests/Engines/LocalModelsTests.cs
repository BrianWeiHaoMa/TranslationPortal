using System.Net;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed class LocalModelsTests
{
    private const string Interrupted = "translation.gguf";
    private static readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> NoNetwork =
        (_, _) => throw new InvalidOperationException("Unexpected request.");

    [Fact]
    public void ADownloadReportsProgressToItsTotalAndEndsReady()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        Assert.Equal(new LocalModelsState(false, false, 2_691_440, null, null), models.State);
        var heard = new HeardStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        var running = heard.All.TakeWhile(state => state.ArrivedBytes is not null).Select(state => state.ArrivedBytes!.Value).ToList();
        Assert.Equal(0, running[0]);
        Assert.Equal(running.Order(), running);
        Assert.Contains(running, arrived => arrived > 40_000 && arrived < 40_000 + 2_621_440);
        Assert.Equal(2_691_440, running[^1]);
        Assert.Equal(new LocalModelsState(true, true, 2_691_440, null, null), models.State);
        Assert.Equal(models.State, heard.All[^1]);
        AssertFolderHoldsExactly(data, source, source.Names);
        Assert.Equal(models.State, Reopen(data, source).State);
        Assert.False(models.StartDownload());
    }

    [Fact]
    public void TheDownloadRequestsOnlyTheManifestsAddresses()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using (var models = LocalModels.Open(data.Path, source.Manifest, source.Send))
        {
            var heard = new HeardStates(models);
            models.StartDownload();
            heard.WaitUntilEnded();
        }

        Assert.Equal(source.Names.Select(ScriptedModelSource.Address), source.Requests.Select(request => request.Address));
        Assert.All(source.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.False(request.HasContent);
            Assert.Empty(request.Headers);
        });

        using var ready = LocalModels.Open(data.Path, source.Manifest, NoNetwork);
        Assert.True(ready.State.IsReady);
        Assert.False(ready.StartDownload());
        using var other = new HttpRequestMessage(HttpMethod.Get, "https://huggingface.co/example/models/resolve/main/recognition.bin");
        Assert.Throws<ArgumentException>(() => { _ = LocalModelTransport.SendAsync(other, source.Manifest, default, NoNetwork); });
    }

    [Fact]
    public void ReadinessIsPresenceUnderTheFinalNames()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var folder = Directory.CreateDirectory(Path.Combine(data.Path, "models")).FullName;
        foreach (var name in source.Names)
        {
            File.WriteAllBytes(source.Stored(data.Path, name), [1, 2, 3]);
        }

        using (var present = LocalModels.Open(data.Path, source.Manifest, NoNetwork))
        {
            Assert.Equal(new LocalModelsState(true, true, 2_691_440, null, null), present.State);
        }

        File.Delete(source.Stored(data.Path, Interrupted));
        File.WriteAllBytes(Path.Combine(folder, Interrupted + ".0123.download"), [1]);
        using var missing = LocalModels.Open(data.Path, source.Manifest, NoNetwork);
        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, null), missing.State);
    }

    [Fact]
    public void AFileOfAnotherRevisionIsNotPresentAndADownloadReplacesIt()
    {
        using var data = new ScratchFolder();
        var earlier = ScriptedModelSource.ThreeFiles(revision: 1);
        using (var models = LocalModels.Open(data.Path, earlier.Manifest, earlier.Send))
        {
            var heard = new HeardStates(models);
            models.StartDownload();
            heard.WaitUntilEnded();
            Assert.True(models.State.IsReady);
        }

        var later = ScriptedModelSource.ThreeFiles(revision: 2);
        using var updated = LocalModels.Open(data.Path, later.Manifest, later.Send);
        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, null), updated.State);
        var heardUpdate = new HeardStates(updated);
        Assert.True(updated.StartDownload());
        heardUpdate.WaitUntilEnded();

        Assert.True(updated.State.IsReady);
        AssertFolderHoldsExactly(data, later, later.Names);
    }

    [Fact]
    public async Task SourceStoppingInABodyLeavesTheFileUnnamedAndALaterDownloadCompletes()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);
        var hold = source.HoldInBody(Interrupted);

        models.StartDownload();
        await hold.Reached;
        heard.WaitUntilHeard(state => state.ArrivedBytes > 40_000 && state.ArrivedBytes <= 40_000 + hold.At);
        hold.Fail();
        heard.WaitUntilEnded();

        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, LocalModelDownloadFailure.Network), models.State);
        AssertInterruptedThenCompletes(data, source);
    }

    [Fact]
    public async Task CancelInABodyLeavesTheFileUnnamedAndALaterDownloadCompletes()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);
        var hold = source.HoldInBody(Interrupted);

        models.StartDownload();
        await hold.Reached;
        models.CancelDownload();
        heard.WaitUntilEnded();

        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, null), models.State);
        // Kept: the verified recognition model alone, never the translation model's temporary file the next download deletes.
        Assert.Single(Directory.GetFiles(Path.Combine(data.Path, "models"), "*" + LocalModelManifest.TemporaryEnding));
        Assert.Equal(40_000, models.KeptBytes);
        AssertInterruptedThenCompletes(data, source);
        Assert.Equal(2_691_440, models.KeptBytes);
    }

    [Fact]
    public async Task AbandonedStoreLeavesTheFileUnnamedAndALaterDownloadCompletes()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var abandoned = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var abandonedHeard = new HeardStates(abandoned);
        var hold = source.HoldInBody(Interrupted);
        abandoned.StartDownload();
        await hold.Reached;

        // Like a kill: the store is never closed and its temporary file stays open.
        AssertInterruptedThenCompletes(data, source);

        hold.Fail();
        abandonedHeard.WaitUntilEnded();
        abandoned.Dispose();
        Assert.Single(Directory.EnumerateFiles(Path.Combine(data.Path, "models"), "*.download"));
        using var models = Reopen(data, source);
        Assert.True(await models.RemoveAsync());
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(data.Path, "models")));
        Assert.Equal(new LocalModelsState(false, false, 2_691_440, null, null), models.State);
    }

    [Fact]
    public void RightSizeWrongBytesNeverTakesItsName()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var wrong = source.Bytes(Interrupted).ToArray();
        wrong[wrong.Length / 3] ^= 0x5A;
        source.Serve(Interrupted, wrong);

        AssertMismatchLeavesNotReady(data, source);
    }

    [Fact]
    public void ABodyLongerThanItsSizeNeverTakesItsName()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        source.Serve(Interrupted, [.. source.Bytes(Interrupted), 0, 1, 2]);

        AssertMismatchLeavesNotReady(data, source);
    }

    [Fact]
    public void EachFailureSaysItsCause()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);

        source.Answer(Interrupted, () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.Equal(LocalModelDownloadFailure.Network, models.State.Failure);

        source.Answer(Interrupted, () => throw new HttpRequestException("No route."));
        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.Equal(LocalModelDownloadFailure.Network, models.State.Failure);

        using (data.DenyCreatingFiles("models"))
        {
            Assert.True(models.StartDownload());
            heard.WaitUntilEnded();
            Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, LocalModelDownloadFailure.Disk), models.State);
        }

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.Equal(new LocalModelsState(true, true, 2_691_440, null, null), models.State);
    }

    [Fact]
    public async Task RemovingAfterADownloadAndAfterACancelEmptiesTheFolder()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);
        models.StartDownload();
        heard.WaitUntilEnded();

        Assert.True(await models.RemoveAsync());
        AssertRemoved(data, source, models);

        var hold = source.HoldInBody(Interrupted);
        models.StartDownload();
        await hold.Reached;
        models.CancelDownload();
        heard.WaitUntilEnded();
        var folder = Path.Combine(data.Path, "models");
        Assert.True(File.Exists(source.Stored(data.Path, "recognition.bin")));
        Assert.Single(Directory.EnumerateFiles(folder, source.StoredName(Interrupted) + ".*.download"));

        Assert.True(await models.RemoveAsync());
        AssertRemoved(data, source, models);
    }

    [Fact]
    public async Task RemovingDuringADownloadEndsItFirst()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var hold = source.HoldInBody(Interrupted);
        models.StartDownload();
        await hold.Reached;

        Assert.True(await models.RemoveAsync());
        hold.Release();

        AssertRemoved(data, source, models);
        Assert.Equal(source.Names.Take(2).Select(ScriptedModelSource.Address), source.Requests.Select(request => request.Address));
    }

    [Fact]
    public async Task ARefusedRemovalSaysSo()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);
        models.StartDownload();
        heard.WaitUntilEnded();
        var held = source.Stored(data.Path, Interrupted);

        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(await models.RemoveAsync());
            Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, LocalModels.RemovalRefused), models.State);
            heard.WaitUntilHeard(models.State);
            Assert.Equal(held, Assert.Single(Directory.EnumerateFiles(Path.Combine(data.Path, "models"))));
            Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, null), Reopen(data, source).State);
        }

        Assert.True(await models.RemoveAsync());
        AssertRemoved(data, source, models);
    }

    [Fact]
    public async Task WhatIsSaidWhileDownloadingMatchesTheFolder()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);
        var hold = source.HoldInBody("recognition.bin");

        models.StartDownload();
        await hold.Reached;
        Assert.True(models.State.IsOnDisk);
        hold.Release();
        heard.WaitUntilEnded();

        var whole = heard.All.Single(state => state.ArrivedBytes == 2_691_440);
        Assert.True(whole.IsReady);
    }

    [Fact]
    public void ClosingFromAListenerDoesNotWaitOnItself()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var closed = new ManualResetEventSlim();
        models.Changed += state =>
        {
            if (state.IsReady)
            {
                models.Dispose();
                closed.Set();
            }
        };

        models.StartDownload();

        Assert.True(closed.Wait(TimeSpan.FromSeconds(5)), "Closing from a listener waited on its own download.");
    }

    [Fact]
    public void ARetryFromAListenerIsToldAfterTheFailureItAnswers()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        source.Answer("recognition.bin", () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var retried = 0;
        models.Changed += state =>
        {
            if (state.Failure is not null && Interlocked.Exchange(ref retried, 1) == 0)
            {
                models.StartDownload();
            }
        };
        var heard = new HeardStates(models);

        models.StartDownload();
        heard.WaitUntilEnded();
        heard.WaitUntilEnded();

        var started = new LocalModelsState(false, false, 2_691_440, 0, null);
        Assert.Equal(
            [started, started with { ArrivedBytes = null, Failure = LocalModelDownloadFailure.Network }, started],
            heard.All.Take(3));
        Assert.True(heard.All[^1].IsReady);
    }

    [Fact]
    public async Task ClosingEndsARunningDownloadPromptly()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var hold = source.HoldInBody(Interrupted);
        models.StartDownload();
        await hold.Reached;

        // Times out if closing waits on the held body.
        await Task.Run(models.Dispose).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(models.State.IsReady);
        Assert.Null(models.State.ArrivedBytes);
        Assert.False(models.StartDownload());
        Assert.False(File.Exists(source.Stored(data.Path, Interrupted)));
        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, null), Reopen(data, source).State);
    }

    private static LocalModels Reopen(ScratchFolder data, ScriptedModelSource source) => LocalModels.Open(data.Path, source.Manifest, NoNetwork);

    private static void AssertInterruptedThenCompletes(ScratchFolder data, ScriptedModelSource source)
    {
        var folder = Path.Combine(data.Path, "models");
        Assert.True(File.Exists(source.Stored(data.Path, "recognition.bin")));
        Assert.False(File.Exists(source.Stored(data.Path, Interrupted)));
        Assert.False(File.Exists(source.Stored(data.Path, "voice.onnx")));
        Assert.Single(Directory.EnumerateFiles(folder, source.StoredName(Interrupted) + ".*.download"));

        using var fresh = LocalModels.Open(data.Path, source.Manifest, source.Send);
        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, null), fresh.State);
        var heard = new HeardStates(fresh);
        Assert.True(fresh.StartDownload());
        heard.WaitUntilEnded();
        Assert.Equal(new LocalModelsState(true, true, 2_691_440, null, null), fresh.State);
        foreach (var name in source.Names)
        {
            Assert.Equal(source.Bytes(name), File.ReadAllBytes(source.Stored(data.Path, name)));
        }
    }

    private static void AssertMismatchLeavesNotReady(ScratchFolder data, ScriptedModelSource source)
    {
        using var models = LocalModels.Open(data.Path, source.Manifest, source.Send);
        var heard = new HeardStates(models);
        models.StartDownload();
        heard.WaitUntilEnded();

        Assert.Equal(new LocalModelsState(false, true, 2_691_440, null, LocalModelDownloadFailure.Mismatch), models.State);
        Assert.False(File.Exists(source.Stored(data.Path, Interrupted)));
        Assert.False(Reopen(data, source).State.IsReady);
    }

    private static void AssertRemoved(ScratchFolder data, ScriptedModelSource source, LocalModels models)
    {
        var removed = new LocalModelsState(false, false, 2_691_440, null, null);
        Assert.Equal(removed, models.State);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(data.Path, "models")));
        Assert.Equal(removed, Reopen(data, source).State);
    }

    private static void AssertFolderHoldsExactly(ScratchFolder data, ScriptedModelSource source, IEnumerable<string> names)
    {
        var folder = Path.Combine(data.Path, "models");
        Assert.Equal(names.Select(source.StoredName).Order(), Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order());
        foreach (var name in names)
        {
            Assert.Equal(source.Bytes(name), File.ReadAllBytes(source.Stored(data.Path, name)));
        }
    }

    /// <summary>Every state a store told its listeners, in order.</summary>
    private sealed class HeardStates
    {
        private readonly object gate = new();
        private readonly List<LocalModelsState> states = [];
        private int waited;

        public HeardStates(LocalModels models) => models.Changed += state =>
        {
            lock (gate)
            {
                states.Add(state);
                Monitor.PulseAll(gate);
            }
        };

        public IReadOnlyList<LocalModelsState> All
        {
            get
            {
                lock (gate)
                {
                    return [.. states];
                }
            }
        }

        public void WaitUntilHeard(LocalModelsState expected) =>
            ObservedChange.Wait(gate, () => states.Count > 0 && states[^1] == expected, "The listeners were not told the state.");

        public void WaitUntilHeard(Func<LocalModelsState, bool> told) =>
            ObservedChange.Wait(gate, () => states.Any(told), "The listeners were not told such a state.");

        /// <summary>Waits until the next download heard since the last wait has ended.</summary>
        public void WaitUntilEnded()
        {
            ObservedChange.Wait(gate, () => NextEnd() >= 0, "The download did not end.");
            lock (gate)
            {
                waited = NextEnd() + 1;
            }
        }

        // The index of the first state told after a running one since the last wait that has no download running.
        private int NextEnd()
        {
            var running = states.FindIndex(waited, state => state.ArrivedBytes is not null);
            return running < 0 ? -1 : states.FindIndex(running, state => state.ArrivedBytes is null);
        }
    }
}

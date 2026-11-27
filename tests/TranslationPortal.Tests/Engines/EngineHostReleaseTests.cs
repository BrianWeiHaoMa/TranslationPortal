using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The local engine's release with the real engine host (T2 until measured, the G5 entry): the host process ends and none
/// replaces it, the next preparation loads the models in a new host, and a release after <see cref="LocalEngine.Shutdown"/>
/// does nothing.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostReleaseTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);
    // A replaced host is started from the exit handler at once; this long without one shows none was.
    private static readonly TimeSpan NoReplacementWithin = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task A_release_ends_the_serving_host_none_replaces_it_and_the_next_prepare_loads_a_new_one_that_serves()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();

        local.Engine.Release();

        Assert.True(RealLocalEngine.Ends(first, Generous));
        Assert.False(SpinWait.SpinUntil(() => RealLocalEngine.Hosts().Count > 0, NoReplacementWithin), "A host started after the release.");

        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var second = RealLocalEngine.OneHost(not: first);
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        Assert.Equal([second], RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_step_after_a_release_loads_a_new_host_for_itself()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(first, Generous));

        // An utterance that began with the earlier stamp after the release is served by the local engine.
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        RealLocalEngine.OneHost(not: first);
    }

    [Fact]
    public async Task An_abandoned_preparation_reaching_the_load_after_its_release_starts_no_host()
    {
        var host = new LocalEngineHost(RealLocalEngine.HostPath, RealEngineHost.TestModel, null, () => { });
        try
        {
            using var abandon = new CancellationTokenSource();
            await abandon.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Prepare(abandon.Token));

            Assert.Empty(RealLocalEngine.Hosts());
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task A_release_after_shutdown_starts_and_ends_nothing()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        local.Engine.Shutdown();
        Assert.True(RealLocalEngine.Ends(first, Generous));

        local.Engine.Release();

        Assert.Equal(StepFailure.EngineStopped, await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Empty(RealLocalEngine.Hosts());
    }
}

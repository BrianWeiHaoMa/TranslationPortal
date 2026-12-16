using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Where the local models run reaches the page when a load of the real engine host settles, though nothing about the
/// model files changed, on this PC with no NVIDIA driver (Composition Engines, R6, P5).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalModelsRunningOnTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public void A_settled_load_sends_where_the_models_run_and_nothing_is_said_before_it()
    {
        // Hidden start spawns no host at launch (T2), so runningOn stays unset until the first switch loads models.
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path), startHidden: true);
        app.MakeEverythingPresent();
        app.PageLoaded();
        var before = Latest(app);
        Assert.True((bool)before["ready"]!);
        Assert.Null(before["runningOn"]);
        var sentBefore = Messages(app).Count;

        // Translating needs the local engine prepared: its host loads the models.
        Assert.True((bool)app.PageAsks("translating", 91)["accepted"]!);
        JsonObject? settled = null;
        Assert.True(SpinWait.SpinUntil(() => (string?)(settled = Latest(app))["runningOn"] is not null, Generous), settled?.ToJsonString());

        Assert.Equal("processor-no-card", (string?)settled!["runningOn"]);
        Assert.True(Messages(app).Count > sentBefore);
        Assert.Equal(before["keptBytes"]!.GetValue<long>(), settled["keptBytes"]!.GetValue<long>());
    }

    [Fact]
    public void Normal_startup_with_ready_local_models_loads_and_sends_where_the_models_run()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path));
        app.MakeEverythingPresent();
        app.PageLoaded();

        JsonObject? settled = null;
        Assert.True(SpinWait.SpinUntil(() => (string?)(settled = Latest(app))["runningOn"] is not null, Generous), settled?.ToJsonString());
        Assert.Equal("processor-no-card", (string?)settled!["runningOn"]);
        Assert.Equal("off", app.Mode);
    }
}

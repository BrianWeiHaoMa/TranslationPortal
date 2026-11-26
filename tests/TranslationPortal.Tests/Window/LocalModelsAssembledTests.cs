using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The local models' download and removal from the page through the composed app, the real local engine and its real
/// host over whisper.cpp's model-format file for tests (G2, G21, State Models).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalModelsAssembledTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public void A_download_from_the_page_ends_the_engine_lack_and_translating_is_then_accepted()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path, present: false));
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);
        Assert.Contains("engine-not-ready", Lacks(app.View), StringComparison.Ordinal);
        Assert.False((bool)app.PageAsks("translating", 1)["accepted"]!);

        Assert.True(Ask(app, "download-local-models", 2));
        WaitFor(app, state => (bool)state["ready"]!);
        app.WaitForView(view => Lacks(view) == "[]");

        Assert.True((bool)app.PageAsks("translating", 3)["accepted"]!);
        WaitForTranslating(app);
        RealLocalEngine.OneHost();
    }

    [Fact]
    public void Remove_from_the_page_while_translating_ends_the_host_deletes_the_files_and_turns_translating_off_naming_the_lack()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => RealLocalEngine.OpenModels(path));
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        WaitForTranslating(app);
        var host = RealLocalEngine.OneHost();

        // The answer comes once the removal has been told and Directions has handled the engine no longer being ready.
        Assert.True(Ask(app, "remove-local-models", 2));
        Assert.True(RealLocalEngine.Ends(host, TimeSpan.Zero), "The removal left the engine host running.");
        Assert.Empty(RealLocalEngine.Hosts());
        Assert.Empty(Directory.GetFiles(Path.Combine(storage.Path, "models")));
        var state = WaitFor(app, told => !(bool)told["removing"]!);
        Assert.False((bool)state["ready"]!);
        Assert.False((bool)state["onDisk"]!);
        Assert.Equal("off", app.Mode);
        Assert.Contains("engine-not-ready", Lacks(app.View), StringComparison.Ordinal);
    }

    // The switch takes effect once the real host has loaded the model, which can take seconds while other checks run.
    private static void WaitForTranslating(AppRig app) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            app.Settle();
            return app.Mode == "translating";
        }, Generous), $"Mode {app.Mode}.");

    private static string Lacks(JsonObject view) => view["outgoing"]!["translatingLacks"]!.ToJsonString();
}

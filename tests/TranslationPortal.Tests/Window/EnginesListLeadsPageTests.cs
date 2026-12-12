using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Each lead that ends in Engines opens the detail of the engine it is about and puts the focus on its control inside the
/// window, though another engine's detail was the one last shown (G21: what the user does to resume), followed with a real
/// pointer from Session and from Engines itself at `1280 × 800` and `800 × 580`.
/// </summary>
public sealed class EnginesListLeadsPageTests
{
    private const long Total = 3_000_000;
    private static readonly string KeyStored = EngineMessages.CloudKey(EngineName.Gemini, GeminiKeyStatus.Saved("synthetic-lead-key-L4L4", true), false, null);
    private static readonly string NoKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);
    private static readonly string LocalNotDownloaded = WindowMessages.LocalModels(new LocalModelsState(false, false, Total, null, null), removing: false);

    public static TheoryData<int, int, string> SizesAndPlaces => new()
    {
        { 1280, 800, "nav-session" },
        { 1280, 800, "nav-engines" },
        { 800, 580, "nav-session" },
        { 800, 580, "nav-engines" },
    };

    [Theory]
    [MemberData(nameof(SizesAndPlaces))]
    public void Go_to_fix_for_a_missing_key_lands_on_that_providers_key_field(int width, int height, string from)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        // Gemini stays chosen without a key, as an imported file can leave it.
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        Assert.False((bool)app.PageAsks("translating", 43)["accepted"]!);
        app.Settle();
        var landed = Follow(width, height, [.. app.Sent.Select(Deliver), Deliver(NoKey)], from,
            "button[data-fix-lack=\"engine-not-ready\"]");
        Assert.Equal(("gemini-key", true, true), landed);
    }

    [Theory]
    [MemberData(nameof(SizesAndPlaces))]
    public void The_lead_for_a_language_the_engine_lacks_lands_on_the_offering_engines_Select(int width, int height, string from)
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var created = app.PageAsks(901, "create-profile", new JsonObject { ["name"] = "Seoul friends", ["userLanguage"] = "ko", ["callLanguage"] = "en", ["context"] = "" });
        Assert.True((bool)created["accepted"]!, (string?)created["reason"]);
        var korean = app.Settings.Current.Profiles.Single(profile => profile.Name == "Seoul friends");
        Assert.True((bool)app.PageAsks(902, "select-profile", new JsonObject { ["id"] = korean.Id })["accepted"]!);
        Assert.False((bool)app.PageAsks("translating", 906)["accepted"]!);
        app.Settle();
        var landed = Follow(width, height, [.. app.Sent.Select(Deliver), Deliver(KeyStored)], from,
            "button[data-fix-lack=\"engine-language\"]");
        Assert.Equal(("select-gemini", true, true), landed);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Use_Gemini_in_the_setup_list_lands_on_its_key_field(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        var landed = Follow(width, height, [.. app.Sent.Select(Deliver), Deliver(NoKey)], "nav-session", "#use-gemini-from-setup");
        Assert.Equal(("gemini-key", true, true), landed);
    }

    [Theory]
    [MemberData(nameof(SizesAndPlaces))]
    public void The_fallback_banners_Replace_key_lands_on_the_key_field(int width, int height, string from)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var view = app.View.DeepClone().AsObject();
        view["engine"]!["name"] = "gemini";
        view["engine"]!["label"] = "Gemini";
        view["engine"]!["savedName"] = "gemini";
        var failed = WindowMessages.Entry(new TranscriptEntry(1, 3, Direction.Outgoing, "こんにちは", null, UtteranceOutcome.Failed,
            new StepFailure(FailureCause.KeyRejected, "The step failed."), Engine: EngineName.Gemini));
        var landed = Follow(width, height, [.. app.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalNotDownloaded), Deliver(view.ToJsonString()), Deliver(failed)],
            from, "#engine-fallback-fix");
        Assert.Equal(("gemini-key", true, true), landed);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_Engine_chip_and_setup_Next_leave_a_missing_cloud_key_field_in_view_and_focused(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.PageLoaded();
        app.Settle();
        var devicesMissing = app.Sent.Select(Deliver).ToList();
        app.MakeHeadphonesPresent();
        app.Settle();
        var onlyEngineMissing = app.View.ToJsonString();

        OperateAtCssViewport(width, height, [.. devicesMissing, Deliver(NoKey)], "", page =>
        {
            void AssertKeyVisibleAndFocused()
            {
                var info = page.Evaluate<bool[]>(
                    "(() => { const f = document.activeElement; const box = f.getBoundingClientRect();"
                    + " const head = f.closest('.engine-card')?.querySelector('.card-head')?.getBoundingClientRect();"
                    + " return [f?.id === 'gemini-key', box.width > 0 && box.top >= 0 && box.bottom <= innerHeight && box.left >= 0 && box.right <= innerWidth,"
                    + " !head || box.top >= head.bottom - 1]; })()");
                Assert.True(info[0], "Focus did not land on #gemini-key.");
                Assert.True(info[1], "#gemini-key landed outside the viewport.");
                Assert.True(info[2], "#gemini-key landed behind the sticky card head.");
            }

            // Header Engine chip -> unready Gemini.
            page.ClickId("engine-chip");
            page.ClickId("engine-menu-gemini");
            AssertKeyVisibleAndFocused();

            // Setup strip's Next from Audio after fixing devices.
            page.ClickId("nav-session");
            page.ClickId("setup-devices");
            page.Deliver(onlyEngineMissing);
            page.ClickId("setup-return-next");
            AssertKeyVisibleAndFocused();
            return true;
        });
    }

    // With the local engine's detail the one last shown, `from` in sight, the first lead in sight matching `lead` clicked
    // with the pointer: the focused control, whether it lies inside the window, and whether its detail is the one shown.
    // Session names an engine's lack in its setup list's Engine row, whose button is the lead there.
    private static (string Focused, bool InWindow, bool DetailShown) Follow(int width, int height, PageStep[] steps, string from, string lead) =>
        OperateAtCssViewport(width, height, [.. steps, Click("nav-engines"), Click("local-engine-row"), Click(from)], "", page =>
        {
            var selector = from == "nav-session" && lead.StartsWith("button[data-fix-lack", StringComparison.Ordinal) ? "#setup-engine" : lead;
            var middle = page.Evaluate<double[]>("(() => { const button = [...document.querySelectorAll(" + System.Text.Json.JsonSerializer.Serialize(selector)
                + ")].find((item) => item.getClientRects().length); button.scrollIntoView({ block: 'nearest' }); const box = button.getBoundingClientRect();"
                + " return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Move(middle[0], middle[1]);
            page.Press(middle[0], middle[1]);
            page.Release(middle[0], middle[1]);
            return (page.Evaluate<string>("document.activeElement?.id ?? ''"),
                page.Evaluate<bool>("""
                    (() => { const box = document.activeElement.getBoundingClientRect();
                      return box.width > 0 && box.top >= 0 && box.left >= 0 && box.bottom <= innerHeight && box.right <= innerWidth; })()
                    """),
                page.Evaluate<bool>("(() => { const card = document.activeElement.closest('.engine-card'); return !!card && !card.hidden"
                    + " && [...document.querySelectorAll('.engine-card')].filter((item) => !item.hidden).length === 1; })()"));
        });
}

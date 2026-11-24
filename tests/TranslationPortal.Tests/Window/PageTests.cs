using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The page's shipped files in headless Edge, given the very message text the host sent over the app's composition
/// (Composition Window: "The page shows only what it was sent"; G1, G6).
/// </summary>
public sealed class PageTests
{
    [Fact]
    public void From_a_fresh_start_the_page_says_it_has_loaded_and_shows_off_and_the_local_engine()
    {
        using var rig = new AppRig(withCable: false);
        rig.PageLoaded();

        var page = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal("""{"type":"loaded"}""", page.Posted[0]);
        Assert.Equal(["off"], page.ModesPressed());
        Assert.Equal("Local engine", page.TextOf("engine-name"));
        Assert.Equal("Local", page.TextOf("engine-kind"));
        Assert.True(page.IsHidden("refusal"));
    }

    [Fact]
    public void A_switch_clicked_while_something_lacks_is_refused_and_the_page_shows_the_reason_and_still_off()
    {
        using var rig = new AppRig(withCable: false);
        rig.PageLoaded();

        var clicked = Run([.. rig.Sent.Select(Deliver), ClickMode("translating")]);
        Assert.Equal(["off"], clicked.ModesPressed());
        var intent = Assert.Single(clicked.Posted, message => message.Contains("\"intent\"", StringComparison.Ordinal));
        rig.PageSays(intent);

        var answered = Run([.. rig.Sent.Select(Deliver)]);

        var answer = rig.Sent[^1];
        Assert.Contains("\"accepted\":false", answer, StringComparison.Ordinal);
        Assert.Equal(["off"], answered.ModesPressed());
        Assert.False(answered.IsHidden("refusal"));
        Assert.Contains("virtual microphone", answered.TextOf("refusal"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_switch_made_by_a_key_with_no_intent_changes_what_the_page_shows()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();

        rig.Tap(KeyboardKey.F9);
        var page = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal(["translating"], page.ModesPressed());
        Assert.Contains("call hears the translation", page.TextOf("outgoing-now"), StringComparison.Ordinal);
        Assert.DoesNotContain(page.Posted, message => message.Contains("\"intent\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Translating_with_the_original_volume_above_silent_says_the_call_hears_the_users_own_voice()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();

        rig.Tap(KeyboardKey.F9);
        var page = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal(["translating"], page.ModesPressed());
        Assert.Contains("your own voice", page.TextOf("outgoing-now"), StringComparison.Ordinal);
    }

    [Fact]
    public void With_the_cloud_engine_selected_the_page_says_it_is_cloud()
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.PageLoaded();

        var page = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal("Gemini", page.TextOf("engine-name"));
        Assert.Equal("Cloud", page.TextOf("engine-kind"));
    }
}

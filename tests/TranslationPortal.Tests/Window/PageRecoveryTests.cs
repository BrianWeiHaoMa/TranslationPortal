using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The page's process failing (G18: "If the main window fails, it shows the whole transcript again once it recovers,
/// including what was voiced while it could not"; the G18 entry: "Window loads the page again and Directions sends the
/// state and every entry again; an utterance whose entry is not acknowledged waits"), injected where the host learns of
/// it, through the app's composition on stand-ins and the page's files in headless Edge.
/// </summary>
public sealed class PageRecoveryTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData("nav-session")]
    [InlineData("nav-audio-devices")]
    [InlineData("nav-engines")]
    public void After_the_page_fails_it_is_loaded_again_and_only_a_visible_replay_releases_a_waiting_clip(string openView)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);

        // The first utterance's text is acknowledged before the failure; the clip comes after it.
        rig.Hold();
        rig.Steps.EndRecognize("一つ目");
        rig.Steps.EndTranslate("The first");
        rig.Acknowledge(1);

        rig.PageFails();
        Assert.Equal(1, rig.LoadsAsked);
        var sentBeforeLoad = rig.Sent.Count;

        rig.Steps.EndSynthesize();
        rig.Advance(Second);
        var firstClipFrames = rig.ClipFrames().Count;
        Assert.True(firstClipFrames > 0, "The acknowledged utterance was not voiced while the page was failed.");

        // The second is translated while the page is failed: nothing of it reaches the call.
        rig.Hold();
        rig.Steps.EndRecognize("二つ目");
        rig.Steps.EndTranslate("The second");
        rig.Steps.EndSynthesize();
        rig.Advance(2 * Second);
        Assert.Equal(firstClipFrames, rig.ClipFrames().Count);
        Assert.Equal(sentBeforeLoad, rig.Sent.Count);

        rig.PageLoaded();

        // The hotkeys' and the import's states are replayed beside Directions' view and entries; this check follows those.
        var resent = rig.Sent.Skip(sentBeforeLoad).Select(text => JsonNode.Parse(text)!)
            .Where(message => (string?)message["type"] is not (HotkeyMessages.HotkeysType or SettingsImportMessages.ImportType)).ToList();
        Assert.Equal(WindowMessages.ViewType, (string)resent[0]["type"]!);
        Assert.Equal("translating", (string)resent[0]["outgoing"]!["mode"]!);
        var entries = resent.Where(message => (string)message["type"]! == WindowMessages.EntryType).ToList();
        Assert.Equal([1, 2], entries.Select(entry => (int)entry["number"]!));
        Assert.Equal("voiced", (string?)entries[0]["outcome"]);
        Assert.Equal("The second", (string?)entries[1]["translated"]);
        Assert.Null(entries[1]["outcome"]);
        Assert.Equal(firstClipFrames, rig.ClipFrames().Count);

        // The page loaded again shows both and acknowledges each; its acknowledgment of the second releases that clip.
        var page = Run([Click(openView), .. rig.Sent.Skip(sentBeforeLoad).Select(Deliver)]);
        Assert.Equal([1, 2], page.RowNumbers());
        Assert.Equal("Voiced", page.TextOf("entry-1-outcome"));
        Assert.Equal("The second", page.TextOf("entry-2-translated"));
        var acknowledgments = page.Posted.Select((text, index) => (Text: text, Index: index))
            .Where(post => post.Text.Contains("\"acknowledged\"", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, acknowledgments.Length);
        Assert.Contains("The first", page.ShownWhenPosted[acknowledgments[0].Index], StringComparison.Ordinal);
        Assert.Contains("The second", page.ShownWhenPosted[acknowledgments[1].Index], StringComparison.Ordinal);
        rig.PageSays(acknowledgments[0].Text);
        rig.PageSays(acknowledgments[1].Text);

        rig.Advance(Second);
        Assert.True(rig.ClipFrames().Count > firstClipFrames, "The second clip did not reach the call once the page acknowledged it.");
        Assert.Equal("voiced", (string?)rig.Entry(2)["outcome"]);
    }

    [Fact]
    public void An_entry_revised_while_the_page_loads_is_neither_lost_nor_shown_stale()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        rig.Hold();
        rig.Steps.EndRecognize("一つ目");

        rig.PageFails();
        var sentBeforeLoad = rig.Sent.Count;

        // The page says it has loaded, and a revision is made as Directions answers: both come from its one thread, in order.
        rig.WindowThread.Run(() => rig.Host.Receive("""{"type":"loaded"}"""));
        rig.Steps.EndTranslate("The first");
        rig.Settle();

        var page = Run([.. rig.Sent.Skip(sentBeforeLoad).Select(Deliver)]);
        Assert.Equal([1], page.RowNumbers());
        Assert.Equal("The first", page.TextOf("entry-1-translated"));
        Assert.Equal("一つ目", page.TextOf("entry-1-recognized"));
    }
}

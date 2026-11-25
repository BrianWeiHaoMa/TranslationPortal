using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class ConversationLengthTests
{
    private const string General = "nav-general";
    private const string Length = "recent-conversation-length";
    private static readonly ConversationTurn First = new(Direction.Outgoing, "柚子を取って。", "Fetch the yuzu.");
    private static readonly ConversationTurn Second = new(Direction.Outgoing, "紅茶もお願い。", "Tea as well, please.");
    private static readonly ConversationTurn Third = new(Direction.Outgoing, "紫のカップに。", "In the purple cup.");
    private static readonly ConversationTurn AtZero = new(Direction.Outgoing, "砂糖は要らない。", "Skip the sugar.");

    [Fact]
    public void Shrinking_changes_the_next_request_without_changing_the_one_already_open()
    {
        using var app = StartCall();
        Voice(app, First);
        Voice(app, Second);
        Voice(app, Third);
        var alreadyIssued = RequestTranslation(app);
        Assert.Equal([First, Second, Third], alreadyIssued.Conversation);

        var saved = SetLength(app, 1);
        Assert.True((bool)Answer(app, 1)["accepted"]!);
        Assert.Equal("1", saved.SelectedValues[Length]);
        Assert.Equal([First, Second, Third], alreadyIssued.Conversation);
        FailOpenTranslation(app);

        Assert.Equal([Third], RequestTranslation(app).Conversation);
        FailOpenTranslation(app);
        SetLength(app, 20, id: 2);

        Assert.Equal([Third], RequestTranslation(app).Conversation);
        Assert.Equal([First, Second, Third], alreadyIssued.Conversation);
    }

    [Fact]
    public void Zero_forgets_turns_as_they_voice_and_is_restored_after_restart()
    {
        using var storage = new ScratchFolder();
        using (var app = StartCall(storage))
        {
            Voice(app, First);
            Assert.Equal("0", SetLength(app, 0).SelectedValues[Length]);
            Assert.Empty(Voice(app, AtZero).Conversation);
            Assert.Equal("voiced", (string?)app.Entry(2)["outcome"]);

            SetLength(app, 20, id: 2);
            Assert.Empty(Voice(app, Second).Conversation);
            SetLength(app, 0, id: 3);

            var settingsPath = storage.File(SettingsStore.FileName);
            Assert.Equal(settingsPath, Assert.Single(Directory.GetFileSystemEntries(storage.Path)));
            var saved = File.ReadAllBytes(settingsPath);
            var document = JsonNode.Parse(saved)!;
            Assert.Equal(0, (int)document["recentConversationLength"]!);
            // Check decoded JSON as well so escaping a synthetic source would not hide a stored copy.
            var decoded = document.ToJsonString(new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            foreach (var turn in new[] { First, Second, AtZero })
            {
                Assert.DoesNotContain(turn.RecognizedText, decoded, StringComparison.Ordinal);
                Assert.DoesNotContain(turn.TranslatedText!, decoded, StringComparison.Ordinal);
            }
        }

        using var restarted = new AppRig(storage: storage) { AcknowledgeEachEntry = true };
        restarted.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName);
        restarted.Local.SetReady(true);
        restarted.PageLoaded();
        var page = RunAtSize(800, 560, Show(restarted), Click(General), RevealNearest(Length));
        Assert.Equal("0", page.SelectedValues[Length]);
        Assert.Empty(restarted.EntriesSent);
        Assert.Equal("off", restarted.Mode);

        Assert.True((bool)restarted.PageAsks("translating", id: 9)["accepted"]!);
        Assert.Empty(Voice(restarted, Third).Conversation);
        SetLength(restarted, 2);
        Assert.Empty(RequestTranslation(restarted).Conversation);
    }

    [Fact]
    public void A_denied_replacement_keeps_the_confirmed_control_and_live_turns()
    {
        using var storage = new ScratchFolder();
        using var app = StartCall(storage);
        SetLength(app, 2);
        Voice(app, First);
        Voice(app, Second);
        var path = storage.File(SettingsStore.FileName);
        var bytes = File.ReadAllBytes(path);

        PageRun refused;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            refused = SetLength(app, 1, id: 2, accepted: false);
        }

        Assert.Equal("2", refused.SelectedValues[Length]);
        Assert.Contains("could not be saved", refused.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Equal(2, SettingsStore.Open(storage.Path).Current.RecentConversationLength);

        var replayAt = app.Sent.Count;
        app.PageFails();
        app.PageLoaded();
        var reloaded = RunAtSize(800, 560, [.. app.Sent.Skip(replayAt).Select(Deliver), Click(General), RevealNearest(Length)]);
        Assert.Equal("2", reloaded.SelectedValues[Length]);
        Assert.Contains("could not be saved", reloaded.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Equal("Voiced", reloaded.TextOf("entry-1-outcome"));
        Assert.Equal("Voiced", reloaded.TextOf("entry-2-outcome"));
        Assert.Equal([First, Second], RequestTranslation(app).Conversation);
        FailOpenTranslation(app);

        var retried = SetLength(app, 1, id: 3);
        Assert.Equal("1", retried.SelectedValues[Length]);
        Assert.DoesNotContain("save-feedback", retried.VisibleIds);
        Assert.Equal([Second], RequestTranslation(app).Conversation);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"value":1}""")]
    [InlineData("""{"value":"1","extra":"1"}""")]
    [InlineData("""{"value":"1.5"}""")]
    [InlineData("""{"value":"1\u0000"}""")]
    [InlineData("""{"value":"-1"}""")]
    [InlineData("""{"value":"21"}""")]
    [InlineData("""{"value":"2147483648"}""")]
    public void Invalid_length_intents_do_not_change_the_confirmed_setting_or_turns(string arguments)
    {
        using var app = StartCall();
        Voice(app, First);
        Voice(app, Second);
        var confirmed = app.View;

        app.PageSays($$$"""{"type":"intent","id":1,"name":"set-recent-conversation-length","arguments":{{{arguments}}}}""");

        Assert.False((bool)Answer(app, 1)["accepted"]!);
        Assert.True(JsonNode.DeepEquals(confirmed, app.View));
        Assert.Equal([First, Second], RequestTranslation(app).Conversation);
    }

    private static AppRig StartCall(ScratchFolder? storage = null)
    {
        var app = new AppRig(storage: storage) { AcknowledgeEachEntry = true };
        try
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            Assert.True((bool)app.PageAsks("translating", id: 9)["accepted"]!);
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static PageRun SetLength(AppRig app, int length, long id = 1, bool accepted = true)
    {
        var at = app.Sent.Count;
        var previous = app.View;
        var savedValue = ((int)previous["recentConversation"]!["length"]!).ToString(CultureInfo.InvariantCulture);
        PageStep[] change = [Deliver(previous.ToJsonString()), Click(General),
            RevealNearest(Length), ChooseOption(Length, length.ToString(CultureInfo.InvariantCulture)),
            Click("nav-session"), Click(General)];
        var editing = RunAtSize(800, 560, change);
        Assert.Equal(savedValue, editing.SelectedValues[Length]);
        var request = JsonNode.Parse(Assert.Single(Intents(editing)))!.AsObject();
        var pageId = (long)request["id"]!;
        request["id"] = id;
        app.PageSays(request.ToJsonString());
        Assert.Equal(accepted, (bool)Answer(app, id)["accepted"]!);

        // A success has to follow the view with the corrected value, before the next hold is submitted.
        var replies = app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var answer = replies.FindIndex(message => (string?)message["type"] == WindowMessages.AnswerType
            && (long)message["id"]! == id);
        Assert.True(answer >= 0);
        if (accepted)
        {
            var view = replies.FindIndex(message => (string?)message["type"] == WindowMessages.ViewType
                && (int)message["recentConversation"]!["length"]! == length);
            Assert.InRange(view, 0, answer - 1);
        }

        replies[answer]["id"] = pageId;
        var completed = RunAtSize(800, 560, [.. change, .. replies.Select(message => Deliver(message.ToJsonString())), RevealNearest(Length)]);
        Assert.False(completed.IsDisabled(Length));
        return completed;
    }

    private static TranslateGiven Voice(AppRig app, ConversationTurn turn)
    {
        var entryCount = app.EntriesSent.Select(entry => (int)entry["number"]!).DefaultIfEmpty().Max();
        app.Hold();
        app.Steps.EndRecognize(turn.RecognizedText);
        var request = app.Steps.EndTranslate(turn.TranslatedText!);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.Entry(entryCount + 1)["outcome"]);
        return request;
    }

    private static TranslateGiven RequestTranslation(AppRig app)
    {
        app.Hold();
        app.Steps.EndRecognize("それから？");
        return Assert.IsType<TranslateGiven>(app.Steps.OpenStep<TranslateGiven>().Given);
    }

    private static void FailOpenTranslation(AppRig app) =>
        app.Steps.FailStep<TranslateGiven>(FailureCause.EngineError, "The translation step failed.");
}

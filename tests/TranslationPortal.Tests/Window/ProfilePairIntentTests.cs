using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The page's pick for one direction (G16): with a separate profile for Incoming, choosing the Outgoing one never moves
/// Incoming, in what is saved and in what the next utterance of each direction is translated under.
/// </summary>
public sealed class ProfilePairIntentTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void An_outgoing_pick_never_moves_incoming_even_through_one_profile_for_both()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        app.PageLoaded();
        Assert.True(Ask(app, 1, "create-profile", Fields("Call – Mandarin", "zh", "en", "Mandarin context.")));
        Assert.True(Ask(app, 2, "create-profile", Fields("Speak English", "en", "ja", "English context.")));
        var mandarin = app.Settings.Current.Profiles.Single(profile => profile.Name == "Call – Mandarin").Id;
        var english = app.Settings.Current.Profiles.Single(profile => profile.Name == "Speak English").Id;
        Assert.True(Ask(app, 3, "select-incoming-profile", Target(mandarin)));

        // Outgoing set to the Incoming profile: one profile governs both, stored as earlier builds store it.
        Assert.True(Ask(app, 4, "select-outgoing-profile", Target(mandarin)));
        Assert.Equal(mandarin, app.Settings.Current.SelectedProfileId);
        Assert.Null(app.Settings.Current.IncomingProfileId);
        Assert.Null((string?)app.View["profiles"]!["incomingId"]);

        // The next Outgoing pick leaves Incoming where it was.
        Assert.True(Ask(app, 5, "select-outgoing-profile", Target(english)));
        Assert.Equal(english, app.Settings.Current.SelectedProfileId);
        Assert.Equal(mandarin, app.Settings.Current.IncomingProfileId);
        Assert.Equal(mandarin, (string?)app.View["profiles"]!["incomingId"]);
        Assert.Contains(app.Sent.Select(text => JsonNode.Parse(text)!), message =>
            (string?)message["type"] == WindowMessages.SaveFeedbackType && (string?)message["confirmation"] == "Outgoing profile selected: “Speak English”");

        Assert.True(Ask(app, 6, "choose-call-app", new JsonObject { ["path"] = Discord.Path }));
        Assert.True(Ask(app, 7, "set-incoming-pause", new JsonObject { ["value"] = "200" }));
        Assert.True((bool)app.PageAsks("translating", id: 8)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", id: 9)["accepted"]!);

        app.Hold();
        app.Steps.EndRecognize("Enemy on the right");
        var outgoing = app.Steps.EndTranslate("右に敵");
        Assert.Equal((Language.English, Language.Japanese, "English context."), (outgoing.From, outgoing.To, outgoing.Context));
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromMilliseconds(400));

        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        app.Steps.EndRecognize("Watch the left flank");
        var incoming = app.Steps.EndTranslate("注意左边");
        Assert.Equal((Language.English, Language.MandarinChinese, "Mandarin context."), (incoming.From, incoming.To, incoming.Context));
    }

    [Fact]
    public void From_one_profile_for_both_an_outgoing_pick_keeps_that_profile_for_incoming_and_with_none_it_governs_both()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var first = app.Settings.Current.SelectedProfileId!;
        Assert.True(Ask(app, 1, "create-profile", Fields("Second", "en", "ja", "")));
        var second = app.Settings.Current.Profiles[1].Id;

        Assert.True(Ask(app, 2, "create-profile", Fields("Third", "zh", "en", "")));
        Assert.True(Ask(app, 3, "create-profile", Fields("Fourth", "en", "zh", "")));
        var third = app.Settings.Current.Profiles[2].Id;
        var fourth = app.Settings.Current.Profiles[3].Id;

        Assert.True(Ask(app, 4, "select-outgoing-profile", Target(second)));
        Assert.Equal(second, app.Settings.Current.GoverningProfileId(Direction.Outgoing));
        Assert.Equal(first, app.Settings.Current.GoverningProfileId(Direction.Incoming));

        // Deleting the Outgoing one leaves Outgoing with none and Incoming its own; the next Outgoing pick leaves it.
        Assert.True(Ask(app, 5, "delete-profile", Target(second)));
        Assert.Null(app.Settings.Current.GoverningProfileId(Direction.Outgoing));
        Assert.Equal(first, app.Settings.Current.GoverningProfileId(Direction.Incoming));
        Assert.True(Ask(app, 6, "select-outgoing-profile", Target(third)));
        Assert.Equal(third, app.Settings.Current.GoverningProfileId(Direction.Outgoing));
        Assert.Equal(first, app.Settings.Current.GoverningProfileId(Direction.Incoming));

        // Deleting the one profile that governs both leaves neither with one; the next pick governs both.
        Assert.True(Ask(app, 7, "delete-profile", Target(first)));
        Assert.Equal(third, app.Settings.Current.GoverningProfileId(Direction.Incoming));
        Assert.True(Ask(app, 8, "delete-profile", Target(third)));
        Assert.Null(app.Settings.Current.GoverningProfileId(Direction.Outgoing));
        Assert.Null(app.Settings.Current.GoverningProfileId(Direction.Incoming));
        Assert.True(Ask(app, 9, "select-outgoing-profile", Target(fourth)));
        Assert.Equal(fourth, app.Settings.Current.SelectedProfileId);
        Assert.Null(app.Settings.Current.IncomingProfileId);
    }

    [Fact]
    public void A_pick_empties_conversation_memory_only_when_a_governing_profile_changes_and_says_so_once()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        var first = app.Settings.Current.SelectedProfileId!;
        Assert.True(Ask(app, 1, "create-profile", Fields("Second", "en", "ja", "")));
        Assert.True(Ask(app, 2, "create-profile", Fields("Third", "zh", "en", "")));
        var second = app.Settings.Current.Profiles[1].Id;
        var third = app.Settings.Current.Profiles[2].Id;
        Assert.True(Ask(app, 3, "select-incoming-profile", Target(second)));

        // Memory empty: a governing change sends no clearing.
        var since = app.Sent.Count;
        Assert.True(Ask(app, 4, "select-outgoing-profile", Target(third)));
        Assert.Empty(Emptied(app, since));

        app.Tap(KeyboardKey.F9);
        Voice(app, "one");

        // The same Outgoing again changes no governing profile: memory stays and nothing says it was cleared.
        since = app.Sent.Count;
        Assert.True(Ask(app, 5, "select-outgoing-profile", Target(third)));
        Assert.Empty(Emptied(app, since));
        app.Hold();
        app.Steps.EndRecognize("two");
        Assert.Single(app.Steps.EndTranslate("two translated").Conversation);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));

        // A change of the Outgoing profile empties it once.
        since = app.Sent.Count;
        Assert.True(Ask(app, 6, "select-outgoing-profile", Target(first)));
        Assert.Single(Emptied(app, since));
        Assert.Equal(second, app.Settings.Current.IncomingProfileId);
    }

    [Theory]
    [InlineData("missing-arguments")]
    [InlineData("extra-argument")]
    [InlineData("empty-id")]
    [InlineData("unknown-id")]
    [InlineData("failed-write")]
    public void A_refused_outgoing_pick_leaves_the_pair_and_memory_and_says_it_was_not_saved(string refusal)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Ask(app, 1, "create-profile", Fields("Second", "en", "ja", "")));
        Assert.True(Ask(app, 2, "create-profile", Fields("Third", "zh", "en", "")));
        var second = app.Settings.Current.Profiles[1].Id;
        var third = app.Settings.Current.Profiles[2].Id;
        Assert.True(Ask(app, 3, "select-incoming-profile", Target(second)));
        app.Tap(KeyboardKey.F9);
        Voice(app, "one");
        var prior = app.Settings.Current;
        var since = app.Sent.Count;

        JsonObject arguments = refusal switch
        {
            "missing-arguments" => new JsonObject(),
            "extra-argument" => new JsonObject { ["id"] = third, ["incomingId"] = second },
            "empty-id" => Target(""),
            "unknown-id" => Target("no-such-profile"),
            _ => Target(third),
        };
        bool accepted;
        using (refusal == "failed-write" ? app.DenyCreatingSettingsFiles() : null)
        {
            accepted = Ask(app, 4, "select-outgoing-profile", arguments);
        }

        Assert.False(accepted);
        Assert.Same(prior, app.Settings.Current);
        Assert.Equal(second, (string?)app.View["profiles"]!["incomingId"]);
        Assert.Empty(Emptied(app, since));
        var reason = (string?)Answer(app, 4)!["reason"];
        Assert.False(string.IsNullOrWhiteSpace(reason));
        app.Hold();
        app.Steps.EndRecognize("two");
        Assert.Single(app.Steps.EndTranslate("two translated").Conversation);
    }

    private static void Voice(AppRig app, string text)
    {
        app.Hold();
        app.Steps.EndRecognize(text);
        app.Steps.EndTranslate(text + " translated");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
    }

    private static List<JsonObject> Emptied(AppRig app, int since) =>
        [.. app.Sent.Skip(since).Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(message => (string?)message["type"] == ConversationMessages.EmptiedType)];

    private static bool Ask(AppRig app, long id, string name, JsonObject arguments)
    {
        app.PageSays(new JsonObject { ["type"] = "intent", ["id"] = id, ["name"] = name, ["arguments"] = arguments }.ToJsonString());
        app.Settle();
        return (bool)Answer(app, id)!["accepted"]!;
    }

    private static JsonObject? Answer(AppRig app, long id) =>
        app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).SingleOrDefault(message =>
            (string?)message["type"] == "answer" && (long?)message["id"] == id);

    private static JsonObject Target(string id) => new() { ["id"] = id };

    private static JsonObject Fields(string name, string userLanguage, string callLanguage, string context) => new()
    {
        ["name"] = name,
        ["userLanguage"] = userLanguage,
        ["callLanguage"] = callLanguage,
        ["context"] = context,
    };
}
